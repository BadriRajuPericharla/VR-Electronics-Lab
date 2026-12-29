using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Drives the simple experiment-select screen.
/// Experiment 01 is available; locked experiments show a temporary reason toast only when clicked.
/// </summary>
public class LevelSelectUI : MonoBehaviour
{
    [Header("Navigation")]
    [SerializeField] private Button experimentOneButton;
    [SerializeField] private Button backButton;

    [Tooltip("Locked experiment tiles in order: Experiment 02, 03, ... 10.")]
    [SerializeField] private List<Button> lockedLevelButtons = new List<Button>();

    [Header("Locked Feedback")]
    [SerializeField] private GameObject toastObject;
    [SerializeField] private TextMeshProUGUI toastLabel;
    [SerializeField] private float toastDuration = 3f;
    [Tooltip("Legacy option: keep the status line visible and reset it to idleToastText after a locked click.")]
    [SerializeField] private bool keepToastVisible = false;
    [SerializeField] private string idleToastText = "";

    [Header("Audio")]
    [SerializeField] private AudioSource uiAudio;
    [SerializeField] private AudioClip clickClip;
    [SerializeField] private AudioClip lockedClip;

    private Coroutine _toastRoutine;

    private void Awake()
    {
        // Tilt the experiment-select panel slightly toward the player and keep it facing them.
        // Positive pitch leans the top edge away from the player (backward tilt).
        WorldBillboard.AttachToAnchor("LevelSelectCanvas Anchor", 6f);

        if (toastLabel != null && keepToastVisible && !string.IsNullOrEmpty(idleToastText))
            toastLabel.text = idleToastText;
        if (toastObject != null)
            toastObject.SetActive(keepToastVisible && toastLabel != null && !string.IsNullOrEmpty(toastLabel.text));

        if (experimentOneButton != null) experimentOneButton.onClick.AddListener(OnExperimentOneClicked);
        if (backButton != null) backButton.onClick.AddListener(OnBackClicked);

        for (int i = 0; i < lockedLevelButtons.Count; i++)
        {
            if (lockedLevelButtons[i] == null) continue;
            int experimentNumber = i + 2; // list starts at Experiment 02
            lockedLevelButtons[i].onClick.AddListener(() => OnLockedExperimentClicked(experimentNumber));
        }
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace))
            OnBackClicked();
    }

    private void OnDestroy()
    {
        if (experimentOneButton != null) experimentOneButton.onClick.RemoveListener(OnExperimentOneClicked);
        if (backButton != null) backButton.onClick.RemoveListener(OnBackClicked);
    }

    private void OnExperimentOneClicked()
    {
        PlayClip(clickClip);
        SceneNavigator.LoadLevel01();
    }

    private void OnBackClicked()
    {
        PlayClip(clickClip);
        SceneNavigator.LoadMainMenu();
    }

    private void OnLockedExperimentClicked(int experimentNumber)
    {
        PlayClip(lockedClip);
        string message = $"Exp {experimentNumber} is locked - complete Exp 1 first.";
        if (toastLabel != null) toastLabel.text = message;

        if (_toastRoutine != null) StopCoroutine(_toastRoutine);
        _toastRoutine = StartCoroutine(ShowToastRoutine());
    }

    private IEnumerator ShowToastRoutine()
    {
        if (toastObject != null) toastObject.SetActive(true);
        yield return new WaitForSecondsRealtime(toastDuration);

        if (keepToastVisible)
        {
            if (toastLabel != null && !string.IsNullOrEmpty(idleToastText))
                toastLabel.text = idleToastText;
            if (toastObject != null) toastObject.SetActive(true);
        }
        else if (toastObject != null)
        {
            toastObject.SetActive(false);
        }

        _toastRoutine = null;
    }

    private void PlayClip(AudioClip clip)
    {
        if (uiAudio != null && clip != null)
            uiAudio.PlayOneShot(clip);
    }
}
