using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Drives the resistor "getting hot and burning out" look.
///
/// Two ways to use it:
///   * Put it on a resistor that also has a <see cref="ResisterComponent"/>.
///     It then mirrors <c>resistor.heat</c> and listens for the burnout event.
///   * Put it on any object with a renderer using the Custom/ResistorBurn shader
///     and drag <see cref="overheatRatio"/> in the Inspector to scrub 0..1.
///
/// The particle systems are created automatically if they are not assigned, so
/// the effect works straight away and can still be replaced with hand-tuned
/// prefabs later.
/// </summary>
[DisallowMultipleComponent]
public class ResistorThermalVFX : MonoBehaviour
{
    [Header("Thermal State")]
    [Tooltip("0 = cold, 1 = about to fail. Drive this directly when no ResisterComponent is attached.")]
    [Range(0f, 1f)] public float overheatRatio = 0f;

    [Header("Sources")]
    [Tooltip("When set, this component mirrors the resistor's heat instead of overheatRatio.")]
    public ResisterComponent resistor;
    [Tooltip("Renderer whose material uses Custom/ResistorBurn. Found automatically if empty.")]
    public MeshRenderer bodyRenderer;

    [Header("Material Properties")]
    public string overheatProperty = "_OverheatRatio";
    public string charProperty = "_CharAmount";

    [Header("Burnt Body")]
    [Tooltip("Mesh swapped onto the body renderer when the resistor burns out. Loaded automatically from Resources/Resistor if empty.")]
    public Mesh burntMesh;
    [Tooltip("Material for the burnt mesh (Custom/ResistorCharred). Loaded automatically from Resources/Resistor if empty.")]
    public Material burntMaterial;
    [Tooltip("Resources folder that contains the burnt mesh and material.")]
    public string burntResourcesPath = "Resistor";
    [Tooltip("Float property on the burnt material that drives the cooling ember glow.")]
    public string emberGlowProperty = "_EmberGlow";

    [Header("Audio")]
    [Tooltip("Clip played spatially from the resistor when it burns out.")]
    public AudioClip burnoutSound;
    [Range(0f, 1f)] public float burnoutSoundVolume = 1f;
    public float soundMinDistance = 0.25f;
    public float soundMaxDistance = 6f;
    public float soundPitch = 1f;

    [Header("Heat to Watts (only used when there is no resistor)")]
    [Tooltip("Heat gained per second for every 1x the rated power is exceeded.")]
    public float heatGainPerSecond = 0.12f;
    [Tooltip("Heat lost per second while at or below the rating.")]
    public float coolPerSecond = 0.2f;

    [Header("Particles")]
    public ParticleSystem smokePlume;
    public ParticleSystem flameFlash;
    public ParticleSystem microSparks;
    public Light glowLight;

    [Header("Stages")]
    [Range(0f, 1f)] public float smokeStartRatio = 0.25f;
    [Range(0f, 1f)] public float flameStartRatio = 0.65f;
    [Range(0f, 1f)] public float sparkStartRatio = 0.80f;

    [Header("Burnout")]
    public bool isBurnedOut;
    [Tooltip("How long the heavy burnout emission lasts before only the char remains.")]
    public float burnoutEmissionSeconds = 1.5f;
    [Tooltip("How long the burnt body keeps glowing while it cools down.")]
    public float burnoutGlowSeconds = 2.5f;
    public UnityEvent OnResistorBurnedOut;

    // --- internals -----------------------------------------------------
    private MaterialPropertyBlock _block;
    private int _overheatId;
    private int _charId;
    private int _emberId;

    private float _charAccum;
    private float _burnoutGlow;
    private float _burnoutTimer;
    private float _nextFlameTime;
    private float _nextSparkTime;
    private bool _particlesBuilt;
    private bool _stoppedEmitting;
    private Transform _vfxRoot;

    // Burnt-mesh swap state
    private MeshFilter _bodyMeshFilter;
    private bool _swappedToBurnt;
    private Mesh _originalMesh;
    private Material[] _originalMaterials;
    private bool _burntAssetsResolved;

    // Sound
    private AudioSource _audioSource;

