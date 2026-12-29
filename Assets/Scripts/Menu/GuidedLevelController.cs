using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Guided Learning - Experiment 01 ("Light the LED safely").
///
/// Panels (all fixed in the world, none follows the player; each only turns in yaw
/// to face the player via WorldBillboard):
///   Start panel      - fixed on the player's left, shows the target circuit with values
///                      and terminals; Start opens the experiment and the panel then
///                      enlarges and slides backward as a fixed circuit reference.
///   Task / Assistant - same fixed left spot: live situation-aware text, typewriter
///                      reveal, step progress, shop button highlights and guided shop order.
///   Warning popup    - separate fixed alarm panel high in front with a risk-coloured
///                      triangle; Troubleshoot shows fix steps in the task/assistant
///                      panel, Run Anyway shows the outcome.
///   Outcome view     - inside the task panel after Run Anyway.
///   Completion panel - appears at the fixed left spot on success; Do It Again reloads
///                      the experiment, Next Experiment (coming soon) and Menu.
///
/// Before Start everything is gated: shop, menu shortcut, locomotion and the
/// circuit evaluation are all off.
/// </summary>
public class GuidedLevelController : MonoBehaviour
{
    [Header("Start")]
    [SerializeField] private GameObject startPanelRoot;
    [SerializeField] private Button startButton;
    [SerializeField] private TextMeshProUGUI introLabel;
    [SerializeField] private TypewriterEffect introTypewriter;
    [SerializeField] private UIPanelTransition startTransition;
    [SerializeField] private Transform startPanelCanvas;
    [SerializeField] private Transform startReferenceAnchor;
    [SerializeField] private GameObject startContentView;
    [SerializeField] private GameObject startWhiteboardView;
    [SerializeField] private GuidedDiagramHints diagramHints;
    [SerializeField] private float startPanelReferenceScale = 1.60f;
    [SerializeField] private float startPanelMoveDuration = 1.2f;
    [SerializeField] private string introText = "Build a series circuit with a 5 V battery, a 330 \u03a9 resistor, an LED and two jumper wires.";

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
    [SerializeField] private UIPanelTransition warningTransition;
    [SerializeField] private TextMeshProUGUI warningSeverityLabel;
    [SerializeField] private TextMeshProUGUI warningTitleLabel;
    [SerializeField] private TextMeshProUGUI warningBodyLabel;
    [SerializeField] private Graphic warningBadge;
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
    [SerializeField] private Color highlightColor = new Color(1f, 0.80f, 0.30f, 1f);

    [Header("Audio")]
    [SerializeField] private AudioSource uiAudio;
    [SerializeField] private AudioClip clickClip;
    [SerializeField] private AudioClip completeClip;
    [SerializeField] private AudioClip lockedClip;

    [Header("Speech Narration")]
    [SerializeField] private GuidedSpeechNarrator speechNarrator;

    [Header("Panel Positioning (player side)")]
    [SerializeField] private float assistantSideForward = 1.55f;
    [SerializeField] private float assistantSideRight = -1.20f;
    [SerializeField] private float assistantSideUp = -0.05f;
    [SerializeField] private float shopSideForward = 1.50f;
    [SerializeField] private float shopSideRight = 1.40f;
    [SerializeField] private float shopSideUp = -0.05f;
    [SerializeField] private float warningFrontForward = 1.60f;
    [SerializeField] private float warningFrontUp = 0.22f;
    [SerializeField] private float panelSlideDuration = 0.55f;

    private enum PanelView { Instructions, Outcome }
    private enum WarningKind { None, Reversed, Overcurrent, ResistorOverload, CapacitorOvervoltage, CapacitorOvercurrent, ShortCircuit }
    private enum OutcomeKind { StayedOff, Blown, ResistorBurned, CapacitorBurst, ShortCircuit }

