using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Guided Learning - Experiment 01 ("Light the LED safely").
///
/// Panels:
///   Start panel      - follows the player, typewriter intro, Skip + Start buttons.
///   Task / Assistant - one follow panel (bottom centre) that acts as the player's
///                      lab assistant: live situation-aware text, typewriter reveal,
///                      step progress, shop button outlines and guided shop order.
///   Warning popup    - separate panel that pops up in front of the player with a
///                      risk-coloured triangle; Troubleshoot shows fix steps in the
///                      task/assistant panel, Run Anyway shows the outcome.
///   Outcome view     - inside the task panel after Run Anyway.
///   Completion panel - fixed in front of the player once; Do It Again reloads
///                      the experiment, Next Experiment (coming soon) and Menu.
///
/// Before Start everything is gated: shop, menu shortcut, locomotion and the
/// circuit evaluation are all off.
/// </summary>
public class GuidedLevelController : MonoBehaviour
{
    [Header("Start")]
    [SerializeField] private GameObject startPanelRoot;
    [SerializeField] private UIFollowPlayer startFollow;
    [SerializeField] private Button startButton;
    [SerializeField] private Button skipButton;
    [SerializeField] private TextMeshProUGUI introLabel;
    [SerializeField] private TypewriterEffect introTypewriter;
    [SerializeField] private UIPanelTransition startTransition;
    [SerializeField] private string introText =
        "Welcome to Experiment 01. I am your lab assistant. Together we will build a real circuit: a 5 V battery, a 330 \u2126 resistor, an LED and two jumper wires. " +
        "Watch this panel and I will tell you exactly what to do next, including how to buy each part from the shop.";

    [Header("Task / Assistant Panel")]
    [SerializeField] private GameObject mainPanelRoot;
    [SerializeField] private UIPanelTransition mainTransition;
    [SerializeField] private GameObject instructionsView;
    [SerializeField] private GameObject instructionsContent;
    [SerializeField] private GameObject instructionsHiddenNote;
    [SerializeField] private Button toggleInstructionsButton;
    [SerializeField] private TextMeshProUGUI toggleInstructionsLabel;
    [SerializeField] private TextMeshProUGUI taskInstructionLabel;
    [SerializeField] private TypewriterEffect taskTypewriter;
    [SerializeField] private TextMeshProUGUI taskDetailLabel;
    [SerializeField] private TypewriterEffect taskDetailTypewriter;
    [SerializeField] private TextMeshProUGUI stepProgressLabel;

    [Header("Navigation")]
    [SerializeField] private Button backToGalleryButton;

    [Header("Warning Popup")]
    [SerializeField] private GameObject warningPanelRoot;
    [SerializeField] private UIFollowPlayer warningFollow;
    [SerializeField] private UIPanelTransition warningTransition;
    [SerializeField] private TextMeshProUGUI warningSeverityLabel;
    [SerializeField] private TextMeshProUGUI warningTitleLabel;
    [SerializeField] private TextMeshProUGUI warningBodyLabel;
    [SerializeField] private TriangleGraphic warningTriangle;
    [SerializeField] private Image warningAccent;
    [SerializeField] private Button troubleshootButton;
    [SerializeField] private TextMeshProUGUI troubleshootLabel;
    [SerializeField] private Button runAnywayButton;

    [Header("Outcome")]
    [SerializeField] private GameObject outcomeView;
    [SerializeField] private TextMeshProUGUI outcomeOverlineLabel;
    [SerializeField] private TextMeshProUGUI outcomeTitleLabel;
    [SerializeField] private TextMeshProUGUI outcomeBodyLabel;

    [Header("Completion")]
    [SerializeField] private GameObject completionPanelRoot;
    [SerializeField] private UIFollowPlayer completionFollow;
    [SerializeField] private Button doItAgainButton;
    [SerializeField] private Button nextExperimentButton;
    [SerializeField] private Button menuButton;
    [SerializeField] private TextMeshProUGUI comingSoonLabel;

    [Header("Gating")]
    [SerializeField] private HubShortcutController hubShortcut;
    [SerializeField] private ShopInputHandler shopInputHandler;
    [SerializeField] private ShopUI shopUI;

    [Header("Status")]
    [SerializeField] private float statusCheckInterval = 0.2f;
    [SerializeField] private Color mediumRiskColor = new Color(1f, 0.76f, 0.42f, 1f);
    [SerializeField] private Color highRiskColor = new Color(1f, 0.52f, 0.47f, 1f);
    [SerializeField] private Color highlightColor = new Color(0.52f, 0.87f, 1f, 1f);