    // Cached original body bounds (mesh local space) for emitter placement
    private Bounds _bodyBounds = new Bounds(Vector3.zero, new Vector3(0.036f, 0.036f, 0.09f));

    private static Texture2D _softDot;
    private static Material _smokeMat;
    private static Material _flameMat;
    private static Material _sparkMat;

    // ------------------------------------------------------------------
    private void Awake()
    {
        if (bodyRenderer == null) bodyRenderer = GetComponent<MeshRenderer>();
        if (resistor == null) resistor = GetComponent<ResisterComponent>();

        _overheatId = Shader.PropertyToID(overheatProperty);
        _charId = Shader.PropertyToID(charProperty);
        _emberId = Shader.PropertyToID(emberGlowProperty);
        _block = new MaterialPropertyBlock();

        _bodyMeshFilter = bodyRenderer != null ? bodyRenderer.GetComponent<MeshFilter>() : null;
        CacheBodyBounds();
        ResolveBurntAssets();

        if (resistor != null && resistor.onOverheated != null)
            resistor.onOverheated.AddListener(BurnOut);

        BuildParticlesIfNeeded();
        BuildAudioIfNeeded();
        UpdateEmitterPositions();

        if (resistor != null && resistor.isOverheated)
            BurnOut();
    }

    private void OnDestroy()
    {
        if (resistor != null && resistor.onOverheated != null)
            resistor.onOverheated.RemoveListener(BurnOut);
    }

    private void Start()
    {
        if (smokePlume != null)
        {
            var emission = smokePlume.emission;
            emission.rateOverTime = 0f;
            smokePlume.Play();
        }
    }

    private void Update()
    {
        if (resistor != null)
        {
            if (resistor.isOverheated)
            {
                if (!isBurnedOut) BurnOut();
            }
            else if (isBurnedOut && resistor.heat < 0.01f)
            {
                // Repair() / SetValue() cleared the resistor, so clear the char.
                ResetBurn();
            }
            else if (!isBurnedOut)
            {
                overheatRatio = Mathf.Clamp01(resistor.heat);
            }
        }
        else
        {
            overheatRatio = Mathf.Clamp01(overheatRatio);

            if (!isBurnedOut && overheatRatio >= 0.999f)
                BurnOut();
            else if (isBurnedOut && overheatRatio <= 0.01f)
                ResetBurn();
        }

        if (isBurnedOut)
            TickBurnout();

        // Keep the permanent char record in step with the live heat.
        float liveChar = Mathf.InverseLerp(0.45f, 1f, overheatRatio);
        if (!isBurnedOut) _charAccum = Mathf.Max(_charAccum, liveChar);

        ApplyMaterial();
        UpdateParticles();
    }

    // ------------------------------------------------------------------
    /// <summary>
    /// Feed real dissipated power so the visual heat model runs on its own.
    /// Ignored when a <see cref="ResisterComponent"/> already owns the heat.
    /// </summary>
    public void UpdateThermalState(float dissipatedWatts, float ratedWatts, float deltaTime)
    {
        if (resistor != null) return;
        if (deltaTime <= 0f) return;
        if (ratedWatts <= 0.0001f) ratedWatts = 0.25f;

        if (dissipatedWatts > ratedWatts)
            overheatRatio += (dissipatedWatts / ratedWatts - 1f) * heatGainPerSecond * deltaTime;
        else
            overheatRatio -= coolPerSecond * deltaTime;

        overheatRatio = Mathf.Clamp01(overheatRatio);

        if (!isBurnedOut && overheatRatio >= 0.999f) BurnOut();
    }

    [ContextMenu("Simulate Burnout")]
    public void SimulateBurnout() => BurnOut();

