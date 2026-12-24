using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;

public class ResisterComponent : CircuitComponent
{
    [Header("Resistance")]
    [Tooltip("Value printed on the resistor (the colour-code value).")]
    public float nominalResistance = 220f;

    [Tooltip("Actual value used by the solver. It includes the manufacturing tolerance.")]
    public float resistance = 220f;

    [Header("Tolerance")]
    [Tooltip("Manufacturing tolerance in percent. Gold band = 5, brown = 1, 0 = exact.")]
    public float tolerancePercent = 5f;

    [Tooltip("Roll a new random value when the resistor is spawned or its value changes.")]
    public bool randomizeOnSpawn = true;

    [Header("Power Rating")]
    [Tooltip("Maximum safe power in watts. A common breadboard resistor is 0.25 W.")]
    public float powerRating = 0.25f;

    [Header("Overheating")]
    [Tooltip("Heat gained per second for every 1x the rated power is exceeded.")]
    public float heatGainPerSecond = 0.12f;

    [Tooltip("Heat lost per second when the resistor is at or below its rating.")]
    public float coolPerSecond = 0.2f;

    [Tooltip("Heat level (0..1) where smoke / hot visuals should start.")]
    public float overheatVisualThreshold = 0.6f;

    [Header("Overheat Visuals (optional)")]
    public ParticleSystem[] overheatParticles;

    [Header("Events (optional)")]
    [Tooltip("Fires whenever the heat value changes. Use it for material colours, glow, etc.")]
    public UnityEvent<float> onHeatChanged;

    [Tooltip("Fires once when the resistor fails from overheating.")]
    public UnityEvent onOverheated;

    [Header("Measurements (read only)")]
    [HideInInspector] public float current = 0f;
    [HideInInspector] public float power = 0f;
    [Range(0f, 1f)] public float heat = 0f;
    [HideInInspector] public bool isOverheated = false;
    [HideInInspector] public bool isOpen = false;

    [Header("Color Code Materials")]
    public Material[] digitalMaterials;
    public Material goldMaterial;

    public MeshRenderer meshRenderer;

    private const int SLOT_BAND_1 = 4;
    private const int SLOT_BAND_2 = 3;
    private const int SLOT_MULTIPLIER = 2;
    private const int SLOT_TOLERANCE = 1;

    private CircuitSolver solver;
    private bool toleranceApplied;
    private bool particlesPlaying;
    private float lastReportedHeat = -1f;

    private void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();

        if (nominalResistance <= 0f)
            nominalResistance = resistance;