    private readonly GuidedInstructionEngine _engine = new GuidedInstructionEngine();
    private CircuitSolver _solver;
    private ShopUI _shopUiCache;
    private PanelSideFollower _assistantFollower;
    private PanelSideFollower _shopFollower;
    private PanelSideFollower _warningFollower;
    private int _lastStepIndex = -1;
    private bool _shopWasOpen;
    private bool _started;
    private bool _startMoveDone;
    private float _startRequestedAt = -1f;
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

        // Older saved Level01 scenes can miss the reference anchor / canvas refs after
        // builder updates. Resolve them by name so Start never leaves its panel covering
        // the task panel.
        ResolveStartReferences();

        _shopUiCache = shopUI != null ? shopUI : FindAnyObjectByType<ShopUI>();
        if (_shopUiCache != null) _shopUiCache.StateChanged += OnShopStateChanged;

        SetupPanelFollowers();

        if (instructionsView != null) _instructionsGroup = EnsureGroup(instructionsView);
        if (outcomeView != null) _outcomeGroup = EnsureGroup(outcomeView);

        if (startButton != null) startButton.onClick.AddListener(OnStartClicked);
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
        if (startContentView != null) startContentView.SetActive(true);
        if (startWhiteboardView != null) startWhiteboardView.SetActive(false);
        if (diagramHints != null) diagramHints.Apply(GuidedDiagramHint.None);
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
        if (toggleInstructionsButton != null) toggleInstructionsButton.onClick.RemoveListener(ToggleInstructions);
        if (backToGalleryButton != null) backToGalleryButton.onClick.RemoveListener(OnBackClicked);
        if (troubleshootButton != null) troubleshootButton.onClick.RemoveListener(OnTroubleshootClicked);
        if (runAnywayButton != null) runAnywayButton.onClick.RemoveListener(OnRunAnywayClicked);
        if (doItAgainButton != null) doItAgainButton.onClick.RemoveListener(OnDoItAgainClicked);
        if (nextExperimentButton != null) nextExperimentButton.onClick.RemoveListener(OnNextExperimentClicked);
        if (menuButton != null) menuButton.onClick.RemoveListener(OnMenuClicked);

