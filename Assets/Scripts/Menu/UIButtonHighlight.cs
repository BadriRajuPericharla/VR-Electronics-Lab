using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Attention-grabbing highlight added at runtime around a UI Button when the guided
/// assistant tells the player to click it. Instead of a thin pulsing outline it shows:
///   - a warm translucent fill over the button background (behind its icon/text),
///   - a bright 4 px frame just outside the button edge,
///   - a gentle breathing pulse in brightness and scale.
/// The button's own colours, icon and label are untouched.
/// </summary>
public class UIButtonHighlight : MonoBehaviour
{
    [SerializeField] private Color color = new Color(1f, 0.8f, 0.3f, 1f);
    [SerializeField] private float pulseSpeed = 1.15f;
    [SerializeField, Range(0f, 1f)] private float minBrightness = 0.6f;

    [Header("Generated parts")]
    [SerializeField] private Image fill;
    [SerializeField] private Image[] frame;

    private float _baseScale = 1f;

    private void Awake()
    {
        if (fill == null) fill = transform.Find("Fill")?.GetComponent<Image>();
        if (frame == null || frame.Length == 0)
        {
            Image top = transform.Find("Frame Top")?.GetComponent<Image>();
            Image bottom = transform.Find("Frame Bottom")?.GetComponent<Image>();
            Image left = transform.Find("Frame Left")?.GetComponent<Image>();
            Image right = transform.Find("Frame Right")?.GetComponent<Image>();
            frame = new[] { top, bottom, left, right };
        }
        _baseScale = transform.localScale.x;
    }

    private void OnEnable()
    {
        ApplyPulse(0f);
    }

    private void Update()
    {
        float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * Mathf.PI * 2f);
        ApplyPulse(wave);
    }

    private void ApplyPulse(float wave)
    {
        float k = Mathf.Lerp(minBrightness, 1f, wave);

        if (fill != null)
        {
            Color c = color;
            c.a = Mathf.Lerp(0.10f, 0.30f, wave) * color.a;
            fill.color = c;
        }

        if (frame != null)
        {
            for (int i = 0; i < frame.Length; i++)
            {
                Image bar = frame[i];
                if (bar == null) continue;
                Color c = color;
                c.a = color.a * Mathf.Lerp(0.55f, 1f, wave);
                bar.color = c;
            }
        }

        float scale = _baseScale * (1f + 0.03f * wave);
        transform.localScale = new Vector3(scale, scale, 1f);
    }

    /// <summary>Creates and attaches a highlight overlay to the given button.</summary>
    public static UIButtonHighlight Attach(Button button, Color tint)
    {
        if (button == null) return null;

        Image bg = button.GetComponent<Image>();
        if (bg == null) return null;

        GameObject go = new GameObject("Guide Highlight", typeof(RectTransform));
        go.layer = button.gameObject.layer;

        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(button.transform, false);
        rt.SetAsFirstSibling(); // above the button background, below its icon / label
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(-4f, -4f);
        rt.offsetMax = new Vector2(4f, 4f);
        rt.localRotation = Quaternion.identity;

        // Translucent fill over the button background.
        GameObject fillGo = new GameObject("Fill", typeof(RectTransform));
        fillGo.layer = go.layer;
        RectTransform fillRt = (RectTransform)fillGo.transform;
        fillRt.SetParent(rt, false);
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.pivot = new Vector2(0.5f, 0.5f);
        fillRt.offsetMin = new Vector2(4f, 4f);
        fillRt.offsetMax = new Vector2(-4f, -4f);
        Image fillImg = fillGo.AddComponent<Image>();
        fillImg.sprite = bg.sprite;
        fillImg.type = bg.sprite != null ? bg.type : Image.Type.Simple;
        fillImg.color = new Color(tint.r, tint.g, tint.b, 0.2f * tint.a);
        fillImg.raycastTarget = false;

        // Bright frame just outside the button edge.
        const float thickness = 4f;
        Image top = CreateBar("Frame Top", rt, tint, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(0f, thickness));
        Image bottom = CreateBar("Frame Bottom", rt, tint, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, thickness));
        Image left = CreateBar("Frame Left", rt, tint, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(thickness, 0f));
        Image right = CreateBar("Frame Right", rt, tint, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(thickness, 0f));

        UIButtonHighlight highlight = go.AddComponent<UIButtonHighlight>();
        highlight.fill = fillImg;
        highlight.frame = new[] { top, bottom, left, right };
        highlight.color = tint;
        return highlight;
    }

    private static Image CreateBar(string name, RectTransform parent, Color tint,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 sizeDelta)
    {
        GameObject barGo = new GameObject(name, typeof(RectTransform));
        barGo.layer = parent.gameObject.layer;
        RectTransform rt = (RectTransform)barGo.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = sizeDelta;
        Image img = barGo.AddComponent<Image>();
        img.color = tint;
        img.raycastTarget = false;
        return img;
    }
}
