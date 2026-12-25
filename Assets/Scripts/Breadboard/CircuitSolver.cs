using System.Collections.Generic;
using UnityEngine;

public class CircuitSolver : MonoBehaviour
{
    [Header("Ref")]
    public BreadboardManager breadboardManager;

    [Header("Simulation")]
    [Tooltip("How many times per second circuits containing capacitors are solved.")]
    public float simulationStepRate = 50f;

    [Header("Guided Mode")]
    [Tooltip("When enabled, an over-current LED is flagged instead of burning out. Run Anyway temporarily clears this.")]
    public bool suppressLedBurnout = false;

    /// <summary>True when a powered battery has a complete path from + to -.</summary>
    public bool HasCompleteLoop { get; private set; }

    private const int MaxDynamicStepsPerFrame = 10;
    private float simulationTimer = 0f;
    private bool hasDynamicComponents = false;
    private bool dynamicActive = false;
    private bool shortCircuitReported = false;
    private bool openCircuitReported = false;


    private Dictionary<string, Node> nodeMap = new Dictionary<string, Node>();
    private List<CircuitComponent> components = new List<CircuitComponent>();
    


    int nextNodeId;

    private void Update()
    {
        if (!hasDynamicComponents || !dynamicActive) return;

        float stepInterval = 1f / Mathf.Max(simulationStepRate, 1f);
        simulationTimer += Time.deltaTime;

        // Fixed-step solves with catch-up. This keeps the RC time constant tied
        // to real seconds even when the frame rate changes. The catch-up limit
        // stops a long frame (or a paused editor) from running hundreds of
        // solves at once.
        int steps = 0;

        while (simulationTimer >= stepInterval && steps < MaxDynamicStepsPerFrame)
        {
            simulationTimer -= stepInterval;
            SolveStep(stepInterval);
            steps++;
        }

        if (steps == MaxDynamicStepsPerFrame)
            simulationTimer = 0f;

        // Once every capacitor has settled, stop solving every frame. A real
        // charged capacitor can sit at a steady voltage for hours; there is
        // nothing to compute until something changes. Solve() wakes us again.
        if (steps > 0)
            dynamicActive = HasMovingCapacitor();
    }

    private bool HasMovingCapacitor()
    {
        foreach (CircuitComponent comp in components)
        {
            if (comp is CapacitorComponent cap &&
                Mathf.Abs(cap.voltageChange) > 1e-5f)
            {
                return true;
            }
        }

        return false;
    }


    public void Solve()
    {
        // A switch flip, a new part, or a snapped leg can restart a circuit
        // that had already settled.
        dynamicActive = true;

        if (hasDynamicComponents) return;
        SolveStep(0f);
    }

    /// <summary>
    /// Runs one solve immediately, even when the circuit contains capacitors.
    /// Used by guided Run Anyway so the simulated outcome happens at once.
    /// </summary>
    public void SolveImmediate()
    {
        dynamicActive = true;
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
            // Power rails (top/bottom "source & ground") are laid out as rows (one
            // conductor per row). The row index MUST be part of the node key so the
            // positive and negative rails are not collapsed into a single node
            // (which would short VCC to GND).
            //
            // The 5-hole groups on a rail are only a visual layout (segmentedColGap
            // adds the extra spacing between groups). Electrically each rail row is
            // one continuous conductor along its whole length, just like a real
            // breadboard bus strip. Do NOT split the key by segmentedColSize: that
            // isolated every 5 holes into its own node and broke any circuit wired
            // across different parts of the same rail.
            int row = Mathf.RoundToInt(legPosRelToRegion.x / legRegion.rowSpacing);
            row = Mathf.Clamp(row, 0, legRegion.rows - 1);

            return $"{legRegion.regionName}_row{row}_rail";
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
        // One 0 V reference is needed per connected circuit, not per battery.
        // Previously every battery forced its own negative leg to 0 V, which
        // made series batteries impossible (the middle node had to be 5 V and
        // 0 V at once). The batteries themselves are now stamped as sources.
        HashSet<Node> alreadyGrounded = new HashSet<Node>();

        foreach (CircuitComponent comp in components)
        {
            if (!(comp is BatteryComponent battery) || !battery.isPowerOn) continue;
            if (battery.legs == null || battery.legs.Length < 2) continue;

            Node negative = battery.legs[1].node;
            if (negative == null) continue;
            if (alreadyGrounded.Contains(negative)) continue;

            negative.voltage = 0f;

            // Mark every node reachable from this battery as part of the same
            // grounded circuit, so a second battery in series does not add a
            // conflicting ground. A completely separate circuit still gets its
            // own 0 V reference.
            foreach (Node node in CollectConnectedNodes(negative))
                alreadyGrounded.Add(node);
        }
    }

    private HashSet<Node> CollectConnectedNodes(Node start)
    {
        HashSet<Node> visited = new HashSet<Node> { start };
        Queue<Node> queue = new Queue<Node>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            Node current = queue.Dequeue();

            foreach (CircuitComponent comp in components)
            {
                if (comp.legs == null) continue;

                for (int i = 0; i < comp.legs.Length; i++)
                {
                    if (comp.legs[i].node != current) continue;

                    for (int j = 0; j < comp.legs.Length; j++)
                    {
                        if (i == j) continue;

                        Node next = comp.legs[j].node;
                        if (next != null && visited.Add(next))
                            queue.Enqueue(next);
                    }
                }
            }
        }

