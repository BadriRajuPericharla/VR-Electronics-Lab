using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Adds a small "Main Menu" plaque in the Sandbox Lab. Triggering it (or pressing Esc) returns to the hub.
/// </summary>
public class HubShortcutController : MonoBehaviour
{
    [SerializeField] private Button hubButton;
    [SerializeField] private bool escapeReturnsToMenu = true;

    [Header("Audio")]
    [SerializeField] private AudioSource uiAudio;
    [SerializeField] private AudioClip clickClip;

    private bool _loading;

    private void Awake()
    {
        if (hubButton != null) hubButton.onClick.AddListener(OnHubClicked);
    }

    private void OnDestroy()
    {
        if (hubButton != null) hubButton.onClick.RemoveListener(OnHubClicked);
    }

    private void Update()
    {
        if (_loading || !escapeReturnsToMenu) return;
        if (Input.GetKeyDown(KeyCode.Escape)) OnHubClicked();
    }

    private void OnHubClicked()
    {
        if (_loading) return;
        _loading = true;
        if (uiAudio != null && clickClip != null) uiAudio.PlayOneShot(clickClip);
        SceneNavigator.LoadMainMenu();
    }
}
