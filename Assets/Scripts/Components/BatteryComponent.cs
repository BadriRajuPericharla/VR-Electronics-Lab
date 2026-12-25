using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class BatteryComponent : CircuitComponent
{
    [Header("Voltage")]
    public float batteryVoltage = 5f;

    [Header("Internal Resistance")]
    [Tooltip("Real batteries sag under load. A 9V battery is about 1-2 ohm, an AA about 0.1-0.3 ohm.")]
    public float internalResistance = 0.5f;

    [Header("Measurements (read only)")]
    [HideInInspector] public float current = 0f;
    [HideInInspector] public float terminalVoltage = 0f;

    [Header("Switch")]
    public bool isPowerOn = false;

    [Header("Placement (read only)")]
    [Tooltip("True only while the battery is properly resting on the breadboard placement surface.")]
    public bool isPlacedOnBoard = false;

    public XRSimpleInteractable simpleInteractable;
    public CircuitSolver solver;

    //[Header("Light Visuals")]
    //public Light powerLight;
    //public Color onColor = Color.green;
    //public Color offColor = Color.gray;
    private BatteryPlacement placement;

    public bool IsPlacedOnBoard => isPlacedOnBoard;

    private void Awake()
    {
        // The prefab stores "battery_positive" / "battery_negative" on its
        // SnapTargets. Every clone would therefore share the same node keys,
        // merging two batteries into the same two nodes (so they could never
        // be wired in series). Append the instance ID to keep each battery
        // electrically separate.
        string suffix = "_" + GetInstanceID();

        foreach (SnapTarget target in GetComponentsInChildren<SnapTarget>(true))
        {
            if (!target.nodeKey.Contains(suffix))
                target.nodeKey += suffix;
        }

        // A new serialized field can be 0 on prefabs created before it existed.
        if (internalResistance <= 0f)
            internalResistance = 0.5f;

        // A freshly spawned or held battery is inert until it is placed on the
        // breadboard. The placement component drives this state from grab/release.
        isPlacedOnBoard = false;
        isPowerOn = false;

        placement = GetComponent<BatteryPlacement>();
        if (placement == null)
            placement = gameObject.AddComponent<BatteryPlacement>();
        placement.Initialize(this);
    }

    private void Start()
    {
        solver = FindAnyObjectByType<CircuitSolver>();

        if (simpleInteractable != null)
        {
            simpleInteractable.selectEntered.AddListener(OnSwitchFlip);
        }
    }

    private void OnSwitchFlip(SelectEnterEventArgs args)
    {
        if (!isPlacedOnBoard) return;

        isPowerOn = !isPowerOn;
        //ApplyVisuals();

        if(solver != null)
        {
            solver.Solve();
        }
        
    }
    public void OnPlaced()
    {
        isPlacedOnBoard = true;
        isPowerOn = true;
        //ApplyVisuals();
        
        if (solver == null) solver = FindAnyObjectByType<CircuitSolver>();

        foreach(ComponentLeg leg in legs)
        {
            if (leg == null) continue;
            leg.isSnapped = true;
            leg.snapTarget = leg.GetComponent<SnapTarget>();
        }

        if (solver != null) solver.RegisterComponent(this);
    }

    /// <summary>
    /// Activates or deactivates the battery based on whether it rests on the
    /// breadboard. An unplaced battery is unregistered from the solver and
    /// cannot power any circuit.
    /// </summary>
    public void SetPlacedOnBoard(bool placed)
    {
        if (placed)
        {
            OnPlaced();
            return;
        }

        bool wasActive = isPlacedOnBoard || isPowerOn;
        isPlacedOnBoard = false;
        isPowerOn = false;

        if (legs != null)
        {
            foreach (ComponentLeg leg in legs)
            {
                if (leg == null) continue;
                leg.isSnapped = false;
                leg.snapTarget = null;
                leg.snappedRegion = null;
                leg.occupiedHoleKey = "";
                leg.node = null;
            }
        }

        if (wasActive && solver != null) solver.UnRegisterComponent(this);
    }

    //private void ApplyVisuals()
    //{
    //    if(powerLight != null)
    //    {
    //        powerLight.color = isPowerOn ? onColor : offColor;
    //        powerLight.intensity = isPowerOn ? 1.5f : 0.2f;
    //    }
    //}

    public override void Simulate(CircuitSolver circuitSolver)
    {
        if (!isPowerOn || !IsFullyConnected())
        {
            current = 0f;
            terminalVoltage = 0f;
            return;
        }

        // legs[0] is the positive terminal. Under load the terminal voltage
        // sags below the open-circuit voltage by current * internalResistance.
        terminalVoltage = GetVoltageDrop(0, 1);

        float r = Mathf.Max(internalResistance, 1e-4f);
        current = (batteryVoltage - terminalVoltage) / r;
    }

    public override void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime)
    {
        if (!isPowerOn) return;
        if (legs == null || legs.Length < 2) return;

        Node positive = legs[0].node;
        Node negative = legs[1].node;

        if (positive == null || negative == null) return;
        if (positive == negative) return;

        // Thevenin model: an ideal voltage source in series with a small
        // internal resistance. Stamped as its Norton equivalent (a conductance
        // plus a current source), so it fits the existing G * V = I solver.
        float r = Mathf.Max(internalResistance, 1e-4f);
        float g = 1f / r;
        float vs = batteryVoltage;

        int indexP = unknownNodes.IndexOf(positive);
        int indexN = unknownNodes.IndexOf(negative);

        // Conductance part.
        if (indexP >= 0) G[indexP, indexP] += g;
        if (indexN >= 0) G[indexN, indexN] += g;

        if (indexP >= 0 && indexN >= 0)
        {
            G[indexP, indexN] -= g;
            G[indexN, indexP] -= g;
        }

        // Known-node voltage contributions (same pattern as a resistor).
        if (indexP < 0 && indexN >= 0) I[indexN] += g * positive.voltage;
        if (indexN < 0 && indexP >= 0) I[indexP] += g * negative.voltage;

        // Current source part: pushes current out of the positive terminal.
        if (indexP >= 0) I[indexP] += g * vs;
        if (indexN >= 0) I[indexN] -= g * vs;
    }

    public override void UpdateState(float deltaTime, Dictionary<string, Node> nodeMap)
    {
        //no need to update
    }
    public override void ResetState()
    {
        current = 0f;
        terminalVoltage = 0f;
        //ApplyVisuals();
    }

    private void AssignSnapTargets()
    {
        Transform batteryPosLeg = transform.Find("PosLeg");
        Transform batteryNegLeg = transform.Find("NegLeg");
        SnapTargetManager snapTargetManager = FindAnyObjectByType<SnapTargetManager>();


        snapTargetManager.SnapTargets.Add(batteryPosLeg.GetComponent<SnapTarget>());
        snapTargetManager.SnapTargets.Add(batteryNegLeg.GetComponent<SnapTarget>());
    }

    private void ClearSnapTargets()
    {
        Transform batteryPosLeg = transform.Find("PosLeg");
        Transform batteryNegLeg = transform.Find("NegLeg");
        SnapTargetManager snapTargetManager = FindAnyObjectByType<SnapTargetManager>();

        if (snapTargetManager == null || batteryPosLeg == null || batteryNegLeg == null) return;

        snapTargetManager.SnapTargets.Remove(batteryPosLeg.GetComponent<SnapTarget>());
        snapTargetManager.SnapTargets.Remove(batteryNegLeg.GetComponent<SnapTarget>());
    }


    public override void SetValue(float value)
    {
        batteryVoltage = value;

        solver = FindAnyObjectByType<CircuitSolver>();

        AssignSnapTargets();
    }

    private void OnDestroy()
    {
        ClearSnapTargets();
    }

}