    [Header("Audio")]
    [SerializeField] private AudioSource uiAudio;
    [SerializeField] private AudioClip clickClip;
    [SerializeField] private AudioClip completeClip;
    [SerializeField] private AudioClip lockedClip;

    private enum PanelView { Instructions, Outcome }
    private enum WarningKind { None, Reversed, Overcurrent }
    private enum OutcomeKind { StayedOff, Blown }

    private readonly GuidedInstructionEngine _engine = new GuidedInstructionEngine();
    private CircuitSolver _solver;
    private ShopUI _shopUiCache;
    private bool _started;
    private bool _instructionsVisible = true;
    private PanelView _currentView = (PanelView)(-1);
    private CanvasGroup _instructionsGroup;
    private CanvasGroup _outcomeGroup;
    private Coroutine _viewFade;
    private string _lastTaskText;
    private string _lastDetailText;
    private string _lastProgressText;

    private WarningKind _activeWarning = WarningKind.None;
    private WarningKind _troubleshootingKind = WarningKind.None;
    private LEDComponent _warningLed;
    private bool _warningPopupVisible;

    private bool _showingOutcome;
    private OutcomeKind _outcomeKind;
    private LEDComponent _outcomeLed;
    private float _outcomeCurrent;
    private float _outcomeLimit;
    private int _outcomeSignature;

    private bool _completed;
    private bool _leaving;
    private float _timer;
    private bool _evaluateRequested;

    private struct HighlightEntry
    {
        public Button button;
        public UIButtonHighlight highlight;
    }

    private readonly List<HighlightEntry> _highlights = new List<HighlightEntry>();

    // Gating state.
    private readonly List<Behaviour> _gatedLocomotion = new List<Behaviour>();

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        ResolveSolver();
        if (_solver != null) _solver.suppressLedBurnout = true;

        _shopUiCache = shopUI != null ? shopUI : FindAnyObjectByType<ShopUI>();
        if (_shopUiCache != null) _shopUiCache.StateChanged += OnShopStateChanged;

        if (instructionsView != null) _instructionsGroup = EnsureGroup(instructionsView);
        if (outcomeView != null) _outcomeGroup = EnsureGroup(outcomeView);

        if (startButton != null) startButton.onClick.AddListener(OnStartClicked);
        if (skipButton != null) skipButton.onClick.AddListener(OnSkipIntroClicked);
        if (toggleInstructionsButton != null) toggleInstructionsButton.onClick.AddListener(ToggleInstructions);
        if (backToGalleryButton != null) backToGalleryButton.onClick.AddListener(OnBackClicked);
        if (troubleshootButton != null) troubleshootButton.onClick.AddListener(OnTroubleshootClicked);
        if (runAnywayButton != null) runAnywayButton.onClick.AddListener(OnRunAnywayClicked);
        if (doItAgainButton != null) doItAgainButton.onClick.AddListener(OnDoItAgainClicked);
        if (nextExperimentButton != null) nextExperimentButton.onClick.AddListener(OnNextExperimentClicked);
        if (menuButton != null) menuButton.onClick.AddListener(OnMenuClicked);

        if (comingSoonLabel != null) comingSoonLabel.gameObject.SetActive(false);

        // Gated until Start: everything except the Start panel itself.
        CollectGatedLocomotion();
        ApplyPreStartGating();

        if (mainPanelRoot != null) mainPanelRoot.SetActive(false);
        if (completionPanelRoot != null) completionPanelRoot.SetActive(false);
        if (warningPanelRoot != null) warningPanelRoot.SetActive(false);
        if (startPanelRoot != null) startPanelRoot.SetActive(true);
        if (startFollow != null) startFollow.SnapToPlayer();
        if (startTransition != null) startTransition.ShowInstant();

