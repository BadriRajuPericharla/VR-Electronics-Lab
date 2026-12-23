using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Guided Learning - Experiment 01 ("Light the LED safely").
/// Handles the instructions ON/OFF toggle, the Back to Gallery button and
/// automatic live status feedback based on the LEDs in the lab scene.
/// </summary>
public class GuidedLevelController : MonoBehaviour
{
    [Header("Instructions")]
    [SerializeField] private GameObject instructionsContent;
    [SerializeField] private GameObject instructionsHiddenNote;
    [SerializeField] private Button toggleInstructionsButton;
    [SerializeField] private TextMeshProUGUI toggleInstructionsLabel;

    [Header("Navigation")]
    [SerializeField] private Button backToGalleryButton;

    [Header("Status")]
    [SerializeField] private TextMeshProUGUI statusLabel;
    [SerializeField] private Image statusIcon;
    [SerializeField] private float statusCheckInterval = 0.35f;
    [SerializeField] private Color idleColor = new Color(0.72f, 0.80f, 0.88f, 1f);
    [SerializeField] private Color successColor = new Color(0.46f, 0.92f, 0.74f, 1f);
    [SerializeField] private Color failureColor = new Color(1f, 0.48f, 0.44f, 1f);

    [Header("Audio")]
    [SerializeField] private AudioSource uiAudio;
    [SerializeField] private AudioClip clickClip;
    [SerializeField] private AudioClip completeClip;

    private bool _instructionsVisible = true;
    private bool _leaving;
    private float _timer;
    private int _lastStatus = -1;

    private void Awake()
    {
        if (toggleInstructionsButton != null)
            toggleInstructionsButton.onClick.AddListener(ToggleInstructions);
        if (backToGalleryButton != null)
            backToGalleryButton.onClick.AddListener(OnBackClicked);

        ApplyInstructionsState();
        RefreshStatus(true);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape) && !_leaving)
        {
            OnBackClicked();
            return;
        }

        _timer += Time.unscaledDeltaTime;
        if (_timer >= statusCheckInterval)
        {
            _timer = 0f;
            RefreshStatus(false);
        }
    }

    private void OnDestroy()
    {
        if (toggleInstructionsButton != null)
            toggleInstructionsButton.onClick.RemoveListener(ToggleInstructions);
        if (backToGalleryButton != null)
            backToGalleryButton.onClick.RemoveListener(OnBackClicked);
    }

    private void PlayClick()
    {
        if (uiAudio != null && clickClip != null) uiAudio.PlayOneShot(clickClip);
    }

    private void ToggleInstructions()
    {
        PlayClick();
        _instructionsVisible = !_instructionsVisible;
        ApplyInstructionsState();
    }

    private void ApplyInstructionsState()
    {
        if (instructionsContent != null) instructionsContent.SetActive(_instructionsVisible);
        if (instructionsHiddenNote != null) instructionsHiddenNote.SetActive(!_instructionsVisible);
        if (toggleInstructionsLabel != null)
            toggleInstructionsLabel.text = _instructionsVisible ? "Instructions: ON" : "Instructions: OFF";
    }

    private void OnBackClicked()
    {
        if (_leaving) return;
        _leaving = true;
        PlayClick();
        SceneNavigator.LoadLevelSelect();
    }

    private void RefreshStatus(bool force)
    {
        LEDComponent[] leds = FindObjectsByType<LEDComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        bool anyGlowing = false;
        bool anyBlown = false;

        foreach (LEDComponent led in leds)
        {
            if (led == null) continue;
            if (led.currentState == LEDComponent.LEDState.Glowing) anyGlowing = true;
            else if (led.currentState == LEDComponent.LEDState.Blown) anyBlown = true;
        }

        int status = anyGlowing ? 1 : (anyBlown ? 2 : 0);
        if (!force && status == _lastStatus) return;
        _lastStatus = status;

        if (status == 1)
        {
            if (statusLabel != null)
            {
                statusLabel.text = "LED GLOWING - experiment complete!\nYou built a safe working circuit.";
                statusLabel.color = successColor;
            }
            if (statusIcon != null) statusIcon.color = successColor;
            if (!force && uiAudio != null && completeClip != null) uiAudio.PlayOneShot(completeClip);
        }
        else if (status == 2)
        {
            if (statusLabel != null)
            {
                statusLabel.text = "LED burned out - too much current.\nUse a series resistor (330 ohm) and rebuild the loop.";
                statusLabel.color = failureColor;
            }
            if (statusIcon != null) statusIcon.color = failureColor;
        }
        else
        {
            if (statusLabel != null)
            {
                statusLabel.text = "Waiting for your circuit...\nStatus updates automatically when an LED glows or fails.";
                statusLabel.color = idleColor;
            }
            if (statusIcon != null) statusIcon.color = idleColor;
        }
    }
}
