using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class CapacitorComponent : CircuitComponent
{
    [Header("Capacitor Properties")]
    [Tooltip("Capacitance in Farads. 0.001 = 1 mF.")]
    public float capacitance = 0.001f;

    [Header("Measurements (read only)")]
    [HideInInspector] public float voltage = 0f;
    [HideInInspector] public float current = 0f;
    [HideInInspector] public float charge = 0f;

    [Tooltip("Change in voltage during the last simulation step. Used to detect a settled capacitor.")]
    [HideInInspector] public float voltageChange = 0f;

    [Header("Voltage Rating & Failure")]
    [Tooltip("Maximum working voltage printed on the can. The 1000 uF model is rated 25 V.")]
    public float ratedVoltage = 25f;

    [Tooltip("Reverse voltage the electrolytic can tolerate before it starts to break down.")]
    public float reverseVoltageLimit = 1f;

    [Tooltip("Stress gained per second for every 1x the rated voltage it is over. 1 means a 25 V cap fails in about 1 s at 50 V.")]
    public float overvoltageStressPerSecond = 1f;

    [Tooltip("Stress gained per second for every volt past the reverse voltage limit.")]
    public float reverseStressPerVoltPerSecond = 0.25f;

    [Tooltip("Stress recovered per second once the voltage is back in the safe range.")]
    public float coolPerSecond = 0.35f;

    [Tooltip("Safe charge / discharge current for a 10 uF can (A). Scales with the square root of capacitance: " +
             "10 uF -> 20 mA, 100 uF -> 63 mA, 1000 uF -> 200 mA.")]
    public float safeCurrentAt10uF = 0.02f;

    [Tooltip("Stress gained per second for every 1x the safe current it is over.")]
    public float overcurrentStressPerSecond = 1f;

    /// <summary>Current limit scaled with the can size (~20 mA at 10 uF up to ~200 mA at 1000 uF).</summary>
    public float MaxSafeCurrent
    {
        get
        {
            float baseCurrent = safeCurrentAt10uF > 0f ? safeCurrentAt10uF : 0.02f;
            float scale = capacitance > 0f ? Mathf.Sqrt(capacitance / 0.00001f) : 1f;
            return Mathf.Clamp(baseCurrent * scale, 0.005f, 0.5f);
        }
    }

    [Header("Failure State (read only)")]
    [Tooltip("0 = healthy, 1 = about to burst. Drives swelling, heat and venting visuals.")]
    [Range(0f, 1f)] public float stress = 0f;

    [HideInInspector] public bool isFailed = false;

    [Header("Events (optional)")]
    [Tooltip("Fires every simulation step with the capacitor voltage. Use it for the charging/discharging visuals.")]
    public UnityEvent<float> onVoltageChanged;

    [Tooltip("Fires whenever the overstress value changes. Use it for swelling / warning visuals.")]
    public UnityEvent<float> onStressChanged;

    [Tooltip("Fires once when the capacitor bursts from overvoltage or reverse polarity.")]
    public UnityEvent onFailed;

    [Tooltip("Fires when a failed capacitor is repaired / reset.")]
    public UnityEvent onRepaired;

    // Voltage from the previous simulation step. A capacitor cannot change its
    // voltage instantly, so this is what makes the RC charging curve possible.
    private float V_prev = 0f;

    private CircuitSolver _solver;

    public float StoredEnergy => 0.5f * capacitance * voltage * voltage;

    public bool IsOvervoltage => voltage > ratedVoltage;

    public bool IsReverseBiased => voltage < -reverseVoltageLimit;

    // 0..1 fraction of the rated voltage currently stored (used by the charge ring).
    public float ChargeFraction
    {
        get
        {
            if (ratedVoltage <= 0.0001f) return 0f;
            return Mathf.Clamp01(Mathf.Abs(voltage) / ratedVoltage);
        }
    }

    private void Start()
    {
        if (capacitance <= 0f)
            capacitance = 0.001f;

        if (ratedVoltage <= 0f)
            ratedVoltage = 25f;

        if (reverseVoltageLimit < 0f)
            reverseVoltageLimit = 0f;

        if (overvoltageStressPerSecond <= 0f)
            overvoltageStressPerSecond = 1f;

        if (reverseStressPerVoltPerSecond <= 0f)
            reverseStressPerVoltPerSecond = 0.25f;

        if (coolPerSecond <= 0f)
            coolPerSecond = 0.35f;

        if (safeCurrentAt10uF <= 0f)
            safeCurrentAt10uF = 0.02f;

        if (overcurrentStressPerSecond <= 0f)
            overcurrentStressPerSecond = 1f;
    }

    private void Update()
    {
        if (isFailed) return;
        if (Time.deltaTime <= 0f) return;

        float rate = 0f;
        string cause = null;

        bool connected = legs != null && legs.Length >= 2 && IsFullyConnected();

        if (connected)
        {
            if (voltage > ratedVoltage && ratedVoltage > 0f)
            {
                // Above the printed voltage rating the electrolyte breaks down.
                rate = (voltage / ratedVoltage - 1f) * overvoltageStressPerSecond;
                cause = "overvoltage";
            }
            else
            {
                // A real capacitor is not harmed by charging to a safe voltage through a
                // resistor — only when the current goes past what its plates can carry.
                float maxSafe = MaxSafeCurrent;
                float magnitude = Mathf.Abs(current);
                if (magnitude > maxSafe)
                {
                    rate = (magnitude / maxSafe - 1f) * overcurrentStressPerSecond;
                    cause = "overcurrent";
                }
            }
        }

        float previous = stress;

        if (rate > 0f)
            stress = Mathf.Min(1f, stress + rate * Time.deltaTime);
        else
            stress = Mathf.Max(0f, stress - coolPerSecond * Time.deltaTime);

        if (!Mathf.Approximately(previous, stress))
            onStressChanged?.Invoke(stress);

        if (stress >= 1f)
            Fail(cause);
    }

    public override void Simulate(CircuitSolver solver)
    {
        _solver = solver;
    }

    public override void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime)
    {
        if (deltaTime <= 0f) return;

        // A burst capacitor is an open circuit: it no longer stores charge.
        if (isFailed) return;

        Node nodeA = legs[0].node;
        Node nodeB = legs[1].node;

        if (nodeA == null || nodeB == null) return;
        if (nodeA == nodeB) return;

        // Backward Euler companion model:
        //   i = C/dt * (v_now - v_previous)
        //     = G_eq * v_now - G_eq * v_previous
        //
        // G_eq is the conductance part. The G_eq * v_previous term is a
        // current source that injects current into the positive node (A) and
        // takes it out of the negative node (B).
        float G_eq = Mathf.Max(capacitance, 1e-12f) / deltaTime;
        float I_eq = G_eq * V_prev;

        int indexA = unknownNodes.IndexOf(nodeA);
        int indexB = unknownNodes.IndexOf(nodeB);

        // Conductance part.
        if (indexA >= 0 && indexB >= 0)
        {
            G[indexA, indexA] += G_eq;
            G[indexB, indexB] += G_eq;
            G[indexA, indexB] -= G_eq;
            G[indexB, indexA] -= G_eq;
        }
        else if (indexA < 0 && indexB >= 0)
        {
            G[indexB, indexB] += G_eq;
            I[indexB] += G_eq * nodeA.voltage;
        }
        else if (indexA >= 0 && indexB < 0)
        {
            G[indexA, indexA] += G_eq;
            I[indexA] += G_eq * nodeB.voltage;
        }

        // History current source. This is the sign that makes the capacitor
        // charge toward the supply instead of away from it.
        if (indexA >= 0) I[indexA] += I_eq;
        if (indexB >= 0) I[indexB] -= I_eq;
    }

    public override void UpdateState(float deltaTime, Dictionary<string, Node> nodeMap)
    {
        if (isFailed)
        {
            current = 0f;
            voltageChange = 0f;
            return;
        }

        // A zero-length step is the instantaneous solve used when the circuit
        // changes. A capacitor cannot change its voltage in zero time, so do
        // not overwrite its stored charge with that open-circuit solution.
        if (deltaTime <= 0f)
        {
            voltageChange = 0f;
            return;
        }

        if (legs == null || legs.Length < 2 ||
            legs[0].node == null || legs[1].node == null)
        {
            current = 0f;
            voltageChange = 0f;
            return;
        }

        float newVoltage = legs[0].node.voltage - legs[1].node.voltage;
        float change = newVoltage - V_prev;

        float newCurrent = capacitance * change / deltaTime;

        SetMeasurements(newVoltage, newCurrent);
        voltageChange = change;
        V_prev = newVoltage;
    }

    public override void SetValue(float value)
    {
        capacitance = Mathf.Max(value, 1e-12f);

        bool hadDamage = isFailed || stress > 0f;

        isFailed = false;
        stress = 0f;
        ResetCharge();

        if (hadDamage)
        {
            onStressChanged?.Invoke(0f);
            onRepaired?.Invoke();

            if (_solver == null)
                _solver = FindAnyObjectByType<CircuitSolver>();
            if (_solver != null)
                _solver.Solve();
        }
    }

    public override void ResetState()
    {
        // A real capacitor keeps its charge when you pull it out of the
        // circuit. Only the current stops. Use Reset Charge to empty it.
        current = 0f;
        voltageChange = 0f;
    }

    [ContextMenu("Reset Charge")]
    public void ResetCharge()
    {
        V_prev = 0f;
        voltageChange = 0f;
        current = 0f;
        SetMeasurements(0f, 0f);
    }

    [ContextMenu("Repair Capacitor")]
    public void Repair()
    {
        bool hadDamage = isFailed || stress > 0f;

        isFailed = false;
        stress = 0f;
        ResetCharge();

        if (hadDamage)
        {
            onStressChanged?.Invoke(0f);
            onRepaired?.Invoke();

            if (_solver == null)
                _solver = FindAnyObjectByType<CircuitSolver>();
            if (_solver != null)
                _solver.Solve();
        }
    }

    [ContextMenu("Simulate Failure")]
    public void SimulateFailure()
    {
        Fail("overcurrent");
    }

    private void Fail(string cause)
    {
        if (isFailed) return;

        isFailed = true;
        stress = 1f;

        float failVoltage = voltage;
        float failCurrent = current;
        V_prev = 0f;
        current = 0f;
        charge = 0f;
        voltage = 0f;
        voltageChange = 0f;

        string detail;
        if (cause == "overvoltage" && ratedVoltage > 0f)
        {
            detail = $"overvoltage ({failVoltage:F1} V across a {ratedVoltage:F0} V rated capacitor)";
        }
        else if (cause == "overcurrent")
        {
            float maxSafe = MaxSafeCurrent;
            detail = $"overcurrent ({failCurrent * 1000f:F0} mA over the {maxSafe * 1000f:F0} mA limit)";
        }
        else
        {
            detail = "overstress";
        }

        Debug.Log($"[Capacitor {GetInstanceID()}] Failed open from {detail}.");

        onVoltageChanged?.Invoke(0f);
        onStressChanged?.Invoke(1f);
        onFailed?.Invoke();

        if (_solver == null)
            _solver = FindAnyObjectByType<CircuitSolver>();
        if (_solver != null)
            _solver.Solve();
    }

    private void SetMeasurements(float newVoltage, float newCurrent)
    {
        voltage = newVoltage;
        current = newCurrent;
        charge = capacitance * voltage;

        onVoltageChanged?.Invoke(voltage);
    }
}