    [ContextMenu("Reset Burn")]
    public void ResetBurn()
    {
        isBurnedOut = false;
        _burnoutGlow = 0f;
        _burnoutTimer = 0f;
        _charAccum = 0f;
        _stoppedEmitting = false;
        overheatRatio = 0f;

        RestoreOriginalVisual();

        if (smokePlume != null)
        {
            var emission = smokePlume.emission;
            emission.rateOverTime = 0f;
            smokePlume.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        if (flameFlash != null) flameFlash.Clear(true);
        if (microSparks != null) microSparks.Clear(true);
    }

    public void BurnOut()
    {
        if (isBurnedOut) return;

        isBurnedOut = true;
        _charAccum = 1f;
        _burnoutGlow = 1f;
        _burnoutTimer = Mathf.Max(0.05f, burnoutEmissionSeconds);
        _stoppedEmitting = false;
        overheatRatio = 1f;

        UpdateEmitterPositions();
        ApplyBurntVisual();

        if (smokePlume != null)
        {
            var emission = smokePlume.emission;
            emission.rateOverTime = 30f;
            smokePlume.Play();
        }

        if (flameFlash != null) flameFlash.Emit(Random.Range(10, 16));
        if (microSparks != null) microSparks.Emit(Random.Range(14, 22));

        PlayBurnoutSound();

        OnResistorBurnedOut?.Invoke();
        Debug.Log("[ResistorThermalVFX] Burnout.");
    }

    private void TickBurnout()
    {
        _burnoutGlow = Mathf.MoveTowards(_burnoutGlow, 0f, Time.deltaTime / Mathf.Max(0.1f, burnoutGlowSeconds));

        _burnoutTimer -= Time.deltaTime;

        if (_burnoutTimer <= 0f && !_stoppedEmitting && smokePlume != null)
        {
            var emission = smokePlume.emission;
            emission.rateOverTime = 0f;
            smokePlume.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            _stoppedEmitting = true;
        }
    }

    // ------------------------------------------------------------------
    private void ApplyMaterial()
    {
        if (bodyRenderer == null || _block == null) return;

        float glow = isBurnedOut ? _burnoutGlow : overheatRatio;
        float charAmount = isBurnedOut ? 1f : Mathf.Clamp01(_charAccum);

        bodyRenderer.GetPropertyBlock(_block);
        _block.SetFloat(_overheatId, glow);
        _block.SetFloat(_charId, charAmount);
        // The charred mesh shader uses this to fade the ember glow as the body cools.
        _block.SetFloat(_emberId, isBurnedOut ? Mathf.Clamp01(_burnoutGlow) : 0f);
        bodyRenderer.SetPropertyBlock(_block);
    }

    // ------------------------------------------------------------------
    // Burnt body swap
    // ------------------------------------------------------------------
    private void ResolveBurntAssets()
    {
        if (_burntAssetsResolved) return;
        _burntAssetsResolved = true;

        // Only real resistors get the burnt-body swap automatically. Standalone
        // test objects using this component keep their own mesh and just char.
        if (resistor == null && burntMesh == null && burntMaterial == null) return;

        if (burntMesh == null && !string.IsNullOrEmpty(burntResourcesPath))
        {
            Mesh[] meshes = Resources.LoadAll<Mesh>(burntResourcesPath);
            Mesh fallback = null;
            foreach (Mesh mesh in meshes)
            {
                if (mesh == null) continue;
                if (fallback == null) fallback = mesh;
                if (mesh.name.IndexOf("Burnt", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    burntMesh = mesh;
                    break;
                }
            }
            if (burntMesh == null) burntMesh = fallback;
        }

        if (burntMaterial == null && !string.IsNullOrEmpty(burntResourcesPath))
        {
            burntMaterial = Resources.Load<Material>(burntResourcesPath + "/ResistorBurnt_Mat");
            if (burntMaterial == null)
            {
                Material[] materials = Resources.LoadAll<Material>(burntResourcesPath);
                foreach (Material mat in materials)
                {
                    if (mat == null) continue;
                    if (mat.name.IndexOf("Burnt", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        burntMaterial = mat;
                        break;
                    }
                    if (burntMaterial == null) burntMaterial = mat;
                }
            }
        }

        if (burntMaterial != null && _block != null)
            _block.SetFloat(_emberId, 0f);
    }

    private void CacheBodyBounds()
    {
        if (bodyRenderer == null) return;
        if (_bodyMeshFilter == null) _bodyMeshFilter = bodyRenderer.GetComponent<MeshFilter>();
        Mesh mesh = _bodyMeshFilter != null ? _bodyMeshFilter.sharedMesh : null;
        if (mesh != null)
        {
            Bounds b = mesh.bounds;
            if (b.size.sqrMagnitude > 1e-10f)
            {
                _bodyBounds = b;
                return;
            }
        }
        _bodyBounds = new Bounds(Vector3.zero, new Vector3(0.036f, 0.036f, 0.09f));
    }

    private void ApplyBurntVisual()
    {
        if (_swappedToBurnt || bodyRenderer == null) return;

        ResolveBurntAssets();
        if (burntMesh == null || _bodyMeshFilter == null)
        {
            // No burnt mesh available: keep the procedural char shader look.
            return;
        }

        _originalMesh = _bodyMeshFilter.sharedMesh;
        _originalMaterials = bodyRenderer.sharedMaterials;

        _bodyMeshFilter.sharedMesh = burntMesh;
        if (burntMaterial != null)
        {
            bodyRenderer.sharedMaterials = new[] { burntMaterial };
        }
        else if (_originalMaterials != null && _originalMaterials.Length > 0)
        {
            bodyRenderer.sharedMaterials = new[] { _originalMaterials[0] };
        }

        _swappedToBurnt = true;
    }

    private void RestoreOriginalVisual()
    {
        if (!_swappedToBurnt || bodyRenderer == null)
        {
            _originalMesh = null;
            _originalMaterials = null;
            return;
        }

        if (_bodyMeshFilter != null)
            _bodyMeshFilter.sharedMesh = _originalMesh;
        if (_originalMaterials != null)
            bodyRenderer.sharedMaterials = _originalMaterials;

        _swappedToBurnt = false;
        _originalMesh = null;
        _originalMaterials = null;

        // Put the colour bands back on the restored body.
        if (resistor != null)
            resistor.RefreshColorCode();
    }

    // ------------------------------------------------------------------
    // Audio
    // ------------------------------------------------------------------
    private void BuildAudioIfNeeded()
    {
        if (burnoutSound == null && !string.IsNullOrEmpty(burntResourcesPath))
            burnoutSound = Resources.Load<AudioClip>(burntResourcesPath + "/ResistorBurnout");

        if (_audioSource != null) return;

        var go = new GameObject("BurnoutSound");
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

    private void PlayBurnoutSound()
    {
        if (burnoutSound == null) return;
        BuildAudioIfNeeded();
        if (_audioSource == null) return;

        _audioSource.transform.position = GetEmissionPoint();
        _audioSource.minDistance = Mathf.Max(0.05f, soundMinDistance);
        _audioSource.maxDistance = Mathf.Max(_audioSource.minDistance + 0.1f, soundMaxDistance);
        _audioSource.pitch = Mathf.Max(0.1f, soundPitch);
        _audioSource.volume = 1f;
        _audioSource.PlayOneShot(burnoutSound, Mathf.Clamp01(burnoutSoundVolume));
    }

    // ------------------------------------------------------------------
    // Emitter placement
    // ------------------------------------------------------------------
    private Vector3 GetEmissionPoint()
    {
        if (bodyRenderer == null)
            return transform.position + Vector3.up * 0.016f;

        Bounds b = _bodyBounds;
        // The split/rupture sits on the upper (+Y) surface, slightly left of centre.
        float topY = Mathf.Lerp(b.center.y, b.max.y, 0.93f);
        float splitZ = b.center.z - b.extents.z * 0.02f;
        float splitX = b.center.x - b.extents.x * 0.04f;
        return bodyRenderer.transform.TransformPoint(new Vector3(splitX, topY, splitZ));
    }

    private void UpdateEmitterPositions()
    {
        Vector3 point = GetEmissionPoint();

        if (smokePlume != null) smokePlume.transform.position = point;
        if (flameFlash != null) flameFlash.transform.position = point;
        if (microSparks != null) microSparks.transform.position = point;
        if (glowLight != null) glowLight.transform.position = point + Vector3.up * 0.012f;
        if (_audioSource != null) _audioSource.transform.position = point;
    }

    private void UpdateParticles()
    {
        if (!_particlesBuilt) return;

        UpdateEmitterPositions();

        float burnoutActive = isBurnedOut && _burnoutTimer > 0f ? 1f : 0f;
        float r = isBurnedOut ? 1f : overheatRatio;
        float active = Mathf.Max(r, burnoutActive);

        // --- smoke: continuous, thin, grey ---------------------------------
        if (smokePlume != null)
        {
            var emission = smokePlume.emission;
            var main = smokePlume.main;

            bool wantSmoke = isBurnedOut ? _burnoutTimer > 0f : r >= smokeStartRatio;
            float rate = isBurnedOut
                ? 30f
                : Mathf.Lerp(2f, 16f, Mathf.InverseLerp(smokeStartRatio, 1f, r));

            emission.rateOverTime = wantSmoke ? rate : 0f;

            float t = Mathf.InverseLerp(smokeStartRatio, 1f, r);
            main.startColor = new ParticleSystem.MinMaxGradient(
                Color.Lerp(new Color(0.55f, 0.55f, 0.56f, 0.35f),
                           new Color(0.16f, 0.15f, 0.14f, 0.55f), t));

            if (wantSmoke && !smokePlume.isPlaying) smokePlume.Play();
        }

        // --- flames: short bursts near the hottest part --------------------
        bool allowFlames = active >= flameStartRatio && (!isBurnedOut || burnoutActive > 0f);
        if (flameFlash != null && allowFlames)
        {
            if (Time.time >= _nextFlameTime)
            {
                int count = burnoutActive > 0f ? Random.Range(2, 5) : Random.Range(3, 6);
                flameFlash.Emit(count);
                float heat01 = Mathf.InverseLerp(flameStartRatio, 1f, active);
                float interval = burnoutActive > 0f ? 0.22f : Mathf.Lerp(1.1f, 0.45f, heat01);
                _nextFlameTime = Time.time + interval * Random.Range(0.75f, 1.25f);
            }
        }

        // --- sparks: rarer, faster, gravity pulled -------------------------
        bool allowSparks = active >= sparkStartRatio && (!isBurnedOut || burnoutActive > 0f);
        if (microSparks != null && allowSparks)
        {
            if (Time.time >= _nextSparkTime)
            {
                int count = burnoutActive > 0f ? Random.Range(2, 5) : Random.Range(3, 7);
                microSparks.Emit(count);
                float interval = burnoutActive > 0f ? Random.Range(0.28f, 0.55f) : Random.Range(0.7f, 1.4f);
                _nextSparkTime = Time.time + interval;
            }
        }

        // --- glow light ----------------------------------------------------
        if (glowLight != null)
        {
            float lightGlow = isBurnedOut ? _burnoutGlow : r;
            float flicker = 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 11f, 0.37f);
            glowLight.enabled = lightGlow > 0.02f;
            glowLight.intensity = Mathf.Lerp(0f, 1.4f, lightGlow) * flicker;
            glowLight.color = Color.Lerp(new Color(0.75f, 0.08f, 0.01f),
                                         new Color(1f, 0.55f, 0.16f),
                                         Mathf.Clamp01(lightGlow));
        }
    }

    // ------------------------------------------------------------------
    private void BuildParticlesIfNeeded()
    {
        bool needsGenerated = smokePlume == null || flameFlash == null || microSparks == null;

        if (needsGenerated)
        {
            var root = new GameObject("ResistorBurnVFX");
            root.transform.SetParent(transform, false);
            // Keep the plume pointing at world-up even if the resistor is
            // rotated when it is placed or spawned.
            root.transform.rotation = Quaternion.identity;
            _vfxRoot = root.transform;
        }

        if (smokePlume == null)
            smokePlume = BuildSmoke();
        if (flameFlash == null)
            flameFlash = BuildFlame();
        if (microSparks == null)
            microSparks = BuildSparks();
        if (glowLight == null)
            glowLight = BuildLight();

        _particlesBuilt = true;
    }

    private Transform ParticleParent()
    {
        return _vfxRoot != null ? _vfxRoot : transform;
    }

    private ParticleSystem BuildSmoke()
    {
        ParticleSystem ps = CreateSystem("SmokePlume", ParticleSystemRenderMode.Billboard, GetSmokeMaterial());
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.016f, 0.042f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.5f, 0.5f, 0.5f, 0.4f));
        main.gravityModifier = -0.02f;
        main.maxParticles = 250;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 7f;
        shape.radius = 0.0028f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.y = new ParticleSystem.MinMaxCurve(0.00f, 0.08f);
        vel.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 0.55f;
        noise.scrollSpeed = 0.8f;
        noise.octaveCount = 2;

        var color = ps.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(Color.white, 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.55f, 0.18f),
                new GradientAlphaKey(0.35f, 0.6f),
                new GradientAlphaKey(0f, 1f)
            });
        color.color = new ParticleSystem.MinMaxGradient(fade);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        var grow = new AnimationCurve(
            new Keyframe(0f, 0.35f),
            new Keyframe(0.25f, 1f),
            new Keyframe(1f, 2.6f));
        size.size = new ParticleSystem.MinMaxCurve(1f, grow);

