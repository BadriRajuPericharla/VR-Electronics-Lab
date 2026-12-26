using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Pulsing outline added at runtime around a UI Button when the guided assistant
/// tells the player to click it. Uses a hollow sliced-image overlay on top of the
/// button so the button's own colour and text remain untouched.
/// </summary>
public class UIButtonHighlight : MonoBehaviour
{
    [SerializeField] private Color color = new Color(0.52f, 0.87f, 1f, 1f);
    [SerializeField] private float pulseSpeed = 1.6f;
    [SerializeField, Range(0f, 1f)] private float minAlpha = 0.45f;
    [SerializeField, Range(0f, 1f)] private float maxAlpha = 1f;

    private Image _outline;

    private void Awake()
    {
        if (_outline == null) _outline = GetComponent<Image>();
    }

    private void Update()
    {
        if (_outline == null) return;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * Mathf.PI * 2f);
        Color c = color;
        c.a = Mathf.Lerp(minAlpha, maxAlpha, pulse) * color.a;
        _outline.color = c;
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
        rt.SetAsLastSibling();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(-2f, -2f);
        rt.offsetMax = new Vector2(2f, 2f);
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;

        Image img = go.AddComponent<Image>();
        img.sprite = bg.sprite;
        img.type = bg.type;
        img.fillCenter = false;
        img.preserveAspect = false;
        img.raycastTarget = false;
        img.color = tint;

        UIButtonHighlight highlight = go.AddComponent<UIButtonHighlight>();
        highlight._outline = img;
        highlight.color = tint;
        return highlight;
    }
}
