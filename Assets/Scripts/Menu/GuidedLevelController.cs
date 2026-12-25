using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Guided Learning - Experiment 01 ("Light the LED safely").
///
/// Panels:
///   Start panel      - follows the player, typewriter intro, Skip + Start buttons.
///   Task panel       - fixed beside the breadboard; shows only the current task
///                      with a typewriter reveal; footer keeps the Instructions
///                      toggle and Back to Experiments buttons.
///   Assistant panel   - small follow panel on the player's lower right that
///                      speaks up when the player does something other than the
///                      task (wrong part, extra part) and celebrates progress.
///   Warning / Outcome - views inside the task panel with smooth crossfades.
///   Completion panel  - fixed in front of the player once; Do It Again reloads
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
        "Welcome to Experiment 01. In this lab you will build a real circuit: a 5 V battery, a 330 \u2126 resistor, an LED and two jumper wires. " +
        "Watch this panel for your current task. If you pick something the circuit does not need, your lab assistant will let you know.";

    [Header("Task Panel")]
    [SerializeField] private GameObject mainPanelRoot;
    [SerializeField] private UIPanelTransition mainTransition;
    [SerializeField] private GameObject instructionsView;
    [SerializeField] private GameObject instructionsContent;
    [SerializeField] private GameObject instructionsHiddenNote;
    [SerializeField] private Button toggleInstructionsButton;
    [SerializeField] private TextMeshProUGUI toggleInstructionsLabel;
    [SerializeField] private TextMeshProUGUI taskInstructionLabel;
    [SerializeField] private TypewriterEffect taskTypewriter;
    [SerializeField] private TextMeshProUGUI stepProgressLabel;

    [Header("Navigation")]
    [SerializeField] private Button backToGalleryButton;

    [Header("Warning")]
    [SerializeField] private GameObject warningView;
    [SerializeField] private TextMeshProUGUI warningSeverityLabel;
    [SerializeField] private TextMeshProUGUI warningTitleLabel;
    [SerializeField] private TextMeshProUGUI warningBodyLabel;
    [SerializeField] private Button troubleshootButton;
    [SerializeField] private TextMeshProUGUI troubleshootLabel;
    [SerializeField] private Button runAnywayButton;
    [SerializeField] private GameObject warningHintsPanel;
    [SerializeField] private TextMeshProUGUI warningHintsLabel;

    [Header("Outcome")]
    [SerializeField] private GameObject outcomeView;
    [SerializeField] private TextMeshProUGUI outcomeOverlineLabel;
    [SerializeField] private TextMeshProUGUI outcomeTitleLabel;
    [SerializeField] private TextMeshProUGUI outcomeBodyLabel;

    [Header("Assistant Panel")]
    [Tooltip("Canvas of the assistant panel; kept active with alpha 0 when hidden.")]
    [SerializeField] private GameObject assistantPanelRoot;
    [SerializeField] private UIPanelTransition assistantTransition;
    [SerializeField] private TextMeshProUGUI assistantTextLabel;
    [SerializeField] private TypewriterEffect assistantTypewriter;
    [SerializeField] private float assistantPositiveSeconds = 4f;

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

    [Header("Status")]
    [SerializeField] private float statusCheckInterval = 0.2f;
    [SerializeField] private Color mediumRiskColor = new Color(1f, 0.76f, 0.42f, 1f);
    [SerializeField] private Color highRiskColor = new Color(1f, 0.52f, 0.47f, 1f);

    [Header("Audio")]
    [SerializeField] private AudioSource uiAudio;
    [SerializeField] private AudioClip clickClip;
    [SerializeField] private AudioClip completeClip;
    [SerializeField] private AudioClip lockedClip;

    private enum PanelView { Instructions, Warning, Outcome }
    private enum WarningKind { None, Reversed, Overcurrent }
    private enum OutcomeKind { StayedOff, Blown }

    private readonly GuidedInstructionEngine _engine = new GuidedInstructionEngine();
    private CircuitSolver _solver;
    private bool _started;
    private bool _instructionsVisible = true;
    private PanelView _currentView = (PanelView)(-1);
    private CanvasGroup _instructionsGroup;
    private CanvasGroup _warningGroup;
    private CanvasGroup _outcomeGroup;
    private Coroutine _viewFade;
    private string _lastTaskText;

    private WarningKind _activeWarning = WarningKind.None;
    private LEDComponent _warningLed;
    private bool _hintsVisible;

    private bool _showingOutcome;
    private OutcomeKind _outcomeKind;
    private LEDComponent _outcomeLed;
    private float _outcomeCurrent;
    private float _outcomeLimit;
    private int _outcomeSignature;

    private bool _completed;
    private bool _leaving;
    private float _timer;

    // Assistant state.
    private string _assistantActiveText;
    private bool _assistantIsPositive;
    private float _assistantHideAt;
    private string _lastPositiveText;

    // Gating state.
    private readonly System.Collections.Generic.List<Behaviour> _gatedLocomotion =
        new System.Collections.Generic.List<Behaviour>();

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        ResolveSolver();
        if (_solver != null) _solver.suppressLedBurnout = true;

        if (instructionsView != null) _instructionsGroup = EnsureGroup(instructionsView);
        if (warningView != null) _warningGroup = EnsureGroup(warningView);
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
        if (warningHintsPanel != null) warningHintsPanel.SetActive(false);

        // Gated until Start: everything except the Start panel itself.
        CollectGatedLocomotion();
        ApplyPreStartGating();

        if (mainPanelRoot != null) mainPanelRoot.SetActive(false);
        if (completionPanelRoot != null) completionPanelRoot.SetActive(false);
        if (startPanelRoot != null) startPanelRoot.SetActive(true);
        if (startFollow != null) startFollow.SnapToPlayer();
        if (startTransition != null) startTransition.ShowInstant();

        ApplyHintsVisibility();
        ApplyInstructionsState();
        SetView(PanelView.Instructions, instant: true);
        HideAssistant(instant: true);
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
        if (startButton != null) startButton.onClick.RemoveListener(OnStartClicked);
        if (skipButton != null) skipButton.onClick.RemoveListener(OnSkipIntroClicked);
        if (toggleInstructionsButton != null) toggleInstructionsButton.onClick.RemoveListener(ToggleInstructions);
        if (backToGalleryButton != null) backToGalleryButton.onClick.RemoveListener(OnBackClicked);
        if (troubleshootButton != null) troubleshootButton.onClick.RemoveListener(OnTroubleshootClicked);
        if (runAnywayButton != null) runAnywayButton.onClick.RemoveListener(OnRunAnywayClicked);
        if (doItAgainButton != null) doItAgainButton.onClick.RemoveListener(OnDoItAgainClicked);
        if (nextExperimentButton != null) nextExperimentButton.onClick.RemoveListener(OnNextExperimentClicked);
        if (menuButton != null) menuButton.onClick.RemoveListener(OnMenuClicked);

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
        if (_timer >= Mathf.Max(0.05f, statusCheckInterval))
        {
            _timer = 0f;
            Evaluate();
        }

        UpdateAssistantAutoHide();
    }

    private CircuitSolver ResolveSolver()
    {
        if (_solver == null) _solver = FindAnyObjectByType<CircuitSolver>();
        return _solver;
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
        _hintsVisible = false;
        ApplyHintsVisibility();

        GuidedInstruction snapshot = _engine.Evaluate();
        ApplyInstruction(snapshot);
        UpdateAssistant(snapshot);

        SetView(PanelView.Instructions);
        ApplyInstructionsState();
    }

    private void ApplyInstruction(GuidedInstruction snapshot)
    {
        if (snapshot == null) return;

        if (taskInstructionLabel != null && taskInstructionLabel.text != snapshot.Instruction)
        {
            // Only the task, revealed with the typewriter.
            _lastTaskText = snapshot.Instruction;
            if (taskTypewriter != null) taskTypewriter.Play(snapshot.Instruction);
            else taskInstructionLabel.text = snapshot.Instruction;
        }

        int stepCount = GuidedInstructionEngine.StepCount;
        int activeIndex = Mathf.Clamp(snapshot.StepIndex, 0, stepCount - 1);
        if (stepProgressLabel != null)
        {
            string progress = "STEP " + (activeIndex + 1) + " OF " + stepCount;
            if (stepProgressLabel.text != progress) stepProgressLabel.text = progress;
        }
    }

    // ------------------------------------------------------------------ view switching (smooth)

    private void SetView(PanelView view, bool instant = false)
    {
        if (_currentView == view && !instant) return;
        _currentView = view;

        bool showInstructions = view == PanelView.Instructions;
        bool showWarning = view == PanelView.Warning;
        bool showOutcome = view == PanelView.Outcome;

        if (instant)
        {
            if (instructionsView != null) instructionsView.SetActive(showInstructions);
            if (warningView != null) warningView.SetActive(showWarning);
            if (outcomeView != null) outcomeView.SetActive(showOutcome);
            if (toggleInstructionsButton != null)
                toggleInstructionsButton.gameObject.SetActive(showInstructions);
            SetGroupAlpha(_instructionsGroup, showInstructions ? 1f : 0f);
            SetGroupAlpha(_warningGroup, showWarning ? 1f : 0f);
            SetGroupAlpha(_outcomeGroup, showOutcome ? 1f : 0f);
            return;
        }

        // Soft crossfade between views: no hard cuts.
        if (_viewFade != null) StopCoroutine(_viewFade);
        _viewFade = StartCoroutine(FadeViews(showInstructions, showWarning, showOutcome));
    }

    private System.Collections.IEnumerator FadeViews(bool showInstructions, bool showWarning, bool showOutcome)
    {
        const float duration = 0.16f;

        if (instructionsView != null && instructionsView.activeSelf != showInstructions)
            instructionsView.SetActive(true);
        if (warningView != null && warningView.activeSelf != showWarning)
            warningView.SetActive(true);
        if (outcomeView != null && outcomeView.activeSelf != showOutcome)
            outcomeView.SetActive(true);

        float a = 0f;
        while (a < duration)
        {
            a += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(a / duration));
            SetGroupAlpha(_instructionsGroup, showInstructions ? k : 1f - k);
            SetGroupAlpha(_warningGroup, showWarning ? k : 1f - k);
            SetGroupAlpha(_outcomeGroup, showOutcome ? k : 1f - k);
            yield return null;
        }

        if (instructionsView != null) instructionsView.SetActive(showInstructions);
        if (warningView != null) warningView.SetActive(showWarning);
        if (outcomeView != null) outcomeView.SetActive(showOutcome);
        if (toggleInstructionsButton != null)
            toggleInstructionsButton.gameObject.SetActive(showInstructions);
        SetGroupAlpha(_instructionsGroup, showInstructions ? 1f : 0f);
        SetGroupAlpha(_warningGroup, showWarning ? 1f : 0f);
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

    // ------------------------------------------------------------------ assistant panel

    private void UpdateAssistant(GuidedInstruction snapshot)
    {
        if (snapshot == null || assistantTransition == null) return;

        string corrective = snapshot.AssistantCorrective ?? "";
        string hint = snapshot.AssistantHint ?? "";
        string positive = snapshot.AssistantPositive ?? "";

        string message = "";

        if (corrective.Length > 0)
        {
            message = corrective;
            if (hint.Length > 0) message += "\n" + hint;
            ShowAssistant(message, positive: false);
            return;
        }

        if (positive.Length > 0)
        {
            message = positive;
            if (hint.Length > 0) message += "\n" + hint;
            // Positive notes show once per distinct message, then auto-hide.
            if (message != _lastPositiveText)
            {
                _lastPositiveText = message;
                ShowAssistant(message, positive: true);
            }
            return;
        }

        HideAssistant();
    }

    private void ShowAssistant(string message, bool positive)
    {
        if (assistantPanelRoot != null && !assistantPanelRoot.activeSelf)
        {
            assistantPanelRoot.SetActive(true);
            if (assistantTransition != null) assistantTransition.ShowInstant();
        }

        if (_assistantActiveText != message)
        {
            _assistantActiveText = message;
            if (assistantTypewriter != null) assistantTypewriter.Play(message);
            else if (assistantTextLabel != null) assistantTextLabel.text = message;

            if (positive) _assistantHideAt = Time.unscaledTime + assistantPositiveSeconds;
            else _assistantHideAt = -1f;
            _assistantIsPositive = positive;
        }
        else if (positive)
        {
            // Same message still valid: keep its countdown alive.
            _assistantHideAt = Mathf.Max(_assistantHideAt, Time.unscaledTime + 1f);
        }

        if (assistantTransition != null && !assistantTransition.IsShown) assistantTransition.Show();
    }

    private void HideAssistant(bool instant = false)
    {
        _assistantActiveText = null;
        _lastPositiveText = null;
        _assistantHideAt = -1f;

        if (assistantTransition == null) return;
        if (instant) assistantTransition.HideInstant();
        else assistantTransition.Hide();
    }

    private void UpdateAssistantAutoHide()
    {
        if (_assistantHideAt > 0f && Time.unscaledTime >= _assistantHideAt)
        {
            _assistantHideAt = -1f;
            HideAssistant();
        }
    }

    // ------------------------------------------------------------------ warnings

    private void OnTroubleshootClicked()
    {
        if (_currentView != PanelView.Warning || _activeWarning == WarningKind.None) return;
        PlayClick();
        _hintsVisible = !_hintsVisible;
        ApplyHintsVisibility();
    }

    private void ApplyHintsVisibility()
    {
        if (warningHintsPanel != null) warningHintsPanel.SetActive(_hintsVisible);
        if (troubleshootLabel != null)
            troubleshootLabel.text = _hintsVisible ? "Hide Hints" : "Troubleshoot";
    }

    private void ShowWarning(WarningKind kind, LEDComponent led)
    {
        bool changed = _currentView != PanelView.Warning || _activeWarning != kind || _warningLed != led;
        if (changed)
        {
            _activeWarning = kind;
            _warningLed = led;
            _hintsVisible = false;
            ApplyHintsVisibility();

            bool high = kind == WarningKind.Overcurrent;
            Color risk = high ? highRiskColor : mediumRiskColor;

            if (warningSeverityLabel != null)
            {
                warningSeverityLabel.text = high ? "HIGH RISK" : "MEDIUM RISK";
                warningSeverityLabel.color = risk;
            }
            if (warningTitleLabel != null)
                warningTitleLabel.text = high ? "LED will burn out" : "LED is reversed";
            if (warningHintsLabel != null)
            {
                warningHintsLabel.text = high
                    ? "- Add a resistor in series with the LED.\n- Use 330 \u2126 with the 5 V battery (about 9 mA).\n- Never connect the LED straight across the battery."
                    : "- Swap the LED's two legs.\n- Anode (longer leg): toward the resistor and battery +.\n- Cathode (shorter leg, flat side): toward battery -.";
            }
            SetView(PanelView.Warning);
        }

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
    }

    private void OnRunAnywayClicked()
    {
        if (_currentView != PanelView.Warning || _activeWarning == WarningKind.None) return;
        PlayClick();

        LEDComponent led = _warningLed;
        if (_activeWarning == WarningKind.Reversed)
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
        _warningLed = null;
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
            ShowWarning(WarningKind.Overcurrent, overcurrentLed);
            return;
        }
        if (reversedLed != null)
        {
            ShowWarning(WarningKind.Reversed, reversedLed);
            return;
        }
        if (glowingLed != null)
        {
            CompleteExperiment();
            return;
        }

        RefreshInstructions();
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

        HideAssistant(instant: true);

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
