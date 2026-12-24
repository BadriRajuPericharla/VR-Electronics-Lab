using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// On-component capacitor feedback. No UI:
///   * The can itself fills from the bottom up with a vivid glowing colour
///     (cyan while charging, amber while discharging, soft blue while holding).
///     The filled height follows the capacitor voltage and drains back down
///     when the capacitor discharges.
///   * The capacitor model's missing / short leads are extended at runtime with
///     two longer metal terminals so they are visible and easy to seat in the
///     breadboard.
///   * When the capacitor is overstressed (overvoltage / reverse polarity) the
///     can fill pulses red, faint smoke vents from the top and small sparks
///     crackle right before it fails.
///   * A real vented failure: quick pop / flash at the top vent, then a steady
///     pressurized jet of thick white smoke for about six seconds while the
///     can stays intact (subtly bulged with a torn vent and scorch marks).
///
/// All changes are additive: the original mesh and materials are cached and
/// restored when the capacitor is repaired via <see cref="CapacitorComponent.Repair"/>.
/// </summary>
[DisallowMultipleComponent]
public class CapacitorVisualVFX : MonoBehaviour
{
    [Header("Sources")]
    public CapacitorComponent capacitor;
    public MeshRenderer bodyRenderer;

    [Header("Charge Fill")]
    [Tooltip("Voltage that fills the whole can. 5 V fills it completely for the 5 V lab supply.")]
    public float fullScaleVoltage = 5f;
    [Tooltip("How fast the visual fill follows the real voltage (fraction of the can per second).")]
    public float fillFollowSpeed = 6f;
    public Color chargingColor = new Color(0.05f, 0.78f, 1f, 1f);
    public Color dischargingColor = new Color(1f, 0.42f, 0.08f, 1f);
    public Color holdingColor = new Color(0.16f, 0.46f, 1f, 1f);
    public Color warningColor = new Color(1f, 0.09f, 0.03f, 1f);
    [Range(0f, 3f)] public float fillGlow = 1.25f;
    [Range(0f, 1f)] public float fillTint = 0.72f;
    [Range(0f, 3f)] public float edgeGlow = 1.5f;
    [Range(0.005f, 0.25f)] public float edgeWidth = 0.06f;
    [Range(0.001f, 0.2f)] public float fillSoftness = 0.012f;

    [Tooltip("Optional override. Auto-loaded from Resources/Capacitor if empty.")]
    public Material chargeMaterial;
    public string chargeMaterialResource = "Capacitor/CapacitorCharge_Mat";

    [Header("Extended Terminals")]
    [Tooltip("Radius of the added leads in capacitor local model units.")]
    public float leadRadius = 0.0048f;
    [Tooltip("Top of the added leads (hidden just inside the bottom of the can).")]
    public float leadTopY = -0.128f;
    [Tooltip("Bottom tip of the added leads. The ComponentLeg transforms use the same Y.")]
    public float leadTipY = -0.34f;
    public float leadX = -0.0045f;
    // One breadboard hole pitch (0.0592 = 2.54 mm) each side of centre, so the
    // leads sit 5.08 mm apart (first and third hole, 1000 uF radial lead pitch).
    public float leadZPos = 0.0592f;
    public float leadZNeg = -0.0592f;
    [Tooltip("Metallic colour of the added leads.")]
    public Color leadColor = new Color(0.66f, 0.68f, 0.72f, 1f);

    [Header("Blown Body")]
    [Tooltip("Mesh swapped onto the body when the capacitor vents and fails. Auto-loaded from Resources if empty.")]
    public Mesh blownMesh;
    [Tooltip("Material for the burst mesh (Custom/CapacitorBlown). Auto-loaded from Resources if empty.")]
    public Material blownMaterial;
    public string blownResourcesPath = "Capacitor";

    [Header("Audio")]
    public AudioClip burstSound;
    public string burstSoundResource = "Capacitor/CapacitorBurst";
    [Range(0f, 1f)] public float burstSoundVolume = 1f;
    public float soundMinDistance = 0.3f;
    public float soundMaxDistance = 8f;
    public float soundPitch = 1f;

    [Header("Particles")]
    public ParticleSystem smokePlume;
    public ParticleSystem microSparks;
    public Light flashLight;

    [Header("Stress / Vent Burst Tuning")]
    [Range(0f, 1f)] public float warningSmokeStart = 0.18f;
    [Range(0f, 1f)] public float warningSparkStart = 0.62f;
    [Tooltip("Seconds of pressurized smoke jetting from the top vent after the seal pops.")]
    public float ventSmokeSeconds = 6f;
    [Tooltip("Steady smoke particles per second during the venting jet.")]
    public float ventSmokeRate = 60f;
    [Tooltip("Extra puffs emitted at the instant the seal pops.")]
    public float ventSmokeInitialBurst = 14f;
    public float flashSeconds = 0.16f;

