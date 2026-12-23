using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Drives the simple experiment-select screen.
/// Experiment 01 is available; locked experiments show which experiment is locked and why.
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
    [Tooltip("Keep the status line on screen and reset it to idleToastText after a locked click.")]
    [SerializeField] private bool keepToastVisible = true;
    [SerializeField] private string idleToastText = "Complete Experiment 01 to unlock the remaining experiments.";

    [Header("Audio")]
    [SerializeField] private AudioSource uiAudio;
    [SerializeField] private AudioClip clickClip;
    [SerializeField] private AudioClip lockedClip;

    private Coroutine _toastRoutine;

    private void Awake()
    {
        if (toastLabel != null && !string.IsNullOrEmpty(idleToastText))
            toastLabel.text = idleToastText;
        if (toastObject != null)
            toastObject.SetActive(keepToastVisible);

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
        string message = $"Experiment {experimentNumber:00} is locked - complete Experiment 01 first.";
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
