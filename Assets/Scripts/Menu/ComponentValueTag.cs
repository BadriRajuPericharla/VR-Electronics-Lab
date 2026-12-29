using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Shows a small floating value tag above a component while the player's pointer
/// hovers over it (before or after it is placed), so the value can be checked
/// at a glance without touching the part.
/// Attached automatically by <see cref="ComponentValueTagManager"/>.
/// </summary>
public class ComponentValueTag : MonoBehaviour
{
    private XRBaseInteractable _interactable;
    private GameObject _tagRoot;
    private TextMeshProUGUI _label;
    private Transform _head;

    private void Awake()
    {
        _interactable = GetComponentInChildren<XRBaseInteractable>(true);
        if (_interactable != null)
        {
            _interactable.hoverEntered.AddListener(OnHoverEntered);
            _interactable.hoverExited.AddListener(OnHoverExited);
        }
    }

    private void OnDestroy()
    {
        if (_interactable != null)
        {
            _interactable.hoverEntered.RemoveListener(OnHoverEntered);
            _interactable.hoverExited.RemoveListener(OnHoverExited);
        }
    }

    private void OnHoverEntered(HoverEnterEventArgs args)
    {
        string text = GetValueText();
        if (string.IsNullOrEmpty(text)) return;

        EnsureTag();
        if (_label != null) _label.text = text;
        if (_tagRoot != null) _tagRoot.SetActive(true);
    }

    private void OnHoverExited(HoverExitEventArgs args)
    {
        if (_tagRoot != null) _tagRoot.SetActive(false);
    }

    private void LateUpdate()
    {
        if (_tagRoot == null || !_tagRoot.activeSelf) return;

        Transform head = ResolveHead();
        if (head == null) return;

        Bounds bounds;
        if (TryCalculateBounds(gameObject, out bounds))
            _tagRoot.transform.position = bounds.center + Vector3.up * (bounds.extents.y + 0.07f);

        Vector3 away = _tagRoot.transform.position - head.position;
        if (away.sqrMagnitude > 0.0001f)
            _tagRoot.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
    }

    // ------------------------------------------------------------------ value text

    private string GetValueText()
    {
        CircuitComponent comp = GetComponent<CircuitComponent>();
        if (comp == null) return null;

        if (comp is BatteryComponent battery) return FormatVolts(battery.batteryVoltage);
        if (comp is ResisterComponent resistor) return FormatOhms(resistor.nominalResistance);
        if (comp is CapacitorComponent capacitor) return FormatFarads(capacitor.capacitance);
        if (comp is LEDComponent led) return led.colorType + " LED  " + led.forwardVoltage.ToString("0.0") + " V";
        return null;
    }

    private static string FormatVolts(float volts)
    {
        return Mathf.Abs(volts - Mathf.Round(volts)) < 0.05f
            ? Mathf.RoundToInt(volts) + " V"
            : volts.ToString("0.0") + " V";
    }

    private static string FormatOhms(float ohms)
    {
        if (ohms >= 1000000f) return (ohms / 1000000f).ToString("0.#") + " M\u03a9";
        if (ohms >= 1000f) return (ohms / 1000f).ToString("0.#") + " k\u03a9";
        return Mathf.RoundToInt(ohms) + " \u03a9";
    }

    private static string FormatFarads(float farads)
    {
        float micro = farads * 1000000f;
        if (micro >= 1f) return micro.ToString("0.#") + " \u00b5F";
        return (farads * 1000000000f).ToString("0.#") + " nF";
    }

    // ------------------------------------------------------------------ tag UI

    private void EnsureTag()
    {
        if (_tagRoot != null) return;

        _tagRoot = new GameObject("Value Tag", typeof(RectTransform));
        Canvas canvas = _tagRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        canvas.sortingOrder = 50;

        RectTransform rt = (RectTransform)_tagRoot.transform;
        rt.sizeDelta = new Vector2(320f, 90f);
        rt.localScale = Vector3.one * 0.0006f;

        // Dark rounded-ish plate behind the text.
        GameObject bgGo = new GameObject("Background", typeof(RectTransform));
        bgGo.transform.SetParent(_tagRoot.transform, false);
        Image bg = bgGo.AddComponent<Image>();
        bg.color = new Color(0.07f, 0.09f, 0.13f, 0.94f);
        bg.raycastTarget = false;
        Stretch(bg.rectTransform, 0f);

        GameObject accentGo = new GameObject("Accent", typeof(RectTransform));
        accentGo.transform.SetParent(_tagRoot.transform, false);
        Image accent = accentGo.AddComponent<Image>();
        accent.color = new Color(1f, 0.76f, 0.42f, 1f);
        accent.raycastTarget = false;
        RectTransform art = accent.rectTransform;
        art.anchorMin = new Vector2(0f, 0f);
        art.anchorMax = new Vector2(0f, 1f);
        art.pivot = new Vector2(0f, 0.5f);
        art.sizeDelta = new Vector2(6f, 0f);
        art.anchoredPosition = Vector2.zero;

        GameObject textGo = new GameObject("Label", typeof(RectTransform));
        textGo.transform.SetParent(_tagRoot.transform, false);
        TextMeshProUGUI label = textGo.AddComponent<TextMeshProUGUI>();
        label.font = ResolveFont();
        label.color = new Color(0.95f, 0.975f, 1f, 1f);
        label.fontSize = 40f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        Stretch(label.rectTransform, 14f);
        _label = label;

        _tagRoot.SetActive(false);
    }

    private static void Stretch(RectTransform rt, float padding)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(padding, 0f);
        rt.offsetMax = new Vector2(-padding, 0f);
    }

    private static TMP_FontAsset ResolveFont()
    {
        if (TMP_Settings.defaultFontAsset != null) return TMP_Settings.defaultFontAsset;
        TextMeshProUGUI any = FindAnyObjectByType<TextMeshProUGUI>();
        return any != null ? any.font : null;
    }

    private Transform ResolveHead()
    {
        if (_head != null) return _head;
        Camera cam = Camera.main;
        if (cam != null) _head = cam.transform;
        return _head;
    }

    private static bool TryCalculateBounds(GameObject root, out Bounds bounds)
    {
        bool hasBounds = false;
        bounds = new Bounds(root.transform.position, Vector3.zero);

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;
            if (renderer is CanvasRenderer) continue;

            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds;
    }
}
