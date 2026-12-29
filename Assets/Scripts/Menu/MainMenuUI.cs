using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Drives the main OpenLab VR panel: Sandbox / Guided navigation and the About overlay.
/// </summary>
public class MainMenuUI : MonoBehaviour
{
    [Header("Navigation Buttons")]
    [SerializeField] private Button sandboxButton;
    [SerializeField] private Button guidedButton;
    [SerializeField] private Button aboutButton;
    [SerializeField] private Button closeAboutButton;
    [SerializeField] private Button closeAboutTopButton;
    [SerializeField] private Button quitButton;

    [Header("About Overlay")]
    [SerializeField] private GameObject aboutOverlay;

    [Header("Audio")]
    [SerializeField] private AudioSource uiAudio;
    [SerializeField] private AudioClip clickClip;

    private void Awake()
    {
        // Tilt the menu panel slightly toward the player and keep it facing them.
        // Positive pitch leans the top edge away from the player (backward tilt).
        WorldBillboard.AttachToAnchor("MainMenuCanvas Anchor", 6f);

        if (aboutOverlay != null) aboutOverlay.SetActive(false);

        if (sandboxButton != null) sandboxButton.onClick.AddListener(OnSandboxClicked);
        if (guidedButton != null) guidedButton.onClick.AddListener(OnGuidedClicked);
        if (aboutButton != null) aboutButton.onClick.AddListener(OnAboutClicked);
        if (closeAboutButton != null) closeAboutButton.onClick.AddListener(OnCloseAboutClicked);
        if (closeAboutTopButton != null) closeAboutTopButton.onClick.AddListener(OnCloseAboutClicked);
        if (quitButton != null) quitButton.onClick.AddListener(OnQuitClicked);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape) && aboutOverlay != null && aboutOverlay.activeSelf)
            OnCloseAboutClicked();
    }

    private void OnDestroy()
    {
        if (sandboxButton != null) sandboxButton.onClick.RemoveListener(OnSandboxClicked);
        if (guidedButton != null) guidedButton.onClick.RemoveListener(OnGuidedClicked);
        if (aboutButton != null) aboutButton.onClick.RemoveListener(OnAboutClicked);
        if (closeAboutButton != null) closeAboutButton.onClick.RemoveListener(OnCloseAboutClicked);
        if (closeAboutTopButton != null) closeAboutTopButton.onClick.RemoveListener(OnCloseAboutClicked);
        if (quitButton != null) quitButton.onClick.RemoveListener(OnQuitClicked);
    }

    private void PlayClick()
    {
        if (uiAudio != null && clickClip != null)
            uiAudio.PlayOneShot(clickClip);
    }

    private void OnSandboxClicked()
    {
        PlayClick();
        SceneNavigator.LoadSandbox();
    }

    private void OnGuidedClicked()
    {
        PlayClick();
        SceneNavigator.LoadLevelSelect();
    }

    private void OnAboutClicked()
    {
        PlayClick();
        if (aboutOverlay != null) aboutOverlay.SetActive(true);
    }

    private void OnCloseAboutClicked()
    {
        PlayClick();
        if (aboutOverlay != null) aboutOverlay.SetActive(false);
    }

    private void OnQuitClicked()
    {
        PlayClick();
        SceneNavigator.Quit();
    }
}
