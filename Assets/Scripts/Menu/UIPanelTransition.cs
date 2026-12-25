using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Smooth show/hide for a world-space panel: CanvasGroup alpha plus a small
/// slide/offset, driven on unscaled time so it never fights with pauses or
/// loading overlays. Attach to the canvas (or any rect root) and call
/// Show()/Hide() instead of SetActive for soft appearances.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class UIPanelTransition : MonoBehaviour
{
    [Header("Timing")]
    [Tooltip("Seconds the show animation takes.")]
    [SerializeField] private float showDuration = 0.25f;
    [Tooltip("Seconds the hide animation takes.")]
    [SerializeField] private float hideDuration = 0.18f;

    [Header("Motion")]
    [Tooltip("World-space distance the panel slides in from (relative to its anchor).")]
    [SerializeField] private Vector3 slideOffset = new Vector3(0f, -0.04f, 0f);
    [Tooltip("Optional scale pop at the end of the show animation (1 = none).")]
    [SerializeField] private float showScale = 1.015f;
    [Tooltip("When true, the object deactivates itself after the hide animation.")]
    [SerializeField] private bool deactivateOnHide = true;

    private CanvasGroup _group;
    private Coroutine _routine;
    private Vector3 _baseScale = Vector3.one;
    private bool _hasBaseScale;
    private bool _shown;

    public bool IsShown => _shown;
    public bool IsBusy => _routine != null;

    private void Awake()
    {
        // Lazy-cached: panels that start inactive never run Awake at scene load,
        // so every consumer goes through EnsureGroup() instead.
        _group = GetComponent<CanvasGroup>();
    }

    /// <summary>
    /// Lazy CanvasGroup lookup. Panels hidden at scene load never get Awake called
    /// before first use, so never assume _group is cached.
    /// </summary>
    private void EnsureGroup()
    {
        if (_group == null) _group = GetComponent<CanvasGroup>();
    }

    /// <summary>Instantly shows the panel (no animation). Also the safe default on first use.</summary>
    public void ShowInstant()
    {
        StopRoutine();
        EnsureGroup();
        _shown = true;
        _group.alpha = 1f;
        _group.interactable = true;
        _group.blocksRaycasts = true;
        SetSlide(Vector3.zero);
        SetScale(1f);
    }

    /// <summary>Instantly hides the panel (no animation).</summary>
    public void HideInstant()
    {
        StopRoutine();
        EnsureGroup();
        _shown = false;
        _group.alpha = 0f;
        _group.interactable = false;
        _group.blocksRaycasts = false;
        SetSlide(Vector3.zero);
        SetScale(1f);
    }

    /// <summary>Smoothly shows the panel (fade + slide in). Safe to call repeatedly.</summary>
    public void Show()
    {
        if (_shown && !IsBusy) return;
        StopRoutine();
        EnsureGroup();
        _routine = StartCoroutine(ShowRoutine());
    }

    /// <summary>Smoothly hides the panel (fade + slide out). Safe to call repeatedly.</summary>
    public void Hide()
    {
        if (!_shown && !IsBusy) return;
        StopRoutine();
        EnsureGroup();
        _routine = StartCoroutine(HideRoutine());
    }

    private IEnumerator ShowRoutine()
    {
        EnsureGroup();
        _shown = true;
        _group.interactable = true;
        _group.blocksRaycasts = true;

        float start = Mathf.Clamp01(_group.alpha);
        float t = 0f;
        float duration = Mathf.Max(0.01f, showDuration);
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
            _group.alpha = Mathf.Lerp(start, 1f, k);
            // Slide: from offset towards base position.
            SetSlide(slideOffset * (1f - k));
            // Gentle pop: scale up slightly then settle at 1.
            SetScale(Mathf.Lerp(1f, showScale, Mathf.Sin(k * Mathf.PI)));
            yield return null;
        }

        _group.alpha = 1f;
        SetSlide(Vector3.zero);
        SetScale(1f);
        _routine = null;
    }

    private IEnumerator HideRoutine()
    {
        EnsureGroup();
        _shown = false;
        _group.interactable = false;
        _group.blocksRaycasts = false;

        float start = Mathf.Clamp01(_group.alpha);
        float t = 0f;
        float duration = Mathf.Max(0.01f, hideDuration);
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
            _group.alpha = Mathf.Lerp(start, 0f, k);
            SetSlide(slideOffset * k);
            SetScale(1f);
            yield return null;
        }

        _group.alpha = 0f;
        _routine = null;
        if (deactivateOnHide) gameObject.SetActive(false);
    }

    private void SetSlide(Vector3 offset)
    {
        // The anchor transform (parent of the canvas) carries UIFollowPlayer or
        // WorldBillboard and re-positions the panel every frame, so apply the
        // slide as a local offset on the canvas itself, never on the anchor.
        transform.localPosition = offset;
    }

    private void SetScale(float scale)
    {
        // Store the authored canvas scale once (typically a small value like
        // 0.00185) and always scale relative to it, so the pop never compounds.
        if (!_hasBaseScale)
        {
            _baseScale = transform.localScale;
            _hasBaseScale = true;
        }
        transform.localScale = _baseScale * scale;
    }

    private void StopRoutine()
    {
        if (_routine != null)
        {
            StopCoroutine(_routine);
            _routine = null;
        }
    }
}
