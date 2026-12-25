using System.Collections.Generic;
using UnityEngine;

public class LEDComponent : CircuitComponent
{
    [Header("LED Properties")]
    public float forwardVoltage = 2.0f;
    public float maxSafeCurrent = 0.030f;
    float ledResistance;
    public Color ledColor = Color.red;

    public enum LEDColorType { Infrared, Red, Orange, Yellow, Green, Blue, White, UltraViolet }

    // Must match the order of values in Assets/Scriptable Objs/LED.asset.
    private static readonly LEDColorType[] ColorOrder =
    {
        LEDColorType.Infrared,
        LEDColorType.Red,
        LEDColorType.Orange,
        LEDColorType.Yellow,
        LEDColorType.Green,
        LEDColorType.White,
        LEDColorType.Blue,
        LEDColorType.UltraViolet
    };

    [Header("Color")]
    public LEDColorType colorType = LEDColorType.Red;

    [Header("Diode Model")]
    [Tooltip("Series resistance used while the LED is ON. Keeps the Vf source from being ideal.")]
    public float onResistance = 10f;

    [Header("Brightness")]
    [Tooltip("Currents below this are treated as visually off. A real LED is invisible at a few microamps.")]
    public float minGlowCurrent = 0.00001f; // 10 uA

    [Tooltip("How brightness follows current. 1 = linear, 0.5 = square root (closer to how the eye sees it).")]
    [Range(0.1f, 1f)] public float brightnessExponent = 0.5f;

    [Tooltip("Emission and light intensity when the LED carries maxSafeCurrent.")]
    public float maxEmission = 2f;

    [HideInInspector] public bool isOn = false;
    [HideInInspector] public float current = 0f;

    [Header("Guided Diagnostics (read only)")]
    [HideInInspector] public bool polarityReversed = false;
    [HideInInspector] public bool overcurrentWarning = false;
    [HideInInspector] public float overcurrentCurrent = 0f;


    [Header("Visuals")]
    public MeshRenderer bulbRender;
    public Material bulbGlowMaterial;
    public Material ledMat;
    public Light glowLight;
    public ParticleSystem[] blownParticles;

    [Header("LED Colors")]
    public Color infraredColor;
    public Color redColor;
    public Color orangeColor;
    public Color yellowColor;
    public Color greenColor;
    public Color blueColor;
    public Color whiteColor;
    public Color ultraVioletColor;


    public Mesh ledTopPartBrokenMesh;
    public Mesh ledBottomBrokenPartMesh;
    public Material blownMaterial;


    private LEDAudioController ledAudioController;
    private float lastReportedOffDrop = float.NaN;




    public enum LEDState {Off, Glowing, Blown};
    public LEDState currentState = LEDState.Off;

    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");


    private void Start()
    {
        currentState = LEDState.Off;
        ledAudioController = GetComponent<LEDAudioController>();

        // ledResistance was never initialised, causing a divide-by-zero (NaN current)
        // in Simulate(). Derive a sane dynamic resistance from Vf / Imax.
        if (maxSafeCurrent > 0f && forwardVoltage > 0f)
            ledResistance = forwardVoltage / maxSafeCurrent;
        else
            ledResistance = 100f;

        if (onResistance <= 0f)
            onResistance = 10f;

        if (brightnessExponent <= 0f)
            brightnessExponent = 0.5f;

        if (minGlowCurrent < 0f)
            minGlowCurrent = 0f;

        if (maxEmission <= 0f)
            maxEmission = 2f;

        isOn = false;
        current = 0f;
    }

    public override bool CanSnap => currentState != LEDState.Blown;

    public override void UpdateState(float deltaTime, Dictionary<string, Node> nodeMap)
    {
        //no need to update
    }