    [Header("State (read only)")]
    public bool isBurst;

    // --- internals -----------------------------------------------------
    private static readonly int ChargeLevelId = Shader.PropertyToID("_ChargeLevel");
    private static readonly int FillColorId = Shader.PropertyToID("_FillColor");
    private static readonly int FillGlowId = Shader.PropertyToID("_FillGlow");
    private static readonly int FillTintId = Shader.PropertyToID("_FillTint");
    private static readonly int EdgeGlowId = Shader.PropertyToID("_EdgeGlow");
    private static readonly int EdgeWidthId = Shader.PropertyToID("_EdgeWidth");
    private static readonly int SoftnessId = Shader.PropertyToID("_Softness");

    private MaterialPropertyBlock _block;
    private MeshFilter _bodyMeshFilter;
    private Mesh _originalMesh;
    private Material[] _originalMaterials;
    private Material _runtimeChargeMaterial;
    private GameObject _leadObject;
    private Mesh _leadMesh;
    private Material _leadMaterial;

    private bool _swappedBody;
    private bool _assetsResolved;

    private float _displayFill;
    private float _burstTimer;
    private float _flash;
    private float _nextSparkTime;
    private bool _secondaryCrackle;
    private bool _particlesBuilt;
    private bool _stoppedBurstSmoke;
    private Transform _vfxRoot;
    private Vector3 _topLocal = new Vector3(0f, 0.204f, 0f);

    private AudioSource _audioSource;

    private static Texture2D _softDot;
    private static Material _smokeMat;
    private static Material _sparkMat;

    // ------------------------------------------------------------------
    private void Awake()
    {
        if (capacitor == null) capacitor = GetComponent<CapacitorComponent>();

        if (bodyRenderer == null) bodyRenderer = GetComponent<MeshRenderer>();
        if (bodyRenderer == null) bodyRenderer = GetComponentInChildren<MeshRenderer>(true);

        if (bodyRenderer != null)
        {
            _bodyMeshFilter = bodyRenderer.GetComponent<MeshFilter>();
            if (_bodyMeshFilter != null) _originalMesh = _bodyMeshFilter.sharedMesh;
            _originalMaterials = bodyRenderer.sharedMaterials;
        }

        _block = new MaterialPropertyBlock();

        CacheTopPoint();
        ResolveAssets();
        BuildLeadExtension();
        ApplyHealthyBody();
        BuildParticlesIfNeeded();
        BuildAudioIfNeeded();

        if (capacitor != null)
        {
            if (capacitor.onFailed != null) capacitor.onFailed.AddListener(OnCapacitorFailed);
            if (capacitor.onRepaired != null) capacitor.onRepaired.AddListener(OnCapacitorRepaired);
        }
    }

    private void Start()
    {
        if (smokePlume != null)
        {
            var emission = smokePlume.emission;
            emission.rateOverTime = 0f;
            if (!smokePlume.isPlaying) smokePlume.Play();
        }

        if (capacitor != null && capacitor.isFailed)
            TriggerBurstVisual(false);
    }

    private void OnDestroy()
    {
        if (capacitor != null)
        {
            if (capacitor.onFailed != null) capacitor.onFailed.RemoveListener(OnCapacitorFailed);
            if (capacitor.onRepaired != null) capacitor.onRepaired.RemoveListener(OnCapacitorRepaired);
        }

        if (_leadMesh != null) Destroy(_leadMesh);
        if (_leadMaterial != null) Destroy(_leadMaterial);
        if (_runtimeChargeMaterial != null) Destroy(_runtimeChargeMaterial);
    }

    private void OnCapacitorFailed()
    {
        TriggerBurstVisual(true);
    }

    private void OnCapacitorRepaired()
    {
        ResetVisual();
    }

    // ------------------------------------------------------------------
    private void Update()
    {
        if (capacitor == null) return;

        // Keep the visuals in step even if Repair() / SetValue() was called
        // from a context menu without firing events.
        if (capacitor.isFailed && !isBurst)
            TriggerBurstVisual(false);
        else if (!capacitor.isFailed && isBurst)
            ResetVisual();

        float dt = Time.deltaTime;

        if (isBurst)
            TickBurst(dt);
        else
            UpdateChargeVisual(dt);

        UpdateEmitterPositions();
        UpdateParticles(dt);
    }