        ClearGuidedHighlights();
        if (speechNarrator != null) speechNarrator.Stop();
        if (_solver != null) _solver.suppressLedBurnout = false;
    }

    private static CanvasGroup EnsureGroup(GameObject go)
    {
        CanvasGroup group = go.GetComponent<CanvasGroup>();
        if (group == null) group = go.AddComponent<CanvasGroup>();
        return group;
    }

    private void ResolveStartReferences()
    {
        if (startPanelRoot == null)
        {
            GameObject rootGo = GameObject.Find("Guided Start Canvas Anchor");
            if (rootGo != null) startPanelRoot = rootGo;
        }

        if (startPanelCanvas == null)
        {
            if (startTransition != null) startPanelCanvas = startTransition.transform;
            else if (startPanelRoot != null)
            {
                Canvas canvas = startPanelRoot.GetComponentInChildren<Canvas>(true);
                if (canvas != null) startPanelCanvas = canvas.transform;
            }
        }

        if (startReferenceAnchor == null)
        {
            GameObject referenceGo = GameObject.Find("Guided Reference Anchor");
            if (referenceGo != null) startReferenceAnchor = referenceGo.transform;
        }

        if (startContentView == null && startPanelRoot != null)
        {
            Transform startView = FindDeepChild(startPanelRoot.transform, "Start View");
            if (startView != null) startContentView = startView.gameObject;
        }

        if (startWhiteboardView == null && startPanelRoot != null)
        {
            Transform boardView = FindDeepChild(startPanelRoot.transform, "Whiteboard View");
            if (boardView != null) startWhiteboardView = boardView.gameObject;
        }

        if (diagramHints == null && startWhiteboardView != null)
            diagramHints = startWhiteboardView.GetComponentInChildren<GuidedDiagramHints>(true);
    }

    private GuidedSpeechNarrator ResolveSpeechNarrator()
    {
        if (speechNarrator == null)
        {
            speechNarrator = GetComponent<GuidedSpeechNarrator>();
            if (speechNarrator == null) speechNarrator = gameObject.AddComponent<GuidedSpeechNarrator>();
        }
        return speechNarrator;
    }

    private static Transform FindDeepChild(Transform parent, string childName)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child != null && child.name == childName) return child;
        }
        return null;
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

    private void OnStartClicked()
    {
        if (_started) return;
        _started = true;
        _startRequestedAt = Time.unscaledTime;
        PlayClick();

        if (introTypewriter != null) introTypewriter.Skip();

        // The Start panel becomes the clean whiteboard reference: clear the simple start
        // content, show only the schematic diagram, then enlarge and glide backward to
        // the fixed spot behind the breadboard (clear of the task panel and the parts).
        if (startButton != null) startButton.gameObject.SetActive(false);
        if (startContentView != null) startContentView.SetActive(false);
        if (startWhiteboardView != null) startWhiteboardView.SetActive(true);

        bool movingPanel = startPanelRoot != null && startReferenceAnchor != null && startPanelCanvas != null;
        if (movingPanel)
        {
            _startMoveDone = false;
            StartCoroutine(MoveStartPanelToReference());
        }
        else
        {
            // No reference spot (for example a stale scene): never leave the Start panel
            // sitting over the task panel. Hide it so the experiment UI is visible.
            if (startTransition != null) startTransition.Hide();
            else if (startPanelRoot != null) startPanelRoot.SetActive(false);
            ShowMainPanelAfterStart();
        }

        // Let the player look around and use the shop straight away while the whiteboard glides back.
        ApplyPostStartGating();
    }

    private void ShowMainPanelAfterStart()
    {
        if (_startMoveDone) return;
        _startMoveDone = true;
        if (mainPanelRoot != null) mainPanelRoot.SetActive(true);
        if (mainTransition != null) mainTransition.Show();
        _timer = 0f;
        _evaluateRequested = true;
        RefreshInstructions();
    }

    private System.Collections.IEnumerator MoveStartPanelToReference()
    {
        Transform anchor = startPanelRoot != null ? startPanelRoot.transform : null;
        if (anchor == null || startReferenceAnchor == null || startPanelCanvas == null) yield break;

        Vector3 fromPos = anchor.position;
        Vector3 toPos = startReferenceAnchor.position;
        Vector3 baseScale = startPanelCanvas.localScale;
        float targetScale = Mathf.Max(1f, startPanelReferenceScale);
        float duration = Mathf.Max(0.01f, startPanelMoveDuration);
        float t = 0f;

        try
        {
            // WorldBillboard on the anchor keeps turning the panel toward the player in
            // LateUpdate, so this only animates the fixed position and the panel size.
            while (t < duration)
            {
                if (startPanelRoot == null || !startPanelRoot.activeInHierarchy) break;

                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
                anchor.position = Vector3.Lerp(fromPos, toPos, k);
                startPanelCanvas.localScale = baseScale * Mathf.Lerp(1f, targetScale, k);
                yield return null;
            }

            if (anchor != null) anchor.position = toPos;
            if (startPanelCanvas != null) startPanelCanvas.localScale = baseScale * targetScale;
        }
        finally
        {
            // Reveal the assistant panel once the whiteboard has settled at the back.
            // The finally block guarantees the panel still appears when the glide is
            // interrupted for any reason, so the experiment can never get stuck on
            // the start panel.
            ShowMainPanelAfterStart();
        }
    }

    // ------------------------------------------------------------------ update loop

    private void Update()
    {
        // Keyboard fallback so the experiment can also be started from the editor or a
        // keyboard-connected PC build without a pointer ray click.
        if (!_started)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                OnStartClicked();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape) && !_leaving)
        {
            OnBackClicked();
            return;
        }

        if (!_startMoveDone)
        {
            // Safety net: the assistant panel must never stay hidden if the glide-back
            // coroutine did not complete on its own.
            if (Time.unscaledTime - _startRequestedAt < Mathf.Max(0.15f, startPanelMoveDuration) + 1.0f)
                return;
            ShowMainPanelAfterStart();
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

        // When the shop opens, slide it to the player's right side.
        bool open = _shopUiCache != null && _shopUiCache.IsOpen;
        if (open && !_shopWasOpen && _shopFollower != null)
            _shopFollower.MoveToPlayerSide();
        _shopWasOpen = open;
    }

    private void SetupPanelFollowers()
    {
        if (mainPanelRoot != null)
        {
            _assistantFollower = mainPanelRoot.GetComponent<PanelSideFollower>();
            if (_assistantFollower == null) _assistantFollower = mainPanelRoot.AddComponent<PanelSideFollower>();
            _assistantFollower.Configure(null, assistantSideForward, assistantSideRight, assistantSideUp, panelSlideDuration);
        }

        Transform shopAnchor = FindShopAnchor();
        if (shopAnchor != null)
        {
            _shopFollower = shopAnchor.GetComponent<PanelSideFollower>();
            if (_shopFollower == null) _shopFollower = shopAnchor.gameObject.AddComponent<PanelSideFollower>();
            _shopFollower.Configure(null, shopSideForward, shopSideRight, shopSideUp, panelSlideDuration);
        }

        if (warningPanelRoot != null)
        {
            _warningFollower = warningPanelRoot.GetComponent<PanelSideFollower>();
            if (_warningFollower == null) _warningFollower = warningPanelRoot.AddComponent<PanelSideFollower>();
            _warningFollower.Configure(null, warningFrontForward, 0f, warningFrontUp, panelSlideDuration);
        }
    }

    private Transform FindShopAnchor()
    {
        // Walk up from the shop UI until the anchor that carries the WorldBillboard.
        if (_shopUiCache != null)
        {
            Transform t = _shopUiCache.transform;
            while (t != null)
            {
                if (t.GetComponent<WorldBillboard>() != null) return t;
                t = t.parent;
            }
        }

        GameObject anchorGo = GameObject.Find("Shop Canvas Anchor");
        return anchorGo != null ? anchorGo.transform : null;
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

        if (!_instructionsVisible)
        {
            if (speechNarrator != null) speechNarrator.Stop();
        }
        else
        {
            GuidedSpeechNarrator narrator = ResolveSpeechNarrator();
            if (narrator != null) narrator.Speak(_lastTaskText, _lastDetailText);
        }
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

        // Whenever the step changes, glide the assistant panel to the player's left side.
        if (activeIndex != _lastStepIndex)
        {
            _lastStepIndex = activeIndex;
            if (_assistantFollower != null) _assistantFollower.MoveToPlayerSide();
        }

        ApplyShopGuidance(snapshot);
        if (diagramHints != null) diagramHints.Apply(snapshot.DiagramHint);
    }

    private void ApplyTaskText(string main, string detail)
    {
        main = main ?? "";
        detail = detail ?? "";
        bool changed = false;

        if (taskInstructionLabel != null && main != _lastTaskText)
        {
            _lastTaskText = main;
            if (taskTypewriter != null) taskTypewriter.Play(main);
            else taskInstructionLabel.text = main;
            changed = true;
        }

        if (taskDetailLabel != null && detail != _lastDetailText)
        {
            _lastDetailText = detail;
            if (taskDetailTypewriter != null) taskDetailTypewriter.Play(detail);
            else taskDetailLabel.text = detail;
            changed = true;
        }

        if (changed && _instructionsVisible && !_completed && !_leaving)
        {
            GuidedSpeechNarrator narrator = ResolveSpeechNarrator();
            if (narrator != null) narrator.Speak(main, detail);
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
        if (diagramHints != null) diagramHints.Apply(GuidedDiagramHint.None);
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

        switch (kind)
        {
            case WarningKind.Reversed:
                ApplyTaskText(
                    "Pull the LED out.",
                    "Hold trigger 1.5 s. Turn it so the long leg shares the resistor strip. Push both legs back in.");
                break;

            case WarningKind.Overcurrent:
                ApplyTaskText(
                    "Lift the battery off.",
                    "Check wire, resistor, and LED order. Replace wrong resistor, then return battery.");
                break;

            case WarningKind.ResistorOverload:
                ApplyTaskText(
                    "Use a 330 ohm resistor.",
                    "Lift the battery off first, then swap the resistor in series with the LED.");
                break;

            case WarningKind.CapacitorOvervoltage:
            case WarningKind.CapacitorOvercurrent:
                ApplyTaskText(
                    "Take the capacitor out.",
                    "This experiment does not use a capacitor. Throw it in the red delete bin.");
                break;

            case WarningKind.ShortCircuit:
                ApplyTaskText(
                    "Remove the shortcut.",
                    "Never link battery plus straight to battery minus - put a part or resistor in the path.");
                break;
        }
        UpdateProgress("TROUBLESHOOTING");
        if (diagramHints != null) diagramHints.Apply(GuidedDiagramHint.None);
    }

    private void ShowWarning(WarningKind kind, LEDComponent led)
    {
        bool high = kind != WarningKind.Reversed;
        Color risk = high ? highRiskColor : mediumRiskColor;

        _activeWarning = kind;
        _warningLed = led;

        string title;
        string warningDetail;
        switch (kind)
        {
            case WarningKind.Overcurrent:
                title = "LED will burn out";
                warningDetail = FormatCurrent(led != null ? led.overcurrentCurrent : 0f) + " exceeds the " +
                                FormatCurrent(led != null ? led.maxSafeCurrent : 0.03f) +
                                " limit. Select Troubleshoot or Run Anyway.";
                break;

            case WarningKind.Reversed:
                title = "LED is reversed";
                warningDetail = "Current cannot flow backwards. Select Troubleshoot or Run Anyway.";
                break;

            case WarningKind.ResistorOverload:
            {
                ResisterComponent r = FindOverloadedResistor();
                title = "Resistor will burn out";
                warningDetail = r != null
                    ? r.power.ToString("0.00") + " W exceeds its " + r.powerRating.ToString("0.00") + " W limit. Select Troubleshoot or Run Anyway."
                    : "Too much power for this resistor. Select Troubleshoot or Run Anyway.";
                break;
            }

            case WarningKind.CapacitorOvervoltage:
            {
                CapacitorComponent cap = FindOvervoltageCapacitor();
                title = "Capacitor will burst";
                warningDetail = cap != null
                    ? cap.voltage.ToString("0") + " V is over its " + cap.ratedVoltage.ToString("0") + " V rating. Select Troubleshoot or Run Anyway."
                    : "The voltage is over the capacitor rating. Select Troubleshoot or Run Anyway.";
                break;
            }

            case WarningKind.CapacitorOvercurrent:
            {
                CapacitorComponent cap = FindOvercurrentCapacitor();
                title = "Capacitor will burst";
                warningDetail = cap != null
                    ? FormatCurrent(Mathf.Abs(cap.current)) + " exceeds the " + FormatCurrent(cap.MaxSafeCurrent) + " limit. Select Troubleshoot or Run Anyway."
                    : "Too much current for this capacitor. Select Troubleshoot or Run Anyway.";
                break;
            }

            case WarningKind.ShortCircuit:
                title = "Short circuit";
                warningDetail = "Battery plus is linked to minus with no load. Select Troubleshoot or Run Anyway.";
                break;

            default:
                title = "Warning";
                warningDetail = "Select Troubleshoot or Run Anyway.";
                break;
        }

        if (warningSeverityLabel != null)
        {
            warningSeverityLabel.text = high ? "HIGH RISK" : "MEDIUM RISK";
            warningSeverityLabel.color = risk;
        }
        if (warningTitleLabel != null)
            warningTitleLabel.text = title;
        if (warningBadge != null)
            warningBadge.color = risk;
        if (warningAccent != null) warningAccent.color = risk;

        if (warningBodyLabel != null && warningBodyLabel.text != warningDetail)
            warningBodyLabel.text = warningDetail;

        if (warningPanelRoot != null)
        {
            // The hide animation deactivates the canvas (child of the fixed anchor),
            // so the canvas itself must be re-activated before showing again.
            GameObject warningCanvas = warningTransition != null ? warningTransition.gameObject : warningPanelRoot;
            bool canvasActive = warningCanvas != null && warningCanvas.activeInHierarchy;

            if (!_warningPopupVisible || !canvasActive)
            {
                // Bring the warning right in front of the player (centred, above eye line).
                if (_warningFollower != null) _warningFollower.MoveToPlayerSide();
                warningPanelRoot.SetActive(true);
                if (warningTransition != null)
                {
                    if (warningCanvas != null && !warningCanvas.activeSelf) warningCanvas.SetActive(true);
                    warningTransition.HideInstant();
                    warningTransition.Show();
                }
                else if (warningCanvas != null)
                {
                    warningCanvas.SetActive(true);
                }
                _warningPopupVisible = true;
            }
            // Already visible: the anchor's WorldBillboard keeps it facing the player,
            // and the text/colour updates above are enough.
        }

        // Tell the player what to do on the single task / assistant panel.
        _instructionsVisible = true;
        ApplyInstructionsState();
        SetView(PanelView.Instructions);
        ApplyTaskText(title + ".", warningDetail);
        UpdateProgress("ATTENTION");
        if (diagramHints != null) diagramHints.Apply(GuidedDiagramHint.None);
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
        else if (kind == WarningKind.Overcurrent)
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
        else if (kind == WarningKind.ResistorOverload)
        {
            _outcomeKind = OutcomeKind.ResistorBurned;
            _outcomeLed = null;
        }
        else if (kind == WarningKind.CapacitorOvervoltage || kind == WarningKind.CapacitorOvercurrent)
        {
            _outcomeKind = OutcomeKind.CapacitorBurst;
            _outcomeLed = null;
        }
        else
        {
            _outcomeKind = OutcomeKind.ShortCircuit;
            _outcomeLed = null;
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
            if (diagramHints != null) diagramHints.Apply(GuidedDiagramHint.None);
            bool highRisk = _outcomeKind != OutcomeKind.StayedOff;
            Color risk = highRisk ? highRiskColor : mediumRiskColor;

            string outcomeTitle;
            string outcomeBody;
            switch (_outcomeKind)
            {
                case OutcomeKind.Blown:
                    outcomeTitle = "LED burned out.";
                    outcomeBody = "Too much current destroyed it. Replace it from the shop.";
                    break;
                case OutcomeKind.StayedOff:
                    outcomeTitle = "LED stayed off.";
                    outcomeBody = "The LED is backwards. Pull it out, turn the long leg to the resistor strip, push it back in.";
                    break;
                case OutcomeKind.ResistorBurned:
                    outcomeTitle = "Resistor burned out.";
                    outcomeBody = "Too much power for it. Fit a 330 ohm resistor instead.";
                    break;
                case OutcomeKind.CapacitorBurst:
                    outcomeTitle = "Capacitor burst.";
                    outcomeBody = "It cannot take that voltage or current. Throw it in the red delete bin.";
                    break;
                default:
                    outcomeTitle = "Short circuit.";
                    outcomeBody = "Battery plus went straight to minus with no load.";
                    break;
            }

            if (outcomeTitleLabel != null) outcomeTitleLabel.text = outcomeTitle;
            if (outcomeBodyLabel != null) outcomeBodyLabel.text = outcomeBody;
            if (outcomeOverlineLabel != null) outcomeOverlineLabel.color = risk;

            SetView(PanelView.Outcome);
            UpdateProgress("OUTCOME");

            GuidedSpeechNarrator narrator = ResolveSpeechNarrator();
            if (narrator != null) narrator.Speak(outcomeTitle, outcomeBody);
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
            bool stillShowing = true;
            if (_outcomeLed != null && _outcomeKind == OutcomeKind.StayedOff && !_outcomeLed.polarityReversed)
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

        // Hazards from the other parts in the lab.
        if (DetectShortCircuit())
        {
            HandleDetectedWarning(WarningKind.ShortCircuit, null);
            return;
        }
        if (FindOverloadedResistor() != null)
        {
            HandleDetectedWarning(WarningKind.ResistorOverload, null);
            return;
        }
        if (FindOvervoltageCapacitor() != null)
        {
            HandleDetectedWarning(WarningKind.CapacitorOvervoltage, null);
            return;
        }
        if (FindOvercurrentCapacitor() != null)
        {
            HandleDetectedWarning(WarningKind.CapacitorOvercurrent, null);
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

    // ------------------------------------------------------------------ hazard sensors

    private bool DetectShortCircuit()
    {
        BatteryComponent[] batteries = FindObjectsByType<BatteryComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (BatteryComponent battery in batteries)
        {
            if (battery == null || !battery.isPowerOn) continue;
            // A healthy circuit draws milliamps; a direct plus-to-minus link draws amps.
            if (battery.current > 1f) return true;
        }
        return false;
    }

    private ResisterComponent FindOverloadedResistor()
    {
        ResisterComponent[] resistors = FindObjectsByType<ResisterComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        ResisterComponent worst = null;
        float worstRatio = 1f;

        foreach (ResisterComponent resistor in resistors)
        {
            if (resistor == null || resistor.isOpen || resistor.isOverheated) continue;
            if (!resistor.IsFullyConnected() || resistor.powerRating <= 0f) continue;

            float ratio = resistor.power / resistor.powerRating;
            if (ratio > worstRatio)
            {
                worstRatio = ratio;
                worst = resistor;
            }
        }
        return worst;
    }

    private CapacitorComponent FindOvervoltageCapacitor()
    {
        CapacitorComponent[] caps = FindObjectsByType<CapacitorComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (CapacitorComponent cap in caps)
        {
            if (cap == null || cap.isFailed) continue;
            if (cap.ratedVoltage > 0f && cap.voltage > cap.ratedVoltage) return cap;
        }
        return null;
    }

    private CapacitorComponent FindOvercurrentCapacitor()
    {
        CapacitorComponent[] caps = FindObjectsByType<CapacitorComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (CapacitorComponent cap in caps)
        {
            if (cap == null || cap.isFailed) continue;
            if (Mathf.Abs(cap.current) > cap.MaxSafeCurrent) return cap;
        }
        return null;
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

        // The circuit reference (the old Start panel) has done its job once the
        // experiment is complete; free the view for the completion panel.
        if (startPanelRoot != null) startPanelRoot.SetActive(false);

        // Fixed on the player's left (same fixed spot as the task panel, which just
        // hid) and turned to face the player by its WorldBillboard.
        if (completionPanelRoot != null)
            completionPanelRoot.SetActive(true);
        if (comingSoonLabel != null) comingSoonLabel.gameObject.SetActive(false);
        if (uiAudio != null && completeClip != null) uiAudio.PlayOneShot(completeClip);

        GuidedSpeechNarrator narrator = ResolveSpeechNarrator();
        if (narrator != null)
            narrator.Speak("Experiment complete.", "The LED is glowing safely, and the 330 ohm resistor kept the current within the safe limit.");
    }

    // ------------------------------------------------------------------ navigation / completion actions

    private void OnBackClicked()
    {
        if (_leaving) return;
        _leaving = true;
        if (speechNarrator != null) speechNarrator.Stop();
        PlayClick();
        SceneNavigator.LoadLevelSelect();
    }

    private void OnDoItAgainClicked()
    {
        if (_leaving) return;
        _leaving = true;
        if (speechNarrator != null) speechNarrator.Stop();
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
        if (speechNarrator != null) speechNarrator.Stop();
        PlayClick();
        SceneNavigator.LoadMainMenu();
    }

    private static string FormatCurrent(float amps)
    {
        return Mathf.RoundToInt(Mathf.Max(0f, amps) * 1000f) + " mA";
    }
}