        ApplyInstructionsState();
        SetView(PanelView.Instructions, instant: true);
    }

    private void Start()
    {
        // All Awake calls (including every TypewriterEffect / UIPanelTransition on
        // the panels) have run by now, so the intro cannot hit an uninitialised
        // component regardless of script execution order.
        PlayIntro();
    }

    private void OnDestroy()
    {
        if (_shopUiCache != null) _shopUiCache.StateChanged -= OnShopStateChanged;

        if (startButton != null) startButton.onClick.RemoveListener(OnStartClicked);
        if (skipButton != null) skipButton.onClick.RemoveListener(OnSkipIntroClicked);
        if (toggleInstructionsButton != null) toggleInstructionsButton.onClick.RemoveListener(ToggleInstructions);
        if (backToGalleryButton != null) backToGalleryButton.onClick.RemoveListener(OnBackClicked);
        if (troubleshootButton != null) troubleshootButton.onClick.RemoveListener(OnTroubleshootClicked);
        if (runAnywayButton != null) runAnywayButton.onClick.RemoveListener(OnRunAnywayClicked);
        if (doItAgainButton != null) doItAgainButton.onClick.RemoveListener(OnDoItAgainClicked);
        if (nextExperimentButton != null) nextExperimentButton.onClick.RemoveListener(OnNextExperimentClicked);
        if (menuButton != null) menuButton.onClick.RemoveListener(OnMenuClicked);

        ClearGuidedHighlights();
        if (_solver != null) _solver.suppressLedBurnout = false;
    }

    private static CanvasGroup EnsureGroup(GameObject go)
    {
        CanvasGroup group = go.GetComponent<CanvasGroup>();
        if (group == null) group = go.AddComponent<CanvasGroup>();
        return group;
    }

    // ------------------------------------------------------------------ gating

    private void CollectGatedLocomotion()
    {
        _gatedLocomotion.Clear();
        foreach (Object obj in FindObjectsByType<ActionBasedContinuousMoveProvider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            _gatedLocomotion.Add((Behaviour)obj);
        foreach (Object obj in FindObjectsByType<ActionBasedSnapTurnProvider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            _gatedLocomotion.Add((Behaviour)obj);
        foreach (Object obj in FindObjectsByType<TeleportationProvider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            _gatedLocomotion.Add((Behaviour)obj);
    }

    private void ApplyPreStartGating()
    {
        if (hubShortcut != null) hubShortcut.enabled = false;
        if (shopInputHandler != null) shopInputHandler.enabled = false;
        foreach (Behaviour provider in _gatedLocomotion)
            if (provider != null) provider.enabled = false;
    }

    private void ApplyPostStartGating()
    {
        if (hubShortcut != null) hubShortcut.enabled = true;
        if (shopInputHandler != null) shopInputHandler.enabled = true;
        foreach (Behaviour provider in _gatedLocomotion)
            if (provider != null) provider.enabled = true;
    }

    // ------------------------------------------------------------------ start panel

    private void PlayIntro()
    {
        if (introTypewriter != null) introTypewriter.Play(introText);
        else if (introLabel != null) introLabel.text = introText;
    }

    private void OnSkipIntroClicked()
    {
        PlayClick();
        if (introTypewriter != null) introTypewriter.Skip();
    }

    private void OnStartClicked()
    {
        if (_started) return;
        _started = true;
        PlayClick();

        if (introTypewriter != null) introTypewriter.Skip();

        if (startTransition != null) startTransition.Hide();
        else if (startPanelRoot != null) startPanelRoot.SetActive(false);
        if (startFollow != null) startFollow.enabled = false; // stop following once hidden

        if (mainPanelRoot != null) mainPanelRoot.SetActive(true);
        if (mainTransition != null) mainTransition.Show();

        ApplyPostStartGating();

        _timer = 0f;
        RefreshInstructions();
    }

    // ------------------------------------------------------------------ update loop

    private void Update()
    {
        if (!_started) return;

        if (Input.GetKeyDown(KeyCode.Escape) && !_leaving)
        {
            OnBackClicked();
            return;
        }

        if (_completed || _leaving) return;

        _timer += Time.unscaledDeltaTime;
        float interval = Mathf.Max(0.05f, statusCheckInterval);
        if (_evaluateRequested || _timer >= interval)
        {
            _timer = 0f;
            _evaluateRequested = false;
            Evaluate();
        }
    }

    private void OnShopStateChanged()
    {
        if (_started && !_completed && !_leaving)
            _evaluateRequested = true;
    }

    private CircuitSolver ResolveSolver()
    {
        if (_solver == null) _solver = FindAnyObjectByType<CircuitSolver>();
        return _solver;
    }

    private ShopUI ResolveShop()
    {
        if (_shopUiCache == null)
        {
            _shopUiCache = shopUI != null ? shopUI : FindAnyObjectByType<ShopUI>();
            if (_shopUiCache != null) _shopUiCache.StateChanged += OnShopStateChanged;
        }
        return _shopUiCache;
    }

    private void PlayClick()
    {
        if (uiAudio != null && clickClip != null) uiAudio.PlayOneShot(clickClip);
    }

    // ------------------------------------------------------------------ instructions / task panel

    private void ToggleInstructions()
    {
        if (_currentView != PanelView.Instructions) return;
        PlayClick();
        _instructionsVisible = !_instructionsVisible;
        ApplyInstructionsState();
    }

    private void ApplyInstructionsState()
    {
        if (instructionsContent != null) instructionsContent.SetActive(_instructionsVisible);
        if (instructionsHiddenNote != null) instructionsHiddenNote.SetActive(!_instructionsVisible);
        if (toggleInstructionsLabel != null)
            toggleInstructionsLabel.text = _instructionsVisible ? "Instructions: On" : "Instructions: Off";
    }

    private void RefreshInstructions()
    {
        _activeWarning = WarningKind.None;
        _warningLed = null;
        _troubleshootingKind = WarningKind.None;

        GuidedInstruction snapshot = _engine.Evaluate();
        ApplyInstruction(snapshot);

        SetView(PanelView.Instructions);
        ApplyInstructionsState();
    }

    private void ApplyInstruction(GuidedInstruction snapshot)
    {
        if (snapshot == null) return;

        ApplyTaskText(snapshot.Instruction, snapshot.Detail);

        int stepCount = GuidedInstructionEngine.StepCount;
        int activeIndex = Mathf.Clamp(snapshot.StepIndex, 0, stepCount - 1);
        UpdateProgress("STEP " + (activeIndex + 1) + " OF " + stepCount);

        ApplyShopGuidance(snapshot);
    }

    private void ApplyTaskText(string main, string detail)
    {
        main = main ?? "";
        detail = detail ?? "";

        if (taskInstructionLabel != null && main != _lastTaskText)
        {
            _lastTaskText = main;
            if (taskTypewriter != null) taskTypewriter.Play(main);
            else taskInstructionLabel.text = main;
        }

        if (taskDetailLabel != null && detail != _lastDetailText)
        {
            _lastDetailText = detail;
            if (taskDetailTypewriter != null) taskDetailTypewriter.Play(detail);
            else taskDetailLabel.text = detail;
        }
    }

    private void UpdateProgress(string progress)
    {
        if (stepProgressLabel == null) return;
        if (progress == _lastProgressText) return;
        _lastProgressText = progress;
        stepProgressLabel.text = progress;
    }

    // ------------------------------------------------------------------ guided shop

    private void ApplyShopGuidance(GuidedInstruction snapshot)
    {
        ShopUI shop = ResolveShop();
        if (shop == null) return;

        bool hasNeeded = snapshot != null && !string.IsNullOrEmpty(snapshot.NeededComponentName);

        // Only the category/component for the next needed part stays clickable.
        foreach (KeyValuePair<ComponentCategory, Button> kvp in shop.CategoryButtons)
        {
            if (kvp.Value == null) continue;
            kvp.Value.interactable = hasNeeded && kvp.Key == snapshot.NeededCategory;
        }

        foreach (KeyValuePair<ComponentEntrySO, Button> kvp in shop.ComponentButtons)
        {
            if (kvp.Value == null) continue;
            ComponentEntrySO comp = kvp.Key;
            bool allowed = hasNeeded && comp != null &&
                           comp.category == snapshot.NeededCategory &&
                           string.Equals(comp.componentName, snapshot.NeededComponentName, System.StringComparison.OrdinalIgnoreCase);
            kvp.Value.interactable = allowed;
        }

        // Values stay clickable: picking a wrong value lets the assistant explain why
        // it is wrong and guide the player to scrap it in the delete bin.
        foreach (Button valueButton in shop.ValueButtons)
        {
            if (valueButton != null) valueButton.interactable = true;
        }
        if (shop.ConfirmButton != null) shop.ConfirmButton.interactable = true;

        List<Button> desired = new List<Button>();
        if (shop.IsOpen && snapshot != null)
        {
            switch (snapshot.ShopTarget)
            {
                case GuidedShopTarget.Category:
                    if (shop.CategoryButtons.TryGetValue(snapshot.NeededCategory, out Button categoryButton) && categoryButton != null)
                        desired.Add(categoryButton);
                    break;

                case GuidedShopTarget.Component:
                    foreach (KeyValuePair<ComponentEntrySO, Button> kvp in shop.ComponentButtons)
                    {
                        ComponentEntrySO comp = kvp.Key;
                        if (comp == null || kvp.Value == null) continue;
                        if (comp.category == snapshot.NeededCategory &&
                            string.Equals(comp.componentName, snapshot.NeededComponentName, System.StringComparison.OrdinalIgnoreCase))
                        {
                            desired.Add(kvp.Value);
                            break;
                        }
                    }
                    break;

                case GuidedShopTarget.Value:
                    if (snapshot.ShopTargetValueIndex == -2)
                    {
                        foreach (Button valueButton in shop.ValueButtons)
                            if (valueButton != null) desired.Add(valueButton);
                    }
                    else if (snapshot.ShopTargetValueIndex >= 0 && snapshot.ShopTargetValueIndex < shop.ValueButtons.Count)
                    {
                        Button valueButton = shop.ValueButtons[snapshot.ShopTargetValueIndex];
                        if (valueButton != null) desired.Add(valueButton);
                    }
                    break;

                case GuidedShopTarget.Spawn:
                    if (shop.ConfirmButton != null && shop.ConfirmButton.gameObject.activeInHierarchy)
                        desired.Add(shop.ConfirmButton);
                    break;
            }
        }

        SetGuidedHighlights(desired);
    }

    private void SetGuidedHighlights(List<Button> desired)
    {
        for (int i = _highlights.Count - 1; i >= 0; i--)
        {
            HighlightEntry entry = _highlights[i];
            bool keep = entry.button != null && entry.highlight != null && desired.Contains(entry.button);
            if (keep) continue;

            if (entry.highlight != null) Destroy(entry.highlight.gameObject);
            _highlights.RemoveAt(i);
        }

        for (int i = 0; i < desired.Count; i++)
        {
            Button button = desired[i];
            if (button == null || !button.gameObject.activeInHierarchy) continue;

            bool already = false;
            for (int j = 0; j < _highlights.Count; j++)
            {
                if (_highlights[j].button == button) { already = true; break; }
            }
            if (already) continue;

            UIButtonHighlight highlight = UIButtonHighlight.Attach(button, highlightColor);
            if (highlight != null)
                _highlights.Add(new HighlightEntry { button = button, highlight = highlight });
        }
    }

    private void ClearGuidedHighlights()
    {
        for (int i = 0; i < _highlights.Count; i++)
        {
            if (_highlights[i].highlight != null) Destroy(_highlights[i].highlight.gameObject);
        }
        _highlights.Clear();
    }

    // ------------------------------------------------------------------ view switching (smooth)

    private void SetView(PanelView view, bool instant = false)
    {
        if (_currentView == view && !instant) return;
        _currentView = view;

        bool showInstructions = view == PanelView.Instructions;
        bool showOutcome = view == PanelView.Outcome;

        if (instant)
        {
            if (instructionsView != null) instructionsView.SetActive(showInstructions);
            if (outcomeView != null) outcomeView.SetActive(showOutcome);
            if (toggleInstructionsButton != null)
                toggleInstructionsButton.gameObject.SetActive(showInstructions);
            SetGroupAlpha(_instructionsGroup, showInstructions ? 1f : 0f);
            SetGroupAlpha(_outcomeGroup, showOutcome ? 1f : 0f);
            return;
        }

        // Soft crossfade between views: no hard cuts.
        if (_viewFade != null) StopCoroutine(_viewFade);
        _viewFade = StartCoroutine(FadeViews(showInstructions, showOutcome));
    }

    private System.Collections.IEnumerator FadeViews(bool showInstructions, bool showOutcome)
    {
        const float duration = 0.16f;

        if (instructionsView != null && instructionsView.activeSelf != showInstructions)
            instructionsView.SetActive(true);
        if (outcomeView != null && outcomeView.activeSelf != showOutcome)
            outcomeView.SetActive(true);

        float a = 0f;
        while (a < duration)
        {
            a += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(a / duration));
            SetGroupAlpha(_instructionsGroup, showInstructions ? k : 1f - k);
            SetGroupAlpha(_outcomeGroup, showOutcome ? k : 1f - k);
            yield return null;
        }

        if (instructionsView != null) instructionsView.SetActive(showInstructions);
        if (outcomeView != null) outcomeView.SetActive(showOutcome);
        if (toggleInstructionsButton != null)
            toggleInstructionsButton.gameObject.SetActive(showInstructions);
        SetGroupAlpha(_instructionsGroup, showInstructions ? 1f : 0f);
        SetGroupAlpha(_outcomeGroup, showOutcome ? 1f : 0f);
        _viewFade = null;
    }

    private static void SetGroupAlpha(CanvasGroup group, float alpha)
    {
        if (group == null) return;
        group.alpha = alpha;
        group.interactable = alpha > 0.5f;
        group.blocksRaycasts = alpha > 0.5f;
    }

    // ------------------------------------------------------------------ warnings

    private void OnTroubleshootClicked()
    {
        if (!_warningPopupVisible || _activeWarning == WarningKind.None) return;
        PlayClick();
        _troubleshootingKind = _activeWarning;
        HideWarningPopup();
        ShowTroubleshootTask(_troubleshootingKind);
    }

    private void ShowTroubleshootTask(WarningKind kind)
    {
        if (kind == WarningKind.None) return;

        // Make sure the fix steps are visible even if instructions were toggled off.
        _instructionsVisible = true;
        ApplyInstructionsState();
        SetView(PanelView.Instructions);

        if (kind == WarningKind.Reversed)
        {
            ApplyTaskText(
                "Troubleshooting: the LED is reversed.",
                "1. Pull the LED out of the breadboard. 2. Turn it around so the longer leg (anode) faces the resistor and battery + side. 3. Push both legs into free holes in the same row. I will clear this warning once it is oriented correctly.");
        }
        else
        {
            ApplyTaskText(
                "Troubleshooting: too much current is flowing through the LED.",
                "1. Switch the battery off. 2. Put the 330 \u03a9 resistor in series between the battery + wire and the LED's longer leg (anode). 3. Check the LED, reconnect and switch the battery on. 330 \u03a9 keeps the current near 9 mA, safely below the 20 mA limit.");
        }
        UpdateProgress("TROUBLESHOOTING");
    }

    private void ShowWarning(WarningKind kind, LEDComponent led)
    {
        bool high = kind == WarningKind.Overcurrent;
        Color risk = high ? highRiskColor : mediumRiskColor;
        bool changed = _activeWarning != kind || _warningLed != led;

        _activeWarning = kind;
        _warningLed = led;

        if (warningSeverityLabel != null)
        {
            warningSeverityLabel.text = high ? "HIGH RISK" : "MEDIUM RISK";
            warningSeverityLabel.color = risk;
        }
        if (warningTitleLabel != null)
            warningTitleLabel.text = high ? "LED will burn out" : "LED is reversed";
        if (warningTriangle != null)
        {
            warningTriangle.color = risk;
            warningTriangle.SetVerticesDirty();
        }
        if (warningAccent != null) warningAccent.color = risk;

        if (warningBodyLabel != null)
        {
            string body;
            if (kind == WarningKind.Overcurrent)
            {
                float current = led != null ? led.overcurrentCurrent : 0f;
                float limit = led != null ? led.maxSafeCurrent : 0.03f;
                body = "About " + FormatCurrent(current) + " would flow through this LED. Safe limit: " +
                       FormatCurrent(limit) + ".";
            }
            else
            {
                body = "Current cannot flow through this LED, so it will stay off.";
            }

            if (warningBodyLabel.text != body) warningBodyLabel.text = body;
        }

        if (warningPanelRoot != null)
        {
            // The hide animation deactivates the canvas (child of the follow anchor),
            // so the canvas itself must be re-activated before showing again.
            GameObject warningCanvas = warningTransition != null ? warningTransition.gameObject : warningPanelRoot;
            bool canvasActive = warningCanvas != null && warningCanvas.activeInHierarchy;

            if (!_warningPopupVisible || !canvasActive)
            {
                if (warningFollow != null) warningFollow.SnapToPlayer();
                warningPanelRoot.SetActive(true);
                if (warningTransition != null)
                {
                    if (warningCanvas != null && !warningCanvas.activeSelf) warningCanvas.SetActive(true);
                    warningTransition.HideInstant();
                    warningTransition.Show();
                }
                _warningPopupVisible = true;
            }
            else if (changed && warningFollow != null)
            {
                warningFollow.SnapToPlayer();
            }
        }

        // Tell the player what to do on the single task / assistant panel.
        _instructionsVisible = true;
        ApplyInstructionsState();
        SetView(PanelView.Instructions);
        ApplyTaskText(
            high ? "Warning: too much current is about to burn out the LED." : "Warning: the LED is connected backwards.",
            "Use Troubleshoot on the warning panel and I will give you the fix step by step - or choose Run Anyway to see what happens.");
        UpdateProgress("ATTENTION");
    }

    private void HideWarningPopup()
    {
        _warningPopupVisible = false;

        GameObject warningCanvas = warningTransition != null ? warningTransition.gameObject : warningPanelRoot;
        if (warningCanvas == null || !warningCanvas.activeSelf) return;

        if (warningTransition != null) warningTransition.Hide();
        else warningCanvas.SetActive(false);
    }

    private void OnRunAnywayClicked()
    {
        if (!_warningPopupVisible || _activeWarning == WarningKind.None) return;
        PlayClick();

        LEDComponent led = _warningLed;
        WarningKind kind = _activeWarning;

        if (kind == WarningKind.Reversed)
        {
            _outcomeKind = OutcomeKind.StayedOff;
            _outcomeLed = led;
        }
        else
        {
            _outcomeKind = OutcomeKind.Blown;
            _outcomeLed = led;
            _outcomeCurrent = led != null ? led.overcurrentCurrent : 0f;
            _outcomeLimit = led != null ? led.maxSafeCurrent : 0.03f;

            CircuitSolver solver = ResolveSolver();
            if (solver != null)
            {
                solver.suppressLedBurnout = false;
                try
                {
                    solver.SolveImmediate();
                }
                finally
                {
                    solver.suppressLedBurnout = true;
                }
            }
        }

        _showingOutcome = true;
        _activeWarning = WarningKind.None;
        _troubleshootingKind = WarningKind.None;
        _warningLed = null;
        HideWarningPopup();
        _outcomeSignature = ComputeCircuitSignature();
        ShowOutcome();
    }

    private void ShowOutcome()
    {
        if (_currentView != PanelView.Outcome)
        {
            bool blown = _outcomeKind == OutcomeKind.Blown;
            Color risk = blown ? highRiskColor : mediumRiskColor;

            if (outcomeTitleLabel != null)
                outcomeTitleLabel.text = blown ? "LED burned out" : "LED stayed off";
            if (outcomeBodyLabel != null)
            {
                outcomeBodyLabel.text = blown
                    ? "The LED drew about " + FormatCurrent(_outcomeCurrent) +
                      ", above its " + FormatCurrent(_outcomeLimit) +
                      " safe limit, so it burned out. Add a 330 \u2126 resistor in series and replace the LED."
                    : "The LED was connected backwards, so current could not flow. Swap its two legs to let it light.";
            }
            if (outcomeOverlineLabel != null) outcomeOverlineLabel.color = risk;

            SetView(PanelView.Outcome);
            UpdateProgress("OUTCOME");
        }
    }

    // ------------------------------------------------------------------ evaluation

    private void Evaluate()
    {
        if (_completed) return;

        CircuitSolver solver = ResolveSolver();
        if (solver != null) solver.suppressLedBurnout = true;

        if (_showingOutcome)
        {
            bool stillShowing = _outcomeLed != null;
            if (stillShowing && _outcomeKind == OutcomeKind.StayedOff && !_outcomeLed.polarityReversed)
                stillShowing = false;
            if (stillShowing && ComputeCircuitSignature() != _outcomeSignature)
                stillShowing = false;

            if (stillShowing) return;

            _showingOutcome = false;
            _outcomeLed = null;
        }

        LEDComponent[] leds = FindObjectsByType<LEDComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        LEDComponent overcurrentLed = null;
        LEDComponent reversedLed = null;
        LEDComponent glowingLed = null;

        foreach (LEDComponent led in leds)
        {
            if (led == null || led.currentState == LEDComponent.LEDState.Blown) continue;

            if (led.overcurrentWarning)
            {
                if (overcurrentLed == null || led.overcurrentCurrent > overcurrentLed.overcurrentCurrent)
                    overcurrentLed = led;
            }
            else if (led.polarityReversed)
            {
                if (reversedLed == null) reversedLed = led;
            }

            if (led.currentState == LEDComponent.LEDState.Glowing && glowingLed == null)
                glowingLed = led;
        }

        if (overcurrentLed != null)
        {
            HandleDetectedWarning(WarningKind.Overcurrent, overcurrentLed);
            return;
        }
        if (reversedLed != null)
        {
            HandleDetectedWarning(WarningKind.Reversed, reversedLed);
            return;
        }

        // No active electrical warnings.
        _troubleshootingKind = WarningKind.None;
        _activeWarning = WarningKind.None;
        _warningLed = null;
        HideWarningPopup();

        if (glowingLed != null)
        {
            CompleteExperiment();
            return;
        }

        RefreshInstructions();
    }

    private void HandleDetectedWarning(WarningKind kind, LEDComponent led)
    {
        if (_troubleshootingKind == kind)
        {
            ShowTroubleshootTask(kind);
            return;
        }

        if (_troubleshootingKind != WarningKind.None)
            _troubleshootingKind = WarningKind.None;

        ShowWarning(kind, led);
    }

    private int ComputeCircuitSignature()
    {
        CircuitComponent[] comps = FindObjectsByType<CircuitComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        System.Array.Sort(comps, (a, b) => a.GetInstanceID().CompareTo(b.GetInstanceID()));

        unchecked
        {
            int hash = 17;
            foreach (CircuitComponent comp in comps)
            {
                if (comp == null) continue;

                int extra = 0;
                if (comp is LEDComponent led)
                {
                    extra = (int)led.currentState * 4;
                    if (led.polarityReversed) extra |= 1;
                    if (led.overcurrentWarning) extra |= 2;
                }
                else if (comp is BatteryComponent battery)
                {
                    extra = battery.isPowerOn ? 1 : 0;
                    extra ^= Mathf.RoundToInt(battery.batteryVoltage * 10f) << 2;
                }
                else if (comp is ResisterComponent resistor)
                {
                    extra = resistor.isOpen ? 1 : 0;
                    extra ^= Mathf.RoundToInt(resistor.resistance * 10f) << 2;
                }
                else if (comp is CapacitorComponent capacitor)
                {
                    extra = capacitor.isFailed ? 1 : 0;
                }

                hash = hash * 31 + comp.GetInstanceID();
                hash = hash * 31 + extra;
            }
            return hash;
        }
    }

    private void CompleteExperiment()
    {
        if (_completed) return;
        _completed = true;
        _showingOutcome = false;
        _activeWarning = WarningKind.None;
        _troubleshootingKind = WarningKind.None;

        HideWarningPopup();
        ClearGuidedHighlights();

        if (mainPanelRoot != null)
        {
            if (mainTransition != null) mainTransition.Hide();
            else mainPanelRoot.SetActive(false);
        }

        // Fixed in the middle of the view once: snap in front of the player,
        // then stop following so it stays put while they celebrate / look around.
        if (completionPanelRoot != null)
        {
            completionPanelRoot.SetActive(true);
            if (completionFollow != null)
            {
                completionFollow.SnapToPlayer();
                completionFollow.enabled = false;
            }
        }
        if (comingSoonLabel != null) comingSoonLabel.gameObject.SetActive(false);
        if (uiAudio != null && completeClip != null) uiAudio.PlayOneShot(completeClip);
    }

    // ------------------------------------------------------------------ navigation / completion actions

    private void OnBackClicked()
    {
        if (_leaving) return;
        _leaving = true;
        PlayClick();
        SceneNavigator.LoadLevelSelect();
    }

    private void OnDoItAgainClicked()
    {
        if (_leaving) return;
        _leaving = true;
        PlayClick();
        // Reload this experiment from scratch. SceneNavigator refuses to load the
        // active scene, so go through the shared loading overlay directly.
        LoadingOverlay.LoadScene(SceneNavigator.Level01Scene);
    }

    private void OnNextExperimentClicked()
    {
        if (comingSoonLabel != null)
        {
            comingSoonLabel.gameObject.SetActive(true);
            comingSoonLabel.text = "Experiment 02 is coming soon.";
        }
        if (uiAudio != null && lockedClip != null) uiAudio.PlayOneShot(lockedClip);
        else PlayClick();
    }

    private void OnMenuClicked()
    {
        if (_leaving) return;
        _leaving = true;
        PlayClick();
        SceneNavigator.LoadMainMenu();
    }

    private static string FormatCurrent(float amps)
    {
        return Mathf.RoundToInt(Mathf.Max(0f, amps) * 1000f) + " mA";
    }
}
