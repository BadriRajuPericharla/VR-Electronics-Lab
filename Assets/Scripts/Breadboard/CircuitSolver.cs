using System.Collections.Generic;
using UnityEngine;

public class CircuitSolver : MonoBehaviour
{
    [Header("Ref")]
    public BreadboardManager breadboardManager;


    private float simulationStepRate = 50f; //solves per second
    private float simulationTimer = 0f;
    private bool hasDynamicComponents = false;


    private Dictionary<string, Node> nodeMap = new Dictionary<string, Node>();
    private List<CircuitComponent> components = new List<CircuitComponent>();
    


    int nextNodeId;

    private void Update()
    {
        if(!hasDynamicComponents) return;

        float stepInterval = 1f /simulationStepRate;
        simulationTimer += Time.deltaTime;

        if(simulationTimer >= stepInterval)
        {
            simulationTimer = 0f;
            SolveStep(stepInterval);
        }
    }


    public void Solve()
    {
        if (hasDynamicComponents) return;
        SolveStep(0f);
    }

    public void SetHasDynamicComponents(bool value)
    {
        hasDynamicComponents = value;
    }

    private void SolveStep(float deltaTime)
    {
        nodeMap.Clear();
        nextNodeId = 0;


        //creating nodeMap
        foreach (CircuitComponent comp in components)
        {
            foreach (ComponentLeg leg in comp.legs)
            {
                if (!leg.isSnapped) continue;

                string key = GetKeyNode(leg);
                if (!nodeMap.ContainsKey(key))
                {
                    nodeMap[key] = new Node(nextNodeId++);
                }
                leg.node = nodeMap[key];
            }
        }

        MergeWireNodes();

        ApplyGroundReference();

        if (IsCircuitValid())
        {
            SolveNodalAnalysis(deltaTime);

            foreach(CircuitComponent comp in components)
            {
                comp.UpdateState(deltaTime, nodeMap);
            }

            foreach (CircuitComponent comp in components)
            {
                comp.Simulate(this);
            }
        }
        else
        {
            foreach(CircuitComponent comp in components)
            {
                comp.ResetState();
            }
        }


            
    }

    public void RegisterComponent(CircuitComponent comp)
    {
        if (!components.Contains(comp))
        {
            components.Add(comp);
            RefreshDynamicFlag();
            Solve();
        }

    }

    public void UnRegisterComponent(CircuitComponent comp)
    {
        components.Remove(comp);

        foreach (ComponentLeg leg in comp.legs)
        {
            leg.node = null;
        }

        comp.ResetState();
        RefreshDynamicFlag();

        Solve();
    }

    private void RefreshDynamicFlag()
    {
        hasDynamicComponents = false;

        foreach (CircuitComponent comp in components)
        {
            if(comp is CapacitorComponent)
            {
                hasDynamicComponents = true;
                return;
            }

        }
    }

    private string GetKeyNode(ComponentLeg leg)
    {
        if (leg.snapTarget != null)
        {
            return leg.snapTarget.nodeKey;
        }


        GridRegion legRegion = leg.snappedRegion;

        Vector3 legLocalPos = breadboardManager.breadboardRoot.InverseTransformPoint(leg.transform.position);
        Vector3 legPosRelToRegion = legLocalPos - legRegion.localOrigin;

        if (legRegion.connectivityType == GridRegion.ConnectivityType.rowsConnected)
        {
            int col;
            if (legRegion.isSegmentedCol)
            {
                col = 0;
                float minDistance = Mathf.Infinity;
                for (int c = 0; c < legRegion.columns; c++)
                {
                    float colZPos = legRegion.GetColumnXOffset(c);
                    float distance = Mathf.Abs(legPosRelToRegion.z - colZPos);
                    if (distance < minDistance)
                    {
                        minDistance = distance;
                        col = c;
                    }
                }
            }
            else
            {
                col = Mathf.RoundToInt(legPosRelToRegion.z / legRegion.columnSpacing);
                col = Mathf.Clamp(col, 0, legRegion.columns - 1);
            }

            return $"{legRegion.regionName}_col_{col}";
        }
        //if (legRegion.connectivityType == GridRegion.ConnectivityType.rowsConnected)
        //{
        //    int row = Mathf.RoundToInt(legPosRelToRegion.x / legRegion.rowSpacing);
        //    row = Mathf.Clamp(row, 0, legRegion.rows - 1);

        //    if (legRegion.isSegmentedCol) // reusing this flag for segmentation
        //    {
        //        int segmentIndex = row / legRegion.segmentedColSize;
        //        return $"{legRegion.regionName}_seg_{segmentIndex}";
        //    }
        //    else
        //    {
        //        return $"{legRegion.regionName}_rail";
        //    }
        //}
        else
        {
            int col = Mathf.RoundToInt(legPosRelToRegion.z / legRegion.columnSpacing);
            col = Mathf.Clamp(col, 0, legRegion.columns - 1);

            // Power rails (top/bottom "source & ground") are laid out as rows (one
            // conductor per row). The row index MUST be part of the node key so the
            // positive and negative rails are not collapsed into a single node
            // (which would short VCC to GND). Previously only the column/segment
            // was used, merging both rails.
            int row = Mathf.RoundToInt(legPosRelToRegion.x / legRegion.rowSpacing);
            row = Mathf.Clamp(row, 0, legRegion.rows - 1);

            if (legRegion.isSegmentedCol)
            {
                int segmentIndex = col / legRegion.segmentedColSize;
                return $"{legRegion.regionName}_row{row}_seg_{segmentIndex}";
            }
            else
            {
                return $"{legRegion.regionName}_row{row}_rail";
            }
        }
    }