        if (powerRating <= 0f)
            powerRating = 0.25f;
    }

    private void Start()
    {
        solver = FindAnyObjectByType<CircuitSolver>();

        if (heatGainPerSecond <= 0f) heatGainPerSecond = 0.12f;
        if (coolPerSecond <= 0f) coolPerSecond = 0.2f;

        // Resistors placed directly in the scene also get one tolerance roll.
        // Shop-spawned resistors already get one through SetValue().
        if (!toleranceApplied)
        {
            if (nominalResistance <= 0f) nominalResistance = resistance;

            if (randomizeOnSpawn)
            {
                RollTolerance();
            }
            else
            {
                resistance = nominalResistance;
                toleranceApplied = true;
            }
        }

        AppyColorCode(nominalResistance);
    }

    private void Update()
    {
        if (isOpen || isOverheated) return;

        // A resistor only heats up while it is actually in the circuit.
        if (power > powerRating && IsFullyConnected())
        {
            float overload = power / powerRating;
            heat += (overload - 1f) * heatGainPerSecond * Time.deltaTime;
        }
        else
        {
            heat -= coolPerSecond * Time.deltaTime;
        }

        heat = Mathf.Clamp01(heat);

        if (!Mathf.Approximately(heat, lastReportedHeat))
        {
            lastReportedHeat = heat;
            onHeatChanged?.Invoke(heat);
        }

        UpdateOverheatVisuals();

        if (heat >= 1f)
            Overheat();
    }

    public override void Simulate(CircuitSolver solver)
    {
        if (isOpen || !IsFullyConnected())
        {
            current = 0f;
            power = 0f;
            return;
        }

        current = GetVoltageDrop(0, 1) / Mathf.Max(resistance, 0.001f);

        // Power is always positive, no matter which way the current flows.
        power = current * current * resistance;
    }

    public override void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime)
    {
        // A failed resistor is an open circuit.
        if (isOpen) return;

        Node nodeA = legs[0].node;
        Node nodeB = legs[1].node;

        if (nodeA == null || nodeB == null) return;

        float g = 1f / Mathf.Max(resistance, 0.001f);

        int indexA = unknownNodes.IndexOf(nodeA); //we get -1 if node is not found in the list i.e, node is known
        int indexB = unknownNodes.IndexOf(nodeB);


        //situation 1: when both nodes are unknown
        if (indexA >= 0 && indexB >= 0)
        {
            G[indexA, indexA] += g;
            G[indexB, indexB] += g;
            G[indexA, indexB] -= g;
            G[indexB, indexA] -= g;
        }
        //situation 2: when A is known and B unknown
        else if(indexA < 0 && indexB >= 0)
        {
            G[indexB, indexB] += g;
            I[indexB] += g * nodeA.voltage;
        }
        //situation 3: when B is known and A unknown
        else if (indexA >= 0 && indexB < 0)
        {
            G[indexA, indexA] += g;
            I[indexA] += g * nodeB.voltage;
        }
    }

    public override void ResetState()
    {
        current = 0f;
        power = 0f;
    }

    public override void UpdateState(float deltaTime, Dictionary<string, Node> nodeMap)
    {
        //no need to update
    }

    public override void SetValue(float value)
    {
        nominalResistance = Mathf.Max(0.001f, value);

        isOpen = false;
        isOverheated = false;
        heat = 0f;
        current = 0f;
        power = 0f;
        lastReportedHeat = -1f;

        StopOverheatParticles();
        onHeatChanged?.Invoke(0f);

        RollTolerance();
        AppyColorCode(nominalResistance);
    }

    public void RollTolerance()
    {
        nominalResistance = Mathf.Max(0.001f, nominalResistance);
        toleranceApplied = true;

        if (tolerancePercent <= 0f)
        {
            resistance = nominalResistance;
            return;
        }

        float factor = 1f + Random.Range(-tolerancePercent, tolerancePercent) / 100f;
        resistance = Mathf.Max(0.001f, nominalResistance * factor);
    }

    [ContextMenu("Re-roll Tolerance")]
    public void RerollTolerance()
    {
        RollTolerance();
        AppyColorCode(nominalResistance);
    }

    [ContextMenu("Repair Resistor")]
    public void Repair()
    {
        isOpen = false;
        isOverheated = false;
        heat = 0f;
        current = 0f;
        power = 0f;
        lastReportedHeat = -1f;

        StopOverheatParticles();
        onHeatChanged?.Invoke(0f);

        if (solver != null) solver.Solve();
    }

    private void UpdateOverheatVisuals()
    {
        bool shouldPlay = heat >= overheatVisualThreshold;

        if (shouldPlay && !particlesPlaying)
        {
            PlayOverheatParticles();
        }
        else if (!shouldPlay && particlesPlaying)
        {
            StopOverheatParticles();
        }
    }

    private void PlayOverheatParticles()
    {
        if (overheatParticles == null) return;

        foreach (ParticleSystem effect in overheatParticles)
        {
            if (effect != null) effect.Play();
        }

        particlesPlaying = true;
    }

    private void StopOverheatParticles()
    {
        if (overheatParticles == null) return;

        foreach (ParticleSystem effect in overheatParticles)
        {
            if (effect != null) effect.Stop();
        }

        particlesPlaying = false;
    }

    private void Overheat()
    {
        Debug.Log($"[Resistor] Overheated at {power:0.00} W (rating {powerRating:0.00} W). It failed open.");

        isOverheated = true;
        isOpen = true;       // real resistors usually fail open
        heat = 1f;

        PlayOverheatParticles();
        onHeatChanged?.Invoke(1f);
        onOverheated?.Invoke();

        // Let the rest of the circuit react immediately (the LED goes off,
        // another parallel branch takes the current, etc.).
        if (solver == null) solver = FindAnyObjectByType<CircuitSolver>();
        if (solver != null) solver.Solve();
    }

    private void AppyColorCode(float value)
    {
        if (meshRenderer == null || digitalMaterials == null || digitalMaterials.Length < 10)
        {
            Debug.LogWarning($"Resistor Comp: meshRender is not assigned or color palatte is not assigned, materials length: {(digitalMaterials == null ? 0 : digitalMaterials.Length)}");
            return;
        }

        // While the burnt-out visual is swapped in, the body renderer only has
        // the single charred material. Leave it alone; the VFX controller calls
        // RefreshColorCode() once it restores the original mesh/materials.
        if (meshRenderer.sharedMaterials == null || meshRenderer.sharedMaterials.Length <= SLOT_BAND_1)
            return;

        value = Mathf.Max(0.001f, value);

        float log = Mathf.Log10(value);
        int exponent = Mathf.FloorToInt(log);

        int firstDigit = Mathf.FloorToInt(value/Mathf.Pow(10, exponent));
        int secondDigit = Mathf.FloorToInt(value / Mathf.Pow(10, exponent - 1) % 10);
        

        int multiplierPower = exponent - 1;

        Material[] currentMaterials = meshRenderer.materials;
        if (currentMaterials == null || currentMaterials.Length <= SLOT_BAND_1)
            return;

        currentMaterials[SLOT_BAND_1] = digitalMaterials[firstDigit];
        currentMaterials[SLOT_BAND_2] = digitalMaterials[secondDigit];

        if (multiplierPower >= 0 && multiplierPower < 10)
            currentMaterials[SLOT_MULTIPLIER] = digitalMaterials[multiplierPower];
        else if (multiplierPower < 0)
            currentMaterials[SLOT_MULTIPLIER] = digitalMaterials[0];

        currentMaterials[SLOT_TOLERANCE] = goldMaterial;

        meshRenderer.materials = currentMaterials;
    }

    /// <summary>
    /// Re-applies the colour bands for the current nominal value. Call this
    /// after restoring the original body renderer from the burnt-out swap.
    /// </summary>
    [ContextMenu("Refresh Colour Code")]
    public void RefreshColorCode()
    {
        AppyColorCode(nominalResistance);
    }
}
