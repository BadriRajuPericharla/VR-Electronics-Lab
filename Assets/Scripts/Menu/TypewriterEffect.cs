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

    [Header("Sound")]
    [Tooltip("Soft tick played while characters reveal. Leave empty for silent typing.")]
    [SerializeField] private AudioClip typeClip;
    [Tooltip("Volume of each typing tick (kept subtle).")]
    [SerializeField, Range(0f, 0.5f)] private float typeVolume = 0.07f;
    [Tooltip("Play one tick every N revealed characters.")]
    [SerializeField, Range(1, 8)] private int charactersPerTick = 2;
    [Tooltip("Minimum seconds between ticks so fast lines never turn into a buzz.")]
    [SerializeField] private float minTickInterval = 0.045f;
    [Tooltip("Random pitch variation around 1.0 for a natural typing feel.")]
    [SerializeField, Range(0f, 0.3f)] private float pitchJitter = 0.06f;

    private TextMeshProUGUI _label;
    private Coroutine _routine;
    private string _target;
    private AudioSource _audio;
    private float _nextTickAt;

    public bool IsTyping => _routine != null;

    private void Awake()
    {
        _label = GetComponent<TextMeshProUGUI>();
    }

    private void EnsureAudio()
    {
        if (_audio != null) return;
        _audio = GetComponent<AudioSource>();
        if (_audio == null && typeClip != null)
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.loop = false;
            _audio.spatialBlend = 0f;
            _audio.dopplerLevel = 0f;
            _audio.volume = 1f;
        }
    }

    private void PlayTypeTick()
    {
        if (typeClip == null) return;
        if (Time.unscaledTime < _nextTickAt) return;
        EnsureAudio();
        if (_audio == null) return;

        _nextTickAt = Time.unscaledTime + Mathf.Max(0.01f, minTickInterval);
        _audio.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        _audio.PlayOneShot(typeClip, typeVolume);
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
        _label.maxVisibleCharacters = int.MaxValue;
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
        _label.maxVisibleCharacters = int.MaxValue;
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
                if (!char.IsWhiteSpace(c) && visible % Mathf.Max(1, charactersPerTick) == 0)
                    PlayTypeTick();
                nextRevealAt = Time.unscaledTime + interval + (punctuation ? punctuationPause : 0f);
            }
            yield return null;
        }

        _label.maxVisibleCharacters = int.MaxValue;
        _routine = null;
    }
}