    private const int MaxDiodeIterations = 20;
    private const float DiodeTolerance = 1e-4f;

    public void SolveNodalAnalysis(float deltaTime)
    {
        // Piecewise-linear diode solve.
        //
        // An LED is either:
        //   OFF -> open circuit (nothing stamped)
        //   ON  -> a forwardVoltage source in series with onResistance
        //
        // The ON model is stamped as a Norton equivalent, so it fits the existing
        // G * V = I solver without adding extra unknowns. We solve once, then flip
        // any LED whose state is inconsistent with the solution and solve again
        // until nothing changes. This lets the matrix decide the real voltage and
        // current instead of forcing a fixed drop on the LED.
        List<LEDComponent> leds = new List<LEDComponent>();
        foreach (CircuitComponent comp in components)
        {
            if (comp is LEDComponent led) leds.Add(led);
        }

        for (int iteration = 0; iteration < MaxDiodeIterations; iteration++)
        {
            ResetNodeVoltages();
            ApplyGroundReference();

            List<Node> unknownNodes = CollectUnknownNodes();

            float[,] G = new float[unknownNodes.Count, unknownNodes.Count];
            float[] I = new float[unknownNodes.Count];

            foreach (CircuitComponent comp in components)
            {
                comp.Stamp(G, I, unknownNodes, deltaTime);
            }

            // A very small conductance from every node to ground. This keeps
            // mathematically floating sub-circuits solvable without changing
            // real currents in any noticeable way (1 GOhm to ground).
            for (int i = 0; i < unknownNodes.Count; i++)
            {
                G[i, i] += MinimumConductanceToGround;
            }

            float[] voltagesArray = SolveGaussian(G, I);

            for (int i = 0; i < unknownNodes.Count; i++)
            {
                unknownNodes[i].voltage = voltagesArray[i];
            }

            bool changed = false;

            foreach (LEDComponent led in leds)
            {
                // A blown LED is an open circuit and must not be part of the
                // diode state iteration.
                if (led.currentState == LEDComponent.LEDState.Blown)
                {
                    led.isOn = false;
                    continue;
                }

                if (led.legs[0].node == null || led.legs[1].node == null) continue;

                float voltage = led.legs[0].node.voltage - led.legs[1].node.voltage;

                if (!led.isOn)
                {
                    // Off LEDs become conductors only once they are forward biased.
                    if (voltage > led.forwardVoltage + DiodeTolerance)
                    {
                        led.isOn = true;
                        changed = true;
                    }
                }
                else
                {
                    // An ON LED must carry current from anode to cathode. If the
                    // solution pushes current backwards, it was wrongly assumed ON.
                    float resistance = Mathf.Max(led.onResistance, 0.001f);
                    float current = (voltage - led.forwardVoltage) / resistance;

                    if (current < -DiodeTolerance)
                    {
                        led.isOn = false;
                        changed = true;
                    }
                }
            }

            if (!changed) break;
        }
    }

    private const float MinimumConductanceToGround = 1e-9f;

    private void ResetNodeVoltages()
    {
        HashSet<Node> seen = new HashSet<Node>();

        foreach (var kvp in nodeMap)
        {
            if (seen.Add(kvp.Value))
                kvp.Value.voltage = -1f;
        }
    }

    private void ApplyGroundReference()
    {
        // Only ONE node in the whole circuit needs to be 0 V. Previously every
        // battery forced its own negative leg to 0 V, which made series
        // batteries impossible (the middle node had to be 5 V and 0 V at once).
        // The batteries themselves are now stamped as real sources.
        foreach (CircuitComponent comp in components)
        {
            if (comp is BatteryComponent battery && battery.isPowerOn)
            {
                if (battery.legs == null || battery.legs.Length < 2) continue;

                Node negative = battery.legs[1].node;
                if (negative != null)
                {
                    negative.voltage = 0f;
                    return;
                }
            }
        }
    }

