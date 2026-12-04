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

    [Header("Events (optional)")]
    [Tooltip("Fires every simulation step with the capacitor voltage. Use it for the charging/discharging visuals.")]
    public UnityEvent<float> onVoltageChanged;

    // Voltage from the previous simulation step. A capacitor cannot change its
    // voltage instantly, so this is what makes the RC charging curve possible.
    private float V_prev = 0f;

    public float StoredEnergy => 0.5f * capacitance * voltage * voltage;

    private void Start()
    {
        if (capacitance <= 0f)
            capacitance = 0.001f;
    }

    public override void Simulate(CircuitSolver solver)
    {
        // Nothing to visualise here; voltage/current are updated in UpdateState.
    }

    public override void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime)
    {
        if (deltaTime <= 0f) return;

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
        ResetCharge();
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
        SetMeasurements(0f, 0f);
    }

    private void SetMeasurements(float newVoltage, float newCurrent)
    {
        voltage = newVoltage;
        current = newCurrent;
        charge = capacitance * voltage;

        onVoltageChanged?.Invoke(voltage);
    }
}
