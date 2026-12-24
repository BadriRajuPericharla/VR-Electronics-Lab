using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>
/// Returns to the Main Menu from the Sandbox Lab / Guided Experiment.
/// Primary path is a real controller button: the left controller Menu button,
/// with the left controller X button as a second hardware fallback. It listens
/// through both the Input System and Unity's XR device API so the binding does
/// not depend on a specific OpenXR controller layout or on keyboard input.
/// Keyboard M / Esc are desktop-simulator conveniences only.
/// </summary>
public class HubShortcutController : MonoBehaviour
{
    [Header("Optional legacy plaque button")]
    [SerializeField] private Button hubButton;
    [SerializeField] private bool escapeReturnsToMenu = true;

    [Header("Controller / desktop fallback")]
    [SerializeField] private bool controllerMenuReturnsToMenu = true;
    [SerializeField] private bool keyboardMReturnsToMenu = true;

    [Header("Audio")]
    [SerializeField] private AudioSource uiAudio;
    [SerializeField] private AudioClip clickClip;

    private const float ShortcutDebounce = 0.25f;

    private bool _loading;
    private float _lastShortcutTime = -10f;
    private InputAction _menuAction;

    private readonly List<UnityEngine.XR.InputDevice> _leftDevices = new List<UnityEngine.XR.InputDevice>();
    private readonly List<UnityEngine.XR.InputDevice> _rightDevices = new List<UnityEngine.XR.InputDevice>();
    private bool _menuButtonWasDown;
    private bool _primaryButtonWasDown;

    private void Awake()
    {
        if (hubButton != null) hubButton.onClick.AddListener(TriggerShortcut);
    }

    private void OnEnable()
    {
        if (!controllerMenuReturnsToMenu && !keyboardMReturnsToMenu) return;

        _menuAction = new InputAction("OpenLabMenuShortcut", InputActionType.Button);
        if (controllerMenuReturnsToMenu)
        {
            // Physical Quest / OpenXR hand controllers expose menu and primaryButton (left X).
            // The XR Device Simulator exposes the same hardware controls as menuButton/primaryButton.
            _menuAction.AddBinding("<XRController>{LeftHand}/menu");
            _menuAction.AddBinding("<XRController>{LeftHand}/menuButton");
            _menuAction.AddBinding("<XRController>{LeftHand}/primaryButton");
            _menuAction.AddBinding("<XRController>{RightHand}/menu");
            _menuAction.AddBinding("<XRController>{RightHand}/menuButton");
        }
        if (keyboardMReturnsToMenu)
            _menuAction.AddBinding("<Keyboard>/m");
        _menuAction.performed += OnMenuActionPerformed;
        _menuAction.Enable();
    }

    private void OnDisable()
    {
        if (_menuAction != null)
        {
            _menuAction.performed -= OnMenuActionPerformed;
            _menuAction.Disable();
            _menuAction.Dispose();
            _menuAction = null;
        }
    }

    private void OnDestroy()
    {
        if (hubButton != null) hubButton.onClick.RemoveListener(TriggerShortcut);
    }

    private void Update()
    {
        if (_loading) return;

        if (escapeReturnsToMenu && Input.GetKeyDown(KeyCode.Escape))
        {
            TriggerShortcut();
            return;
        }

        if (!controllerMenuReturnsToMenu) return;
        PollXrControllerButtons();
    }

    /// <summary>
    /// Hardware fallback using Unity's XR input devices. This works with OpenXR Quest
    /// controllers even if an Input System action binding is unavailable.
    /// </summary>
    private void PollXrControllerButtons()
    {
        bool menuDown = false;
        bool primaryDown = false;

        UnityEngine.XR.InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, _leftDevices);
        for (int i = 0; i < _leftDevices.Count; i++)
        {
            UnityEngine.XR.InputDevice device = _leftDevices[i];
            if (!device.isValid) continue;
            if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton, out bool menu) && menu) menuDown = true;
            if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool primary) && primary) primaryDown = true;
        }

        UnityEngine.XR.InputDevices.GetDevicesAtXRNode(XRNode.RightHand, _rightDevices);
        for (int i = 0; i < _rightDevices.Count; i++)
        {
            UnityEngine.XR.InputDevice device = _rightDevices[i];
            if (!device.isValid) continue;
            if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton, out bool menu) && menu) menuDown = true;
        }

        if ((menuDown && !_menuButtonWasDown) || (primaryDown && !_primaryButtonWasDown))
            TriggerShortcut();

        _menuButtonWasDown = menuDown;
        _primaryButtonWasDown = primaryDown;
    }

    private void OnMenuActionPerformed(InputAction.CallbackContext context)
    {
        TriggerShortcut();
    }

    private void TriggerShortcut()
    {
        if (_loading) return;
        if (Time.unscaledTime - _lastShortcutTime < ShortcutDebounce) return;

        _lastShortcutTime = Time.unscaledTime;
        _loading = true;
        if (uiAudio != null && clickClip != null) uiAudio.PlayOneShot(clickClip);
        SceneNavigator.LoadMainMenu();
    }
}