    private List<Node> CollectUnknownNodes()
    {
        List<Node> unknownNodes = new List<Node>();
        HashSet<Node> seen = new HashSet<Node>();

        // Use a set so merged wire nodes are not added to the matrix twice
        // (duplicate rows make the matrix singular).
        foreach (var kvp in nodeMap)
        {
            Node node = kvp.Value;

            if (node.voltage == -1f && seen.Add(node))
                unknownNodes.Add(node);
        }

        return unknownNodes;
    }

    public bool IsCircuitValid()
    {
        foreach (CircuitComponent comp in components)
        {
            if (comp is BatteryComponent b && b.isPowerOn)
            {
                if (b.legs == null || b.legs.Length < 2) continue;
                if (b.legs[0].node == null || b.legs[1].node == null) continue;

                if (HasCompletePath(b.legs[0].node, b.legs[1].node, out bool hasLoad))
                {
                    if (!hasLoad)
                    {
                        Debug.LogWarning("[Circuit] Short circuit detected: the battery is " +
                                         "connected with no resistor or LED in the path.");
                    }

                    return true;
                }
            }
        }

        return false;
    }

    public bool HasCompletePath(Node startNode, Node endNode, out bool resistorInPath)
    {
        HashSet<Node> visited = new HashSet<Node>();
        Queue<Node> hasToCheck = new Queue<Node>();
        resistorInPath = false;

        if (startNode == null || endNode == null) return false;

        hasToCheck.Enqueue(startNode);
        visited.Add(startNode);

        while (hasToCheck.Count > 0)
        {
            Node currentNode = hasToCheck.Dequeue();

            if (currentNode == endNode)
            {
                return true;
            }

            foreach (CircuitComponent comp in components)
            {
                if (comp is BatteryComponent) continue;
                if (comp.legs == null) continue;

                for (int i = 0; i < comp.legs.Length; i++)
                {
                    if (comp.legs[i].node != currentNode) continue;

                    for (int j = 0; j < comp.legs.Length; j++)
                    {
                        if (i == j) continue;

                        Node nextNode = comp.legs[j].node;
                        if (nextNode == null) continue;
                        if (visited.Contains(nextNode)) continue;

                        // A resistor or LED in the path means the battery is
                        // not shorted directly by a wire.
                        if (comp is ResisterComponent || comp is LEDComponent)
                            resistorInPath = true;

                        hasToCheck.Enqueue(nextNode);
                        visited.Add(nextNode);
                    }
                }
            }
        }

        return false;
    }

    //This is matrix solving function, copy pasted from claude, basic idea is
    //1. take one equation
    //2. get factor by dividing one quotient(factor is 2/1.2 or 3.2/4  0.5 + 2B + 3.2C = 4 | 3 + 1.2B + 4C = 1 ) this goes on until one unknown is remaining in the equation
    //3. now multiply that factor with one equation to remove that variable, this goes on until one equation is left
    //4. substitute the value got by solving
    //5. add to the list
    private float[] SolveGaussian(float[,] G, float[] I)
    {
        int n = I.Length;

        // Forward elimination
        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                if (G[i, i] == 0) continue;
                float factor = G[j, i] / G[i, i];

                for (int k = i; k < n; k++)
                {
                    G[j, k] -= factor * G[i, k];
                }

                I[j] -= factor * I[i];
            }
        }

        // Back substitution
        float[] result = new float[n];

        for (int i = n - 1; i >= 0; i--)
        {
            result[i] = I[i];

            for (int j = i + 1; j < n; j++)
            {
                result[i] -= G[i, j] * result[j];
            }

            if (G[i, i] == 0) continue;
            result[i] /= G[i, i];
        }

        return result;
    }

    private void MergeWireNodes()
    {
        foreach (CircuitComponent comp in components)
        {
            if (comp is JumperWireComponent wireComponent)
            {
                if (wireComponent.legs[0].node == null) continue;
                if (wireComponent.legs[1].node == null) continue;

                Node nodeA = wireComponent.legs[0].node;
                Node nodeB = wireComponent.legs[1].node;

                if (nodeA == null || nodeB == null) continue;
                if (nodeA == nodeB) continue;

                MergeIntoOneNode(nodeA, nodeB);
            }
        }
    }

    private void MergeIntoOneNode(Node keepNode, Node removeNode)
    {
        if (keepNode == null || removeNode == null) return;

        foreach(CircuitComponent comp in components)
        {
            foreach(ComponentLeg leg in comp.legs)
            {
                if (leg.node == removeNode)
                {
                    leg.node = keepNode;
                }
            }
        }

        //update nodeMap

        foreach(var key in new List<string>(nodeMap.Keys))
        {
            if (nodeMap[key] == removeNode)
            {
                nodeMap[key] = keepNode;
            }
        }
    }
}
