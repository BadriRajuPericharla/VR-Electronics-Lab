using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Guided Learning - Experiment 01 ("Light the LED safely").
/// Drives the world-placed instruction panel beside the breadboard:
/// live step-by-step guidance, instructions toggle, pre-failure warnings
/// (reversed LED / over-current), Troubleshoot hints, Run Anyway outcomes,
/// and the completion panel.
/// </summary>
public class GuidedLevelController : MonoBehaviour
{
    [Header("Start")]
    [SerializeField] private GameObject startPanelRoot;
    [SerializeField] private UIFollowPlayer startFollow;
    [SerializeField] private Button startButton;
    [SerializeField] private HubShortcutController hubShortcut;
    [SerializeField] private ShopInputHandler shopInputHandler;

    [Header("Instructions")]
    [SerializeField] private GameObject instructionsView;
    [SerializeField] private GameObject instructionsContent;
    [SerializeField] private GameObject instructionsHiddenNote;
    [SerializeField] private Button toggleInstructionsButton;
    [SerializeField] private TextMeshProUGUI toggleInstructionsLabel;
    [SerializeField] private TextMeshProUGUI taskInstructionLabel;
    [SerializeField] private TextMeshProUGUI taskDetailLabel;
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

    [Header("Panel")]
    [SerializeField] private GameObject mainPanelRoot;

    [Header("Completion")]
    [SerializeField] private GameObject completionPanelRoot;
    [SerializeField] private UIFollowPlayer completionFollow;
    [SerializeField] private Button nextExperimentButton;
    [SerializeField] private Button menuButton;
    [SerializeField] private TextMeshProUGUI comingSoonLabel;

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

    private void Awake()
    {
        ResolveSolver();
        if (_solver != null) _solver.suppressLedBurnout = true;

        if (startButton != null)
            startButton.onClick.AddListener(OnStartClicked);
        if (toggleInstructionsButton != null)
            toggleInstructionsButton.onClick.AddListener(ToggleInstructions);
        if (backToGalleryButton != null)
            backToGalleryButton.onClick.AddListener(OnBackClicked);
        if (troubleshootButton != null)
            troubleshootButton.onClick.AddListener(OnTroubleshootClicked);
        if (runAnywayButton != null)
            runAnywayButton.onClick.AddListener(OnRunAnywayClicked);
        if (nextExperimentButton != null)
            nextExperimentButton.onClick.AddListener(OnNextExperimentClicked);
        if (menuButton != null)
            menuButton.onClick.AddListener(OnMenuClicked);

        if (completionPanelRoot != null) completionPanelRoot.SetActive(false);
        if (comingSoonLabel != null) comingSoonLabel.gameObject.SetActive(false);
        if (warningHintsPanel != null) warningHintsPanel.SetActive(false);

        // Until Start is pressed, the experiment is gated: no shop, no menu shortcut,
        // no instruction panel and no circuit evaluation.
        if (mainPanelRoot != null) mainPanelRoot.SetActive(false);
        if (startPanelRoot != null) startPanelRoot.SetActive(true);
        if (startFollow != null) startFollow.SnapToPlayer();
        if (hubShortcut != null) hubShortcut.enabled = false;
        if (shopInputHandler != null) shopInputHandler.enabled = false;

        ApplyHintsVisibility();
        ApplyInstructionsState();
        SetView(PanelView.Instructions);
    }

    private void OnDestroy()
    {
        if (startButton != null)
            startButton.onClick.RemoveListener(OnStartClicked);
        if (toggleInstructionsButton != null)
            toggleInstructionsButton.onClick.RemoveListener(ToggleInstructions);
        if (backToGalleryButton != null)
            backToGalleryButton.onClick.RemoveListener(OnBackClicked);
        if (troubleshootButton != null)
            troubleshootButton.onClick.RemoveListener(OnTroubleshootClicked);
        if (runAnywayButton != null)
            runAnywayButton.onClick.RemoveListener(OnRunAnywayClicked);
        if (nextExperimentButton != null)
            nextExperimentButton.onClick.RemoveListener(OnNextExperimentClicked);
        if (menuButton != null)
            menuButton.onClick.RemoveListener(OnMenuClicked);

        if (_solver != null) _solver.suppressLedBurnout = false;
    }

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
    }

    private void OnStartClicked()
    {
        if (_started) return;
        _started = true;
        PlayClick();

        if (startPanelRoot != null) startPanelRoot.SetActive(false);
        if (mainPanelRoot != null) mainPanelRoot.SetActive(true);
        if (hubShortcut != null) hubShortcut.enabled = true;
        if (shopInputHandler != null) shopInputHandler.enabled = true;

        _timer = 0f;
        RefreshInstructions();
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

    // ------------------------------------------------------------------ instructions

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

        SetView(PanelView.Instructions);
        ApplyInstructionsState();
    }

    private void ApplyInstruction(GuidedInstruction snapshot)
    {
        if (snapshot == null) return;

        if (taskInstructionLabel != null && taskInstructionLabel.text != snapshot.Instruction)
            taskInstructionLabel.text = snapshot.Instruction;
        if (taskDetailLabel != null && taskDetailLabel.text != snapshot.Detail)
            taskDetailLabel.text = snapshot.Detail;

        int stepCount = GuidedInstructionEngine.StepCount;
        int activeIndex = Mathf.Clamp(snapshot.StepIndex, 0, stepCount - 1);
        if (stepProgressLabel != null)
        {
            string progress = "STEP " + (activeIndex + 1) + " OF " + stepCount;
            if (stepProgressLabel.text != progress) stepProgressLabel.text = progress;
        }
    }

    private void SetView(PanelView view)
    {
        if (_currentView == view) return;
        _currentView = view;

        if (instructionsView != null) instructionsView.SetActive(view == PanelView.Instructions);
        if (warningView != null) warningView.SetActive(view == PanelView.Warning);
        if (outcomeView != null) outcomeView.SetActive(view == PanelView.Outcome);
        if (toggleInstructionsButton != null)
            toggleInstructionsButton.gameObject.SetActive(view == PanelView.Instructions);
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
                    ? "- Add a resistor in series with the LED.\n- Use 330 Ω with the 5 V battery (about 9 mA).\n- Never connect the LED straight across the battery."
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
                      " safe limit, so it burned out. Add a 330 Ω resistor in series and replace the LED."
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

        if (mainPanelRoot != null) mainPanelRoot.SetActive(false);
        if (completionPanelRoot != null) completionPanelRoot.SetActive(true);
        if (completionFollow != null) completionFollow.SnapToPlayer();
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