        return visited;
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
        bool hasActiveBattery = false;
        bool hasShort = false;
        bool hasCompleteLoop = false;

        foreach (CircuitComponent comp in components)
        {
            if (!(comp is BatteryComponent b) || !b.isPowerOn) continue;
            if (b.legs == null || b.legs.Length < 2) continue;
            if (b.legs[0].node == null || b.legs[1].node == null) continue;

            hasActiveBattery = true;

            // Look for a path from + to - that does NOT use this battery
            // itself. Other batteries are allowed, so a series stack is seen
            // as one valid loop.
            if (HasCompletePath(b.legs[0].node, b.legs[1].node, b, out bool hasLoad))
            {
                hasCompleteLoop = true;

                if (!hasLoad)
                    hasShort = true;
            }
        }

        if (hasShort && !shortCircuitReported)
        {
            Debug.LogWarning("[Circuit] Short circuit detected: a battery is connected " +
                             "with no resistor or LED in the path.");
            shortCircuitReported = true;
        }
        else if (!hasShort)
        {
            shortCircuitReported = false;
        }

        HasCompleteLoop = hasCompleteLoop;

        // Without a complete loop every node floats and reads 0 V. Say so
        // explicitly instead of letting components report a misleading 0 V.
        if (hasActiveBattery && !hasCompleteLoop && !openCircuitReported)
        {
            Debug.LogWarning("[Circuit] Open circuit: the battery is powered, but no complete " +
                             "path connects its + and - terminals. Check the jumper wires and " +
                             "that every component leg is seated in the correct rail or column.");
            openCircuitReported = true;
        }
        else if (hasCompleteLoop)
        {
            openCircuitReported = false;
        }

        // Any powered battery is enough to solve. Capacitors also keep the
        // circuit alive after the battery is switched off, so they can
        // discharge through their resistors like a real capacitor.
        return hasActiveBattery || hasDynamicComponents;
    }

    public bool HasCompletePath(Node startNode, Node endNode, out bool resistorInPath)
    {
        return HasCompletePath(startNode, endNode, null, out resistorInPath);
    }

    private bool HasCompletePath(Node startNode, Node endNode, BatteryComponent excludedBattery,
        out bool resistorInPath)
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
                if (comp is BatteryComponent && comp == excludedBattery) continue;
                if (comp.legs == null) continue;

                // Damaged components no longer conduct.
                if (comp is ResisterComponent openResistor && openResistor.isOpen) continue;
                if (comp is LEDComponent blownLed &&
                    blownLed.currentState == LEDComponent.LEDState.Blown) continue;
                if (comp is CapacitorComponent failedCap && failedCap.isFailed) continue;

                for (int i = 0; i < comp.legs.Length; i++)
                {
                    if (comp.legs[i].node != currentNode) continue;

                    for (int j = 0; j < comp.legs.Length; j++)
                    {
                        if (i == j) continue;

                        Node nextNode = comp.legs[j].node;
                        if (nextNode == null) continue;
                        if (visited.Contains(nextNode)) continue;

                        // A resistor, LED, or capacitor in the path means the
                        // battery is not shorted directly by a wire.
                        if (comp is ResisterComponent ||
                            comp is LEDComponent ||
                            comp is CapacitorComponent)
                        {
                            resistorInPath = true;
                        }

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
        if (n == 0) return new float[0];

        // Forward elimination with partial pivoting. Pivoting keeps the solver
        // stable when a row's diagonal entry is zero or much smaller than the
        // others (common with ideal wires and very small resistances).
        for (int i = 0; i < n; i++)
        {
            int pivotRow = i;
            float pivotValue = Mathf.Abs(G[i, i]);

            for (int row = i + 1; row < n; row++)
            {
                float candidate = Mathf.Abs(G[row, i]);
                if (candidate > pivotValue)
                {
                    pivotValue = candidate;
                    pivotRow = row;
                }
            }

            if (pivotValue < 1e-12f)
            {
                Debug.LogWarning("[Circuit] The circuit matrix is singular. " +
                                 "Check for two separate ground references or a disconnected component.");
                return new float[n];
            }

            if (pivotRow != i)
            {
                for (int col = i; col < n; col++)
                {
                    (G[i, col], G[pivotRow, col]) = (G[pivotRow, col], G[i, col]);
                }

                (I[i], I[pivotRow]) = (I[pivotRow], I[i]);
            }

            for (int j = i + 1; j < n; j++)
            {
                float factor = G[j, i] / G[i, i];
                if (Mathf.Abs(factor) < 1e-20f) continue;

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

            if (Mathf.Abs(G[i, i]) < 1e-12f)
            {
                result[i] = 0f;
                continue;
            }

            result[i] /= G[i, i];

            if (float.IsNaN(result[i]) || float.IsInfinity(result[i]))
            {
                Debug.LogWarning("[Circuit] The solver produced an invalid voltage and reset it to 0 V.");
                result[i] = 0f;
            }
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
