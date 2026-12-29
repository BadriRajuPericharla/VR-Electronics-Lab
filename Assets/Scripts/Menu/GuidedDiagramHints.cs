using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controls the warm yellow terminal dots on the guided whiteboard schematic.
/// The dots use the same yellow as the guided button highlights and pulse gently
/// so the current "connect this to this" pair stands out during placement and wiring.
/// </summary>
public class GuidedDiagramHints : MonoBehaviour
{
    [Header("Terminal Dots")]
    [SerializeField] private RectTransform batteryPositive;
    [SerializeField] private RectTransform batteryNegative;
    [SerializeField] private RectTransform resistorOuter;
    [SerializeField] private RectTransform resistorInner;
    [SerializeField] private RectTransform ledAnode;
    [SerializeField] private RectTransform ledCathode;

    [Header("Pulse")]
    [SerializeField] private Color color = new Color(1f, 0.80f, 0.30f, 1f);
    [SerializeField] private float pulseSpeed = 1.15f;
    [SerializeField, Range(0f, 1f)] private float minGlowAlpha = 0.28f;
    [SerializeField, Range(0f, 1f)] private float maxGlowAlpha = 0.62f;

    private static readonly GuidedDiagramHint[] DotFlags =
    {
        GuidedDiagramHint.BatteryPositive,
        GuidedDiagramHint.BatteryNegative,
        GuidedDiagramHint.ResistorOuter,
        GuidedDiagramHint.ResistorInner,
        GuidedDiagramHint.LedAnode,
        GuidedDiagramHint.LedCathode
    };

    private RectTransform[] _roots;
    private Image[] _glows;
    private Graphic[] _cores;
    private bool[] _shown;
    private bool _resolved;
    private GuidedDiagramHint _current = GuidedDiagramHint.None;

    private void Awake()
    {
        EnsureResolved();
        Apply(GuidedDiagramHint.None);
    }

    private void OnEnable()
    {
        ApplyPulse(0f);
    }

    private void Update()
    {
        if (!_resolved) return;

        float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * Mathf.PI * 2f);
        ApplyPulse(wave);
    }

    public void Apply(GuidedDiagramHint hint)
    {
        EnsureResolved();
        _current = hint;

        for (int i = 0; i < DotFlags.Length; i++)
        {
            bool show = ((int)hint & (int)DotFlags[i]) != 0;
            if (_shown != null) _shown[i] = show;
            if (_roots != null && _roots[i] != null)
                _roots[i].gameObject.SetActive(show);
        }

        ApplyPulse(0f);
    }

    public GuidedDiagramHint CurrentHint => _current;

    private void EnsureResolved()
    {
        if (_resolved) return;

        RectTransform[] serialized =
        {
            batteryPositive, batteryNegative, resistorOuter,
            resistorInner, ledAnode, ledCathode
        };

        _roots = new RectTransform[serialized.Length];
        _glows = new Image[serialized.Length];
        _cores = new Graphic[serialized.Length];
        _shown = new bool[serialized.Length];

        for (int i = 0; i < serialized.Length; i++)
        {
            RectTransform root = serialized[i];
            _roots[i] = root;
            if (root == null) continue;

            Transform glow = root.Find("Glow");
            if (glow != null) _glows[i] = glow.GetComponent<Image>();
            Transform core = root.Find("Core");
            if (core != null) _cores[i] = core.GetComponent<Graphic>();
        }

        _resolved = true;
    }

    private void ApplyPulse(float wave)
    {
        if (!_resolved) return;

        float scale = 1f + 0.12f * wave;
        float glowAlpha = Mathf.Lerp(minGlowAlpha, maxGlowAlpha, wave) * color.a;
        float coreBrightness = Mathf.Lerp(0.86f, 1f, wave);

        for (int i = 0; i < DotFlags.Length; i++)
        {
            if (_shown == null || !_shown[i]) continue;

            RectTransform root = _roots[i];
            if (root != null)
                root.localScale = new Vector3(scale, scale, 1f);

            if (_glows[i] != null)
            {
                Color c = color;
                c.a = glowAlpha;
                _glows[i].color = c;
            }

            if (_cores[i] != null)
            {
                _cores[i].color = new Color(
                    color.r * coreBrightness,
                    color.g * coreBrightness,
                    color.b * coreBrightness,
                    color.a);
            }
        }
    }
}