        ps.transform.localPosition = Vector3.zero;
        return ps;
    }

    private ParticleSystem BuildFlame()
    {
        ParticleSystem ps = CreateSystem("FlameFlash", ParticleSystemRenderMode.Billboard, GetFlameMaterial());
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.22f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.030f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.55f, 0.12f, 1f),
            new Color(1f, 0.90f, 0.45f, 1f));
        main.gravityModifier = -0.05f;
        main.maxParticles = 64;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.enabled = false;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.0055f;

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        // All three axes must share the same curve mode, otherwise Emit()
        // throws "Particle Velocity curves must all be in the same mode".
        vel.x = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);
        vel.y = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);

        var color = ps.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.82f, 0.35f), 0f),
                new GradientColorKey(new Color(1f, 0.38f, 0.03f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.9f, 0.3f),
                new GradientAlphaKey(0f, 1f)
            });
        color.color = new ParticleSystem.MinMaxGradient(fade);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        var shrink = new AnimationCurve(
            new Keyframe(0f, 0.6f),
            new Keyframe(0.35f, 1f),
            new Keyframe(1f, 0f));
        size.size = new ParticleSystem.MinMaxCurve(1f, shrink);

        ps.transform.localPosition = Vector3.zero;
        return ps;
    }

    private ParticleSystem BuildSparks()
    {
        ParticleSystem ps = CreateSystem("MicroSparks", ParticleSystemRenderMode.Stretch, GetSparkMaterial());
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.34f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.0035f, 0.008f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.70f, 0.20f, 1f),
            new Color(1f, 0.90f, 0.50f, 1f));
        main.gravityModifier = 0.30f;
        main.maxParticles = 80;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.enabled = false;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.0045f;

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
        var go = new GameObject("GlowLight");
        go.transform.SetParent(ParticleParent(), false);
        go.transform.localPosition = new Vector3(0f, 0.02f, 0f);

        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.45f, 0.12f);
        light.range = 0.18f;
        light.intensity = 0f;
        light.shadows = LightShadows.None;
        light.enabled = false;
        return light;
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

    // ------------------------------------------------------------------
    private static Texture2D SoftDot()
    {
        if (_softDot != null) return _softDot;

        const int size = 64;
        _softDot = new Texture2D(size, size, TextureFormat.RGBA32, false);
        _softDot.name = "ResistorVFX_SoftDot";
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
        mat.name = "ResistorVFX_" + shaderName.Replace(" ", "_").Replace("/", "_");
        mat.mainTexture = SoftDot();
        if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", tint);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
        return mat;
    }

    private static Material GetSmokeMaterial()
    {
        return _smokeMat != null
            ? _smokeMat
            : _smokeMat = MakeMaterial("Legacy Shaders/Particles/Alpha Blended",
                                       "Sprites/Default",
                                       new Color(0.6f, 0.6f, 0.62f, 0.5f));
    }

    private static Material GetFlameMaterial()
    {
        return _flameMat != null
            ? _flameMat
            : _flameMat = MakeMaterial("Legacy Shaders/Particles/Additive",
                                       "Sprites/Default",
                                       new Color(1f, 0.55f, 0.15f, 1f));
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
        overheatRatio = Mathf.Clamp01(overheatRatio);
        smokeStartRatio = Mathf.Clamp01(smokeStartRatio);
        flameStartRatio = Mathf.Clamp01(flameStartRatio);
        sparkStartRatio = Mathf.Clamp01(sparkStartRatio);
    }
}