    // ------------------------------------------------------------------
    // Charge fill on the can itself
    // ------------------------------------------------------------------
    private void UpdateChargeVisual(float dt)
    {
        if (bodyRenderer == null || _block == null || capacitor == null) return;
        if (isBurst || capacitor.isFailed) return;

        float v = capacitor.voltage;
        float c = capacitor.current;
        float stress = Mathf.Clamp01(capacitor.stress);

        float targetFill = Mathf.Clamp01(Mathf.Abs(v) / Mathf.Max(0.01f, fullScaleVoltage));
        _displayFill = Mathf.MoveTowards(_displayFill, targetFill, Mathf.Max(0.1f, fillFollowSpeed) * dt);

        float powerIn = v * c;
        const float powerThreshold = 1e-4f;
        bool charging = powerIn > powerThreshold;
        bool discharging = powerIn < -powerThreshold;

        Color fillColor;
        float glow;
        float edge;

        if (stress > 0.01f)
        {
            // Overstress takes over the can: red pulsing fill and bright edge.
            Color active = charging ? chargingColor
                          : discharging ? dischargingColor
                          : holdingColor;
            fillColor = Color.Lerp(active, warningColor, Mathf.Clamp01(stress * 2f));
            float blink = 0.68f + 0.32f * Mathf.Sin(Time.time * Mathf.Lerp(8f, 24f, stress));
            glow = fillGlow * (0.95f + 0.85f * stress) * blink;
            edge = edgeGlow * (0.8f + 0.6f * stress) * blink;
        }
        else if (charging)
        {
            float pulse = 0.86f + 0.14f * Mathf.Sin(Time.time * 9f);
            fillColor = chargingColor;
            glow = fillGlow * 1.15f * pulse;
            edge = edgeGlow * 1.05f * pulse;
        }
        else if (discharging)
        {
            float pulse = 0.86f + 0.14f * Mathf.Sin(Time.time * 11f);
            fillColor = dischargingColor;
            glow = fillGlow * 1.08f * pulse;
            edge = edgeGlow * pulse;
        }
        else
        {
            // Holding charge: calm soft-blue glow, dimmer when nearly empty.
            fillColor = holdingColor;
            glow = fillGlow * Mathf.Lerp(0.45f, 0.82f, _displayFill);
            edge = edgeGlow * Mathf.Lerp(0.25f, 0.55f, _displayFill);
        }

        _block.SetFloat(ChargeLevelId, _displayFill);
        _block.SetColor(FillColorId, fillColor);
        _block.SetFloat(FillGlowId, glow);
        _block.SetFloat(FillTintId, fillTint);
        _block.SetFloat(EdgeGlowId, edge);
        _block.SetFloat(EdgeWidthId, edgeWidth);
        _block.SetFloat(SoftnessId, fillSoftness);
        bodyRenderer.SetPropertyBlock(_block);
    }

    // ------------------------------------------------------------------
    // Stress + vent burst effects
    // ------------------------------------------------------------------
    private void UpdateParticles(float dt)
    {
        if (!_particlesBuilt) return;

        UpdateEmitterPositions();

        if (isBurst)
        {
            // Smoke is driven by TickBurst. Here only the brief pop flash remains.
            if (flashLight != null)
            {
                flashLight.enabled = _flash > 0.01f;
                flashLight.intensity = _flash * _flash * 2.8f;
                flashLight.color = Color.Lerp(new Color(1f, 0.4f, 0.1f), new Color(1f, 0.86f, 0.62f), _flash);
            }
            return;
        }

        if (capacitor == null)
        {
            if (flashLight != null) flashLight.enabled = false;
            return;
        }

        float stress = Mathf.Clamp01(capacitor.stress);

        // Faint venting smoke once the seal starts weeping under stress.
        if (smokePlume != null)
        {
            var emission = smokePlume.emission;
            bool wantSmoke = stress >= warningSmokeStart;
            float t = Mathf.InverseLerp(warningSmokeStart, 1f, stress);

            emission.rateOverTime = wantSmoke ? Mathf.Lerp(1.5f, 16f, t) : 0f;

            var main = smokePlume.main;
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(new Color(0.55f, 0.55f, 0.53f, 0.25f), new Color(0.78f, 0.78f, 0.76f, 0.55f), t),
                Color.Lerp(new Color(0.45f, 0.45f, 0.44f, 0.2f), new Color(0.66f, 0.66f, 0.64f, 0.42f), t));

            if (wantSmoke)
            {
                if (!smokePlume.isPlaying) smokePlume.Play();
            }
            else if (smokePlume.isPlaying)
            {
                smokePlume.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        // Occasional crackle right before the seal gives way.
        if (microSparks != null && stress >= warningSparkStart)
        {
            if (Time.time >= _nextSparkTime)
            {
                float heat01 = Mathf.InverseLerp(warningSparkStart, 1f, stress);
                microSparks.Emit(Random.Range(1, 4));
                float interval = Mathf.Lerp(1.0f, 0.18f, heat01);
                _nextSparkTime = Time.time + interval * Random.Range(0.7f, 1.3f);
            }
        }

        if (flashLight != null)
        {
            // No flash while healthy; a dim red ember under high stress.
            if (stress > 0.55f)
            {
                float flicker = 0.7f + 0.3f * Mathf.PerlinNoise(Time.time * 13f, 0.23f);
                flashLight.enabled = true;
                flashLight.color = new Color(1f, 0.22f, 0.05f);
                flashLight.intensity = Mathf.Lerp(0f, 0.65f, Mathf.InverseLerp(0.55f, 1f, stress)) * flicker;
            }
            else
            {
                flashLight.enabled = false;
                flashLight.intensity = 0f;
            }
        }
    }

    /// <summary>
    /// Vented failure: the top seal pops, a quick pop flash and small spark
    /// fire, then a steady pressurized jet of thick white-gray smoke vents
    /// upward for ventSmokeSeconds while the can body stays intact.
    /// </summary>
    private void TriggerBurstVisual(bool playSound)
    {
        if (isBurst) return;

        isBurst = true;
        _burstTimer = 0f;
        _flash = 1f;
        _secondaryCrackle = false;
        _stoppedBurstSmoke = false;

        ResolveAssets();
        ApplyBlownBody();
        UpdateEmitterPositions();

        if (smokePlume != null)
        {
            var main = smokePlume.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.0f, 3.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.46f, 0.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.96f, 0.96f, 0.94f, 0.86f),
                new Color(0.8f, 0.8f, 0.78f, 0.64f));

            var emission = smokePlume.emission;
            emission.rateOverTime = Mathf.Max(1f, ventSmokeRate * 0.5f);
            smokePlume.Play();

            // Guaranteed upward puffs at the instant of the pop.
            Vector3 ventPoint = GetEmissionPoint();
            int puffs = Mathf.Max(1, Mathf.RoundToInt(ventSmokeInitialBurst));
            for (int i = 0; i < puffs; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float spread = Random.Range(0.10f, 0.38f);
                Vector3 dir = (Vector3.up + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * spread).normalized;

                var ep = new ParticleSystem.EmitParams();
                ep.position = ventPoint + Vector3.up * Random.Range(0f, 0.008f);
                ep.velocity = dir * Random.Range(0.45f, 0.85f);
                ep.startLifetime = Random.Range(1.8f, 3.0f);
                ep.startSize = Random.Range(0.03f, 0.072f);
                ep.startColor = new Color(0.93f, 0.93f, 0.91f, Random.Range(0.68f, 0.86f));
                smokePlume.Emit(ep, 1);
            }
        }