    public override void Simulate(CircuitSolver solver)
    {
        overcurrentWarning = false;
        overcurrentCurrent = 0f;
        polarityReversed = false;

        if (currentState == LEDState.Blown) return;

        //if two legs are not connected then LED will not glow
        if (!IsFullyConnected())
        {
            current = 0f;
            SetState(LEDState.Off);
            return;
        }

        //here we are passing leg[0] and leg[1] because this method automatically takes legs from circuitComponent
        float voltageDrop = GetVoltageDrop(0, 1);

        // The solver decides whether the LED conducts. If it is off, or the
        // solved drop is below Vf (with a small tolerance), the LED is dark.
        if (!isOn || voltageDrop < forwardVoltage - 1e-4f)
        {
            current = 0f;

            // A full powered loop driving the LED backwards is a reversal.
            polarityReversed = voltageDrop < -0.1f && solver != null && solver.HasCompleteLoop;

            // Report once when the LED goes dark, or when the solved drop
            // changes noticeably. This avoids logging the same message every
            // simulation step.
            bool shouldReport = currentState != LEDState.Off
                || float.IsNaN(lastReportedOffDrop)
                || Mathf.Abs(lastReportedOffDrop - voltageDrop) > 0.05f;

            if (shouldReport)
            {
                if (voltageDrop < 0f)
                {
                    Debug.Log($"[LED {GetInstanceID()}] Polarity is reversed: " +
                              $"{voltageDrop:F3} V. Swap the two legs.");
                }
                else
                {
                    Debug.Log($"[LED {GetInstanceID()}] Off: {voltageDrop:F3} V is below its " +
                              $"forward voltage {forwardVoltage:F2} V " +
                              $"(needs {forwardVoltage - voltageDrop:F2} V more).");
                }

                lastReportedOffDrop = voltageDrop;
            }

            SetState(LEDState.Off);
            return;
        }

        lastReportedOffDrop = float.NaN;

        // Real current comes from the same model the solver used: the LED holds
        // Vf and the rest of the drop is across its on-resistance.
        float resistance = Mathf.Max(onResistance, 0.001f);
        current = Mathf.Max(0f, (voltageDrop - forwardVoltage) / resistance);

        if (current > maxSafeCurrent)
        {
            // Guided mode warns before damage. Run Anyway clears the flag so
            // the simulated outcome can happen.
            if (solver != null && solver.suppressLedBurnout)
            {
                overcurrentWarning = true;
                overcurrentCurrent = current;
                SetState(LEDState.Off);
                return;
            }

            if (currentState != LEDState.Blown)
                Debug.Log($"[LED {GetInstanceID()}] Blown at {current * 1000f:F1} mA " +
                          $"(limit {maxSafeCurrent * 1000f:F1} mA)");

            SetState(LEDState.Blown);
        }
        else if (current < minGlowCurrent)
        {
            // The LED is conducting a tiny amount of current, but at microamps it
            // is invisible in real life. Keep the electrical state (isOn) alone;
            // only the visual is switched off.
            if (currentState != LEDState.Off)
            {
                Debug.Log($"[LED {GetInstanceID()}] Off (too little current: " +
                          $"{current * 1000000f:F2} uA, needs {minGlowCurrent * 1000000f:F1} uA)");
            }

            SetState(LEDState.Off);
        }
        else
        {
            if (currentState != LEDState.Glowing)
                Debug.Log($"[LED {GetInstanceID()}] Glowing at {current * 1000f:F2} mA");

            SetState(LEDState.Glowing);
        }
    }

    public override void Stamp(float[,] G, float[] I, List<Node> unknownNodes, float deltaTime)
    {
        // A blown LED is physically open.
        if (currentState == LEDState.Blown) return;
        if (!isOn) return;

        Node anode = legs[0].node;
        Node cathode = legs[1].node;

        if (anode == null || cathode == null) return;
        if (anode == cathode) return;

        float resistance = Mathf.Max(onResistance, 0.001f);
        float g = 1f / resistance;
        float vf = forwardVoltage;

        int indexA = unknownNodes.IndexOf(anode);
        int indexB = unknownNodes.IndexOf(cathode);

        // Conductance part of the Norton equivalent.
        if (indexA >= 0) G[indexA, indexA] += g;
        if (indexB >= 0) G[indexB, indexB] += g;

        if (indexA >= 0 && indexB >= 0)
        {
            G[indexA, indexB] -= g;
            G[indexB, indexA] -= g;
        }

        // Known-node voltage contributions.
        if (indexA < 0 && indexB >= 0) I[indexB] += g * anode.voltage;
        if (indexB < 0 && indexA >= 0) I[indexA] += g * cathode.voltage;

        // Current source part of the Norton equivalent: pushes g * Vf from
        // cathode to anode.
        if (indexA >= 0) I[indexA] += g * vf;
        if (indexB >= 0) I[indexB] -= g * vf;
    }

    public override void ResetState()
    {
        isOn = false;
        current = 0f;
        lastReportedOffDrop = float.NaN;
        polarityReversed = false;
        overcurrentWarning = false;
        overcurrentCurrent = 0f;

        if (currentState == LEDState.Blown) return;
        currentState = LEDState.Off;
        ApplyOff();
    }

