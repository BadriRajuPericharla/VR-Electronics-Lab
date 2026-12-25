using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Reveals TMP text character by character. Speed is set in characters per second
/// so long lines finish fast and short ones stay readable. The skip method
/// completes the reveal instantly. Also fires an optional event when finished.
/// </summary>
[RequireComponent(typeof(TextMeshProUGUI))]
public class TypewriterEffect : MonoBehaviour
{
    [Header("Speed")]
    [Tooltip("Characters revealed per second. 0 types instantly.")]
    [SerializeField] private float charactersPerSecond = 60f;

    [Header("Behaviour")]
    [Tooltip("When true, Play() also clears the label before typing.")]
    [SerializeField] private bool clearOnPlay = true;

    [Tooltip("Punctuation (., ! ? :) adds this much extra pause. 0 = none.")]
    [SerializeField, Range(0f, 0.5f)] private float punctuationPause = 0.06f;

    private TextMeshProUGUI _label;
    private Coroutine _routine;
    private string _target;

    public bool IsTyping => _routine != null;

    private void Awake()
    {
        _label = GetComponent<TextMeshProUGUI>();
    }

    private void OnDestroy()
    {
        StopAll();
    }

    /// <summary>
    /// Lazy label lookup. Script execution order is not guaranteed between
    /// components, so a caller's Awake may run before ours. Never assume
    /// _label is cached; always go through this.
    /// </summary>
    private void EnsureLabel()
    {
        if (_label == null) _label = GetComponent<TextMeshProUGUI>();
    }

    /// <summary>Types the given text from the start.</summary>
    public void Play(string text)
    {
        StopAll();
        EnsureLabel();
        _target = text ?? "";
        if (clearOnPlay) _label.text = "";
        if (charactersPerSecond <= 0f || _target.Length == 0)
        {
            _label.text = _target;
            return;
        }
        _routine = StartCoroutine(TypeRoutine());
    }

    /// <summary>Finishes the current reveal instantly.</summary>
    public void Skip()
    {
        if (_routine == null) return;
        StopAll();
        EnsureLabel();
        _label.text = _target ?? "";
    }

    private void StopAll()
    {
        if (_routine != null)
        {
            StopCoroutine(_routine);
            _routine = null;
        }
    }

    private IEnumerator TypeRoutine()
    {
        _label.maxVisibleCharacters = 0;
        _label.text = _target;
        _label.ForceMeshUpdate();

        int total = _target.Length;
        float interval = 1f / Mathf.Max(1f, charactersPerSecond);
        float nextRevealAt = Time.unscaledTime;
        int visible = 0;

        while (visible < total)
        {
            if (Time.unscaledTime >= nextRevealAt)
            {
                visible++;
                _label.maxVisibleCharacters = visible;
                char c = _target[visible - 1];
                bool punctuation = c == '.' || c == '!' || c == '?' || c == ',' || c == ':' || c == ';';
                nextRevealAt = Time.unscaledTime + interval + (punctuation ? punctuationPause : 0f);
            }
            yield return null;
        }

        _label.maxVisibleCharacters = int.MaxValue;
        _routine = null;
    }
}