        // Short pop spark at the vent seam, with one tiny after-crackle.
        if (microSparks != null) microSparks.Emit(Random.Range(5, 9));

        if (flashLight != null)
        {
            flashLight.enabled = true;
            flashLight.color = new Color(1f, 0.86f, 0.62f);
            flashLight.intensity = 2.8f;
        }

        if (playSound)
            PlayBurstSound();

        Debug.Log("[CapacitorVisualVFX] Vent burst visual.");
    }

    private void TickBurst(float dt)
    {
        _burstTimer += dt;

        _flash = Mathf.MoveTowards(_flash, 0f, dt / Mathf.Max(0.02f, flashSeconds));

        if (smokePlume != null)
        {
            var emission = smokePlume.emission;
            float duration = Mathf.Max(0.5f, ventSmokeSeconds);

            if (_burstTimer < duration)
            {
                float k = Mathf.Clamp01(_burstTimer / duration);
                var main = smokePlume.main;

                // The jet is fastest when the seal first bursts, then eases off
                // while the pressurized gas keeps venting.
                main.startSpeed = new ParticleSystem.MinMaxCurve(
                    Mathf.Lerp(0.5f, 0.28f, k),
                    Mathf.Lerp(0.82f, 0.52f, k));

                float rate = ventSmokeRate;
                if (_burstTimer < 0.25f)
                {
                    rate = Mathf.Lerp(ventSmokeRate * 0.5f, ventSmokeRate, _burstTimer / 0.25f);
                }
                else
                {
                    float tailStart = Mathf.Max(0.5f, duration - 1.1f);
                    if (_burstTimer > tailStart)
                        rate = Mathf.Lerp(ventSmokeRate, ventSmokeRate * 0.3f,
                                          Mathf.InverseLerp(tailStart, duration, _burstTimer));
                }
                emission.rateOverTime = rate;
            }
            else if (!_stoppedBurstSmoke)
            {
                emission.rateOverTime = 0f;
                smokePlume.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                _stoppedBurstSmoke = true;
            }
        }

        // One tiny late crackle right after the pop.
        if (!_secondaryCrackle && _burstTimer >= 0.12f)
        {
            _secondaryCrackle = true;
            if (microSparks != null) microSparks.Emit(Random.Range(1, 4));
        }
    }

    [ContextMenu("Simulate Burst")]
    public void SimulateBurst()
    {
        if (capacitor != null)
            capacitor.SimulateFailure();
        else
            TriggerBurstVisual(true);
    }

    [ContextMenu("Reset Visual")]
    public void ResetVisual()
    {
        isBurst = false;
        _burstTimer = 0f;
        _flash = 0f;
        _stoppedBurstSmoke = false;
        _secondaryCrackle = false;
        _displayFill = 0f;

        ApplyHealthyBody();

        if (smokePlume != null)
        {
            var main = smokePlume.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.024f, 0.054f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.62f, 0.62f, 0.6f, 0.35f),
                new Color(0.45f, 0.45f, 0.44f, 0.25f));

            var emission = smokePlume.emission;
            emission.rateOverTime = 0f;
            smokePlume.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        if (microSparks != null) microSparks.Clear(true);

        if (flashLight != null)
        {
            flashLight.enabled = false;
            flashLight.intensity = 0f;
        }

        if (_block != null && bodyRenderer != null)
        {
            _block.SetFloat(ChargeLevelId, 0f);
            _block.SetColor(FillColorId, holdingColor);
            _block.SetFloat(FillGlowId, 0f);
            _block.SetFloat(FillTintId, fillTint);
            _block.SetFloat(EdgeGlowId, 0f);
            _block.SetFloat(EdgeWidthId, edgeWidth);
            _block.SetFloat(SoftnessId, fillSoftness);
            bodyRenderer.SetPropertyBlock(_block);
        }
    }

    // ------------------------------------------------------------------
    // Asset resolution + body swap
    // ------------------------------------------------------------------
    private void ResolveAssets()
    {
        if (_assetsResolved) return;
        _assetsResolved = true;

        if (chargeMaterial == null && !string.IsNullOrEmpty(chargeMaterialResource))
            chargeMaterial = Resources.Load<Material>(chargeMaterialResource);
        if (chargeMaterial == null)
            chargeMaterial = BuildRuntimeChargeMaterial();

        if (blownMesh == null && !string.IsNullOrEmpty(blownResourcesPath))
        {
            Mesh[] meshes = Resources.LoadAll<Mesh>(blownResourcesPath);
            Mesh fallback = null;
            foreach (Mesh mesh in meshes)
            {
                if (mesh == null) continue;
                if (fallback == null) fallback = mesh;
                if (mesh.name.IndexOf("Blown", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    blownMesh = mesh;
                    break;
                }
            }
            if (blownMesh == null) blownMesh = fallback;
        }

        if (blownMaterial == null && !string.IsNullOrEmpty(blownResourcesPath))
        {
            blownMaterial = Resources.Load<Material>(blownResourcesPath + "/CapacitorBlown_Mat");
            if (blownMaterial == null)
            {
                Material[] materials = Resources.LoadAll<Material>(blownResourcesPath);
                foreach (Material mat in materials)
                {
                    if (mat == null) continue;
                    if (mat.name.IndexOf("Blown", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        blownMaterial = mat;
                        break;
                    }
                }
            }
        }

        if (burstSound == null && !string.IsNullOrEmpty(burstSoundResource))
            burstSound = Resources.Load<AudioClip>(burstSoundResource);
    }

    private Material BuildRuntimeChargeMaterial()
    {
        Shader shader = Shader.Find("Custom/CapacitorChargeState");
        if (shader == null) return null;

        var mat = new Material(shader);
        mat.name = "CapacitorCharge_Runtime";

        Material src = _originalMaterials != null && _originalMaterials.Length > 0 ? _originalMaterials[0] : null;
        if (src != null)
        {
            if (src.HasProperty("_MainTex")) mat.SetTexture("_MainTex", src.GetTexture("_MainTex"));
            if (src.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
            if (src.HasProperty("_MetallicGlossMap")) mat.SetTexture("_MetallicGlossMap", src.GetTexture("_MetallicGlossMap"));
            if (src.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", src.GetFloat("_BumpScale"));
            if (src.HasProperty("_Metallic")) mat.SetFloat("_Metallic", src.GetFloat("_Metallic"));
            if (src.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", src.GetFloat("_Glossiness"));
            if (src.HasProperty("_GlossMapScale")) mat.SetFloat("_GlossMapScale", src.GetFloat("_GlossMapScale"));
            if (src.HasProperty("_Color")) mat.SetColor("_Color", src.GetColor("_Color"));
        }

        _runtimeChargeMaterial = mat;
        return mat;
    }

    private void CacheTopPoint()
    {
        if (_bodyMeshFilter == null) return;
        Mesh mesh = _bodyMeshFilter.sharedMesh;
        if (mesh == null) return;
        Bounds b = mesh.bounds;
        if (b.size.sqrMagnitude < 1e-10f) return;
        _topLocal = new Vector3(b.center.x, b.max.y + 0.004f, b.center.z);
    }

    private void ApplyHealthyBody()
    {
        _swappedBody = false;

        if (_bodyMeshFilter != null && _originalMesh != null)
            _bodyMeshFilter.sharedMesh = _originalMesh;

        if (bodyRenderer != null)
        {
            Material mat = chargeMaterial != null
                ? chargeMaterial
                : (_originalMaterials != null && _originalMaterials.Length > 0 ? _originalMaterials[0] : null);

            if (mat != null)
                bodyRenderer.sharedMaterials = new[] { mat };
            else if (_originalMaterials != null)
                bodyRenderer.sharedMaterials = _originalMaterials;
        }
    }

    private void ApplyBlownBody()
    {
        if (_swappedBody || bodyRenderer == null) return;

        ResolveAssets();
        if (_bodyMeshFilter == null || blownMesh == null) return;

        _bodyMeshFilter.sharedMesh = blownMesh;
        if (blownMaterial != null)
            bodyRenderer.sharedMaterials = new[] { blownMaterial };

        _swappedBody = true;
    }

    // ------------------------------------------------------------------
    // Extended terminals
    // ------------------------------------------------------------------
    private void BuildLeadExtension()
    {
        if (bodyRenderer == null) return;

        float top = leadTopY;
        float tip = Mathf.Min(leadTipY, top - 0.02f);
        float radius = Mathf.Max(leadRadius, 0.0005f);

        var go = new GameObject("ExtendedTerminals");
        go.transform.SetParent(bodyRenderer.transform, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;

        _leadMesh = CreateLeadMesh(radius, top, tip);
        var filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = _leadMesh;

        var renderer = go.AddComponent<MeshRenderer>();
        _leadMaterial = BuildLeadMaterial();
        if (_leadMaterial != null) renderer.sharedMaterial = _leadMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        renderer.receiveShadows = true;

        _leadObject = go;
    }

    private Material BuildLeadMaterial()
    {
        Shader standard = Shader.Find("Standard");
        if (standard == null) return null;

        var mat = new Material(standard);
        mat.name = "CapacitorLead_Runtime";
        mat.SetColor("_Color", leadColor);
        mat.SetFloat("_Metallic", 0.9f);
        mat.SetFloat("_Glossiness", 0.66f);
        return mat;
    }

    private Mesh CreateLeadMesh(float radius, float topY, float tipY)
    {
        const int sides = 10;
        var verts = new List<Vector3>(2 * (sides * 4 + 2));
        var normals = new List<Vector3>(2 * (sides * 4 + 2));
        var uvs = new List<Vector2>(2 * (sides * 4 + 2));
        var tris = new List<int>(2 * (sides * 8));

        float[] zCenters = { leadZPos, leadZNeg };

        foreach (float cz in zCenters)
        {
            float cx = leadX;

            // Smooth side wall: top ring then bottom ring.
            int sideStart = verts.Count;
            for (int ring = 0; ring < 2; ring++)
            {
                float y = ring == 0 ? topY : tipY;
                float v = ring == 0 ? 1f : 0f;
                for (int i = 0; i < sides; i++)
                {
                    float a = (i / (float)sides) * Mathf.PI * 2f;
                    float nx = Mathf.Cos(a);
                    float nz = Mathf.Sin(a);
                    verts.Add(new Vector3(cx + nx * radius, y, cz + nz * radius));
                    normals.Add(new Vector3(nx, 0f, nz));
                    uvs.Add(new Vector2(i / (float)sides, v));
                }
            }

            for (int i = 0; i < sides; i++)
            {
                int iNext = (i + 1) % sides;
                int topI = sideStart + i;
                int topN = sideStart + iNext;
                int botI = sideStart + sides + i;
                int botN = sideStart + sides + iNext;

                tris.Add(topI); tris.Add(topN); tris.Add(botN);
                tris.Add(topI); tris.Add(botN); tris.Add(botI);
            }

            // Bottom cap (facing -Y), visible at the lead tip.
            int botCenter = verts.Count;
            verts.Add(new Vector3(cx, tipY, cz));
            normals.Add(Vector3.down);
            uvs.Add(new Vector2(0.5f, 0.5f));
            int botCapStart = verts.Count;
            for (int i = 0; i < sides; i++)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                verts.Add(new Vector3(cx + Mathf.Cos(a) * radius, tipY, cz + Mathf.Sin(a) * radius));
                normals.Add(Vector3.down);
                uvs.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int i = 0; i < sides; i++)
            {
                int iNext = (i + 1) % sides;
                tris.Add(botCenter); tris.Add(botCapStart + i); tris.Add(botCapStart + iNext);
            }

            // Top cap (facing +Y), tucked just inside the bottom of the can.
            int topCenter = verts.Count;
            verts.Add(new Vector3(cx, topY, cz));
            normals.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 0.5f));
            int topCapStart = verts.Count;
            for (int i = 0; i < sides; i++)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                verts.Add(new Vector3(cx + Mathf.Cos(a) * radius, topY, cz + Mathf.Sin(a) * radius));
                normals.Add(Vector3.up);
                uvs.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f));
            }
            for (int i = 0; i < sides; i++)
            {
                int iNext = (i + 1) % sides;
                tris.Add(topCenter); tris.Add(topCapStart + iNext); tris.Add(topCapStart + i);
            }
        }

        var mesh = new Mesh();
        mesh.name = "CapacitorExtendedTerminals";
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // ------------------------------------------------------------------
    // Audio
    // ------------------------------------------------------------------
    private void BuildAudioIfNeeded()
    {
        ResolveAssets();
        if (_audioSource != null) return;

        var go = new GameObject("CapacitorBurstSound");
        go.transform.SetParent(transform, false);
        _audioSource = go.AddComponent<AudioSource>();
        _audioSource.playOnAwake = false;
        _audioSource.loop = false;
        _audioSource.spatialBlend = 1f;
        _audioSource.rolloffMode = AudioRolloffMode.Logarithmic;
        _audioSource.dopplerLevel = 0f;
        _audioSource.spread = 0f;
        _audioSource.volume = 1f;
        _audioSource.minDistance = Mathf.Max(0.05f, soundMinDistance);
        _audioSource.maxDistance = Mathf.Max(_audioSource.minDistance + 0.1f, soundMaxDistance);
    }

    private void PlayBurstSound()
    {
        ResolveAssets();
        if (burstSound == null) return;

        BuildAudioIfNeeded();
        if (_audioSource == null) return;

        _audioSource.transform.position = GetEmissionPoint();
        _audioSource.minDistance = Mathf.Max(0.05f, soundMinDistance);
        _audioSource.maxDistance = Mathf.Max(_audioSource.minDistance + 0.1f, soundMaxDistance);
        _audioSource.pitch = Mathf.Max(0.1f, soundPitch);
        _audioSource.volume = 1f;
        _audioSource.PlayOneShot(burstSound, Mathf.Clamp01(burstSoundVolume));
    }

    // ------------------------------------------------------------------
    // Emitter placement
    // ------------------------------------------------------------------
    private Vector3 GetEmissionPoint()
    {
        Transform reference = bodyRenderer != null ? bodyRenderer.transform : transform;
        return reference.TransformPoint(_topLocal);
    }

    private void UpdateEmitterPositions()
    {
        Vector3 point = GetEmissionPoint();

        if (smokePlume != null) smokePlume.transform.position = point;
        if (microSparks != null) microSparks.transform.position = point;
        if (flashLight != null) flashLight.transform.position = point + Vector3.up * 0.03f;
        if (_audioSource != null) _audioSource.transform.position = point;
    }

    // ------------------------------------------------------------------
    // Particle construction
    // ------------------------------------------------------------------
    private void BuildParticlesIfNeeded()
    {
        bool needsGenerated = smokePlume == null || microSparks == null || flashLight == null;

        if (needsGenerated)
        {
            var root = new GameObject("CapacitorBurstVFX");
            root.transform.SetParent(transform, false);
            root.transform.rotation = Quaternion.identity;

            Vector3 lossy = transform.lossyScale;
            root.transform.localScale = new Vector3(
                1f / Mathf.Max(Mathf.Abs(lossy.x), 1e-4f),
                1f / Mathf.Max(Mathf.Abs(lossy.y), 1e-4f),
                1f / Mathf.Max(Mathf.Abs(lossy.z), 1e-4f));
            _vfxRoot = root.transform;
        }

        if (smokePlume == null) smokePlume = BuildSmoke();
        if (microSparks == null) microSparks = BuildSparks();
        if (flashLight == null) flashLight = BuildLight();

        _particlesBuilt = true;
    }

    private Transform ParticleParent()
    {
        return _vfxRoot != null ? _vfxRoot : transform;
    }

    private ParticleSystem CreateSystem(string name, ParticleSystemRenderMode mode, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(ParticleParent(), false);
        go.transform.localPosition = Vector3.zero;

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        if (renderer == null) renderer = go.AddComponent<ParticleSystemRenderer>();
        renderer.renderMode = mode;
        renderer.sharedMaterial = material;
        renderer.sortingOrder = 10;
        return ps;
    }

    private ParticleSystem BuildSmoke()
    {
        ParticleSystem ps = CreateSystem("VentSmoke", ParticleSystemRenderMode.Billboard, GetSmokeMaterial());
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.024f, 0.054f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.62f, 0.62f, 0.6f, 0.35f),
            new Color(0.45f, 0.45f, 0.44f, 0.25f));
        main.gravityModifier = -0.03f;
        main.maxParticles = 420;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 8f;
        shape.radius = 0.011f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.y = new ParticleSystem.MinMaxCurve(0.06f, 0.2f);
        vel.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 0.55f;
        noise.scrollSpeed = 0.55f;
        noise.octaveCount = 2;

        var color = ps.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(new Color(0.92f, 0.92f, 0.92f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.92f, 0.06f),
                new GradientAlphaKey(0.72f, 0.5f),
                new GradientAlphaKey(0f, 1f)
            });
        color.color = new ParticleSystem.MinMaxGradient(fade);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        var grow = new AnimationCurve(
            new Keyframe(0f, 0.35f),
            new Keyframe(0.16f, 1f),
            new Keyframe(0.55f, 2.1f),
            new Keyframe(1f, 3.8f));
        size.size = new ParticleSystem.MinMaxCurve(1f, grow);

        ps.transform.localPosition = Vector3.zero;
        return ps;
    }

    private ParticleSystem BuildSparks()
    {
        ParticleSystem ps = CreateSystem("VentSparks", ParticleSystemRenderMode.Stretch, GetSparkMaterial());
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.009f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.68f, 0.18f, 1f),
            new Color(1f, 0.92f, 0.55f, 1f));
        main.gravityModifier = 0.55f;
        main.maxParticles = 60;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.enabled = false;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 55f;
        shape.radius = 0.01f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        if (renderer != null)
        {
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2.8f;
            renderer.velocityScale = 0.12f;
            renderer.alignment = ParticleSystemRenderSpace.View;
        }

        ps.transform.localPosition = Vector3.zero;
        return ps;
    }

    private Light BuildLight()
    {
        var go = new GameObject("BurstFlashLight");
        go.transform.SetParent(ParticleParent(), false);
        go.transform.localPosition = Vector3.zero;

        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.55f, 0.2f);
        light.range = 0.45f;
        light.intensity = 0f;
        light.shadows = LightShadows.None;
        light.enabled = false;
        return light;
    }

    // ------------------------------------------------------------------
    // Runtime particle materials
    // ------------------------------------------------------------------
    private static Texture2D SoftDot()
    {
        if (_softDot != null) return _softDot;

        const int size = 64;
        _softDot = new Texture2D(size, size, TextureFormat.RGBA32, false);
        _softDot.name = "CapacitorVFX_SoftDot";
        _softDot.wrapMode = TextureWrapMode.Clamp;
        _softDot.filterMode = FilterMode.Bilinear;

        var pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }

        _softDot.SetPixels32(pixels);
        _softDot.Apply();
        return _softDot;
    }

    private static Material MakeMaterial(string shaderName, string fallback, Color tint)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null) shader = Shader.Find(fallback);
        if (shader == null) return null;

        var mat = new Material(shader);
        mat.name = "CapacitorVFX_" + shaderName.Replace(" ", "_").Replace("/", "_");
        mat.mainTexture = SoftDot();
        if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", tint);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
        return mat;
    }

    private static Material GetSmokeMaterial()
    {
        // Legacy Alpha Blended multiplies by 2 * tint, so alpha 0.5 gives full
        // control from the particle start color / fade gradient.
        return _smokeMat != null
            ? _smokeMat
            : _smokeMat = MakeMaterial("Legacy Shaders/Particles/Alpha Blended",
                                       "Sprites/Default",
                                       new Color(1f, 1f, 1f, 0.5f));
    }

    private static Material GetSparkMaterial()
    {
        return _sparkMat != null
            ? _sparkMat
            : _sparkMat = MakeMaterial("Legacy Shaders/Particles/Additive",
                                       "Sprites/Default",
                                       new Color(1f, 0.75f, 0.25f, 1f));
    }

    private void OnValidate()
    {
        fullScaleVoltage = Mathf.Max(0.1f, fullScaleVoltage);
        fillFollowSpeed = Mathf.Max(0.1f, fillFollowSpeed);
        fillGlow = Mathf.Clamp(fillGlow, 0f, 3f);
        fillTint = Mathf.Clamp01(fillTint);
        edgeGlow = Mathf.Clamp(edgeGlow, 0f, 3f);
        edgeWidth = Mathf.Clamp(edgeWidth, 0.005f, 0.25f);
        fillSoftness = Mathf.Clamp(fillSoftness, 0.001f, 0.2f);
        leadRadius = Mathf.Max(0.0005f, leadRadius);
        ventSmokeSeconds = Mathf.Max(0.5f, ventSmokeSeconds);
        ventSmokeRate = Mathf.Max(1f, ventSmokeRate);
        ventSmokeInitialBurst = Mathf.Max(0f, ventSmokeInitialBurst);
        flashSeconds = Mathf.Max(0.02f, flashSeconds);
        warningSmokeStart = Mathf.Clamp01(warningSmokeStart);
        warningSparkStart = Mathf.Clamp01(warningSparkStart);
    }
}