    public override void SetValue(float value)
    {
        if (bulbRender != null)
            bulbGlowMaterial = bulbRender.material;

        if (ledMat != null)
            ledMat = new Material(ledMat);



        forwardVoltage = value;
        isOn = false;
        current = 0f;
        lastReportedOffDrop = float.NaN;
        polarityReversed = false;
        overcurrentWarning = false;
        overcurrentCurrent = 0f;

        if (forwardVoltage <= 2.2f && forwardVoltage >= 1.8f)
            maxSafeCurrent = 0.030f;
        else if (forwardVoltage >= 3.0f && forwardVoltage <= 3.6f)
            maxSafeCurrent = 0.025f;
        else
            maxSafeCurrent = 0.050f;

            
        ledResistance = forwardVoltage / maxSafeCurrent;
    }

    public override void SetValue(float value, int optionIndex)
    {
        SetValue(value);

        if (optionIndex >= 0 && optionIndex < ColorOrder.Length)
            SetColorType(ColorOrder[optionIndex]);
    }

    public void SetColorType(LEDColorType type)
    {
        colorType = type;

        switch (type)
        {
            case LEDColorType.Infrared:
                AssignColor(infraredColor);
                break;
            case LEDColorType.Red:
                AssignColor(redColor);
                break;
            case LEDColorType.Orange:
                AssignColor(orangeColor);
                break;
            case LEDColorType.Yellow:
                AssignColor(yellowColor);
                break;
            case LEDColorType.Green:
                AssignColor(greenColor);
                break;
            case LEDColorType.Blue:
                AssignColor(blueColor);
                break;
            case LEDColorType.White:
                AssignColor(whiteColor);
                break;
            case LEDColorType.UltraViolet:
                AssignColor(ultraVioletColor);
                break;
        }
    }

    private void AssignColor(Color color)
    {
        this.ledColor = color;

        if (ledMat == null)
            return;

        ledMat.color = color;

        MeshRenderer ledTopRenderer = transform.Find("Exposy_Case").GetComponent<MeshRenderer>();
        MeshRenderer ledBottomRenderer = transform.Find("Flat_Spot").GetComponent<MeshRenderer>();

        if (ledTopRenderer != null && ledBottomRenderer != null)
        {
            ledTopRenderer.material = ledMat;
            ledBottomRenderer.material = ledMat;
        }
    }

    private void SetState(LEDState newState)
    {
        if (currentState == LEDState.Blown) return;

        currentState = newState;

        switch(newState)
        {
            case LEDState.Glowing:
                ApplyGlow();
                break;
            case LEDState.Off:
                ApplyOff();
                break;
            case LEDState.Blown:
                ApplyBlown();
                break;
        }
    }


    private void ApplyOff()
    {
        if(bulbGlowMaterial != null)
        {
            bulbGlowMaterial.DisableKeyword("_EMISSION");
            bulbGlowMaterial.SetColor(EmissionColor, Color.black);
            bulbGlowMaterial.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        if(glowLight != null)
        {
            glowLight.enabled = false;
        }

        ledAudioController?.StopLEDHumSound();
    }

    private void ApplyGlow()
    {
        // Scale the visual output with the real current. There is no artificial
        // floor any more: a small current gives a faint light, and the
        // minGlowCurrent cutoff in Simulate() makes microamps look completely off.
        float ratio = maxSafeCurrent > 0f ? Mathf.Clamp01(current / maxSafeCurrent) : 1f;
        float visual = Mathf.Pow(ratio, brightnessExponent);
        float emission = maxEmission * visual;

        if (bulbGlowMaterial != null)
        {
            bulbGlowMaterial.EnableKeyword("_EMISSION");
            bulbGlowMaterial.SetColor(EmissionColor, ledColor * emission);
            bulbGlowMaterial.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        if (glowLight != null)
        {
            glowLight.enabled = true;
            glowLight.color = ledColor;
            glowLight.intensity = emission;
        }

        ledAudioController?.PlayLEDHumSound();
    }

    private void ApplyBlown()
    {
        if(blownParticles != null)
        {
            foreach(ParticleSystem effect in blownParticles)
                effect.Play();
        }

        MeshFilter topMeshFilter = transform.Find("Exposy_Case").GetComponent<MeshFilter>();
        MeshFilter bottomMeshFilter = transform.Find("Flat_Spot").GetComponent<MeshFilter>();
        MeshRenderer mr = transform.Find("Exposy_Case").GetComponent<MeshRenderer>();
        MeshRenderer mr2 = transform.Find("Flat_Spot").GetComponent<MeshRenderer>();

        if (topMeshFilter != null && bottomMeshFilter != null)
        {
            topMeshFilter.mesh = ledTopPartBrokenMesh;
            bottomMeshFilter.mesh = ledBottomBrokenPartMesh;
            mr.material = blownMaterial;
            mr2.material = blownMaterial;
        }

        ledAudioController?.StopLEDHumSound();
        ledAudioController?.PlayLEDBlownSound();


        Invoke(nameof(ApplyOff), 0.1f);
    }


}
