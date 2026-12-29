using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds Assets/Scenes/Level01.unity (a full copy of the Lab scene with the guided Experiment 01 HUD)
/// and adds the controller menu shortcut to the Sandbox Lab scene.
/// </summary>
public static partial class OpenLabSceneBuilder
{
    private const float GuideCanvasW = 660f;
    private const float GuideCanvasH = 300f;
    private const float GuideScale = 0.00112f;

    // FIXED WORLD PLACEMENT (customisation):
    // Every guided panel AND the shop panel are bolted to fixed world positions measured
    // from the player's starting eye point. Nothing follows the player: each panel only
    // turns in yaw to face the player (WorldBillboard), with a small fixed pitch tilt.
    //   forward - metres along the player's starting view direction (flat, horizontal)
    //   right   - metres to the player's RIGHT (negative = left)
    //   up      - metres above the player's eye line (negative = below)
    //   tilt    - fixed pitch tilt in degrees (negative leans the top toward the player)
    //
    // Left panel = Start, Task/Assistant and Completion (they share the same fixed spot,
    // never shown together). It sits to the player's left, clear of the breadboard sightline.
    private const float LeftPanelForward = 1.55f;
    private const float LeftPanelRight = -1.05f;
    private const float LeftPanelUp = -0.05f;
    private const float LeftPanelTilt = -4f;

    // Shop panel = fixed to the player's right, clear of the breadboard and delete bin.
    private const float ShopForward = 1.50f;
    private const float ShopRight = 1.45f;
    private const float ShopUp = -0.05f;
    private const float ShopTilt = -3f;

    // Warning popup = fixed alarm spot high in front, above the breadboard and above the
    // shop's top edge so it is unmistakable and never covers the parts or shop buttons.
    private const float WarningForward = 1.60f;
    private const float WarningRight = 0.15f;
    private const float WarningUp = 0.52f;
    private const float WarningTilt = -8f;

    // After Start is clicked, the Start panel (which holds the circuit diagram) stays
    // visible as a fixed reference: it enlarges slightly and slides backward to this spot,
    // clear of the left task panel, the breadboard and the shop, where the whole circuit
    // with its values and terminals is easy to read while building.
    private const float ReferenceForward = 2.40f;
    private const float ReferenceRight = -0.40f;
    private const float ReferenceUp = 0.36f;
    private const float ReferenceTilt = -5f;
    private const float StartPanelReferenceScale = 1.15f;

    // ------------------------------------------------------------------ Level01

    private static void BuildLevel01Scene()
    {
        Log("Building Level01 scene");

        // Work on a full copy of Lab so the sandbox scene stays intact and all existing systems are present.
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Level01Path) != null)
        {
            Scene existing = SceneManager.GetSceneByPath(Level01Path);
            if (existing.IsValid() && existing.isLoaded) EditorSceneManager.CloseScene(existing, true);
            AssetDatabase.DeleteAsset(Level01Path);
        }
        if (!AssetDatabase.CopyAsset(LabScenePath, Level01Path))
            throw new System.InvalidOperationException("Could not copy Lab.unity to Level01.unity");
        AssetDatabase.Refresh();

        Scene scene = EditorSceneManager.OpenScene(Level01Path, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        try
        {
            // Remove any previously generated helper objects if this scene was edited by an earlier builder version.
            RemoveRootIfExists(scene, "Guided HUD Controller");
            RemoveRootIfExists(scene, "Guided Controller");
            RemoveRootIfExists(scene, "Guided Learning Canvas Anchor");
            RemoveRootIfExists(scene, "Guided Completion Canvas Anchor");
            RemoveRootIfExists(scene, "Guided Warning Canvas Anchor");
            RemoveRootIfExists(scene, "Guided Assistant Canvas Anchor");
            RemoveRootIfExists(scene, "Guided Start Canvas Anchor");
            RemoveRootIfExists(scene, "Guided Reference Anchor");
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Guided Learning Canvas" || root.name == "Guided Completion Canvas" ||
                    root.name == "Guided Assistant Canvas" || root.name == "Guided Warning Canvas" ||
                    root.name == "Guided Start Canvas")
                    Object.DestroyImmediate(root);
            }

            // The old fixed battery socket is replaced by flexible surface placement.
            RemoveNamedObject(scene, "Battery Placement Zone");

            // The Lab scene carries the physical solver auto-test harness. In the guided experiment
            // it must never auto-build a glowing test circuit; the learner builds the circuit.
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != "CircuitAutoTest") continue;
                CircuitAutoTest autoTest = root.GetComponent<CircuitAutoTest>();
                if (autoTest != null) SetProp(autoTest, "autoRunOnStart", false);
                root.SetActive(false);
            }

            // Esc must back out to the gallery here, not to the main hub. The plaque's click still works.
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != "Hub Shortcut Controller") continue;
                HubShortcutController hub = root.GetComponent<HubShortcutController>();
                if (hub != null) SetProp(hub, "escapeReturnsToMenu", false);
            }

            Camera cam = FindSceneCamera(scene);
            if (cam == null) throw new System.InvalidOperationException("Level01 has no camera.");

            // Guided warnings run through the solver so an over-current LED is flagged
            // before it burns out. Run Anyway clears this briefly.
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                CircuitSolver solver = root.GetComponent<CircuitSolver>();
                if (solver != null) SetProp(solver, "suppressLedBurnout", true);
            }

            // ---- Task / Assistant panel: single fixed-position HUD for the whole experiment ----
            Vector3 panelPos = FixedPanelPosition(cam, LeftPanelForward, LeftPanelRight, LeftPanelUp);
            Quaternion panelRot = InitialFacingRotation(panelPos, cam, LeftPanelTilt);

            Canvas canvas = AddWorldCanvas(scene, "Guided Learning Canvas", cam, GuideCanvasW, GuideCanvasH, GuideScale, panelPos, panelRot, 12);
            GameObject panelAnchor = canvas.transform.parent.gameObject;
            AddWorldBillboard(canvas, cam, LeftPanelTilt);

            // Smooth show/hide for the whole task / assistant panel.
            UIPanelTransition mainTransition = canvas.gameObject.AddComponent<UIPanelTransition>();
            SetProp(mainTransition, "deactivateOnHide", true);

            Transform cr = canvas.transform;
            Color panelLine = new Color(0.24f, 0.28f, 0.33f, 1f);

            // Plain flat panel shell, matching the Main Menu / Level Select / shop style.
            NewImage("Guided Panel", cr, 16f, -16f, 628f, 268f, "flat_panel", Color.white, true, false);
            NewImage("Assistant Accent", cr, 16f, -16f, 6f, 268f, "solid", new Color(0.52f, 0.87f, 1f, 1f), false, false);

            // Header.
            NewText("Overline", cr, 38f, -26f, 280f, 16f, "LAB ASSISTANT", 12f, ColCyan, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 1.5f);
            TextMeshProUGUI stepProgressLabel = NewText("Step Progress", cr, 350f, -26f, 274f, 16f, "STEP 1 OF 5", 12f, ColCyan, TextAlignmentOptions.TopRight, FontStyles.Bold, false, 0f, 1.2f);
            NewText("Title", cr, 38f, -42f, 586f, 24f, "Experiment 01  -  Light the LED safely", 17f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, false);
            AddDivider(cr, 38f, -68f, 586f, 1.5f, panelLine);

            // ---- Instructions view: assistant task + detail (typewriter) ----
            RectTransform instructionsViewRt = NewRect("Instructions View", cr, 0f, 0f, GuideCanvasW, GuideCanvasH);
            RectTransform instructionsContentRt = NewRect("Instructions Content", instructionsViewRt, 0f, 0f, GuideCanvasW, GuideCanvasH);

            AudioClip typeTickClip = LoadClip(SoundsDir + "/UI_Click_Soft.wav");

            TextMeshProUGUI taskInstructionLabel = NewText("Task Instruction", instructionsContentRt, 38f, -77f, 586f, 66f,
                "", 20f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, true, 1f);
            EnableAutoSize(taskInstructionLabel, 13f, 20f);
            TypewriterEffect taskTypewriter = taskInstructionLabel.gameObject.AddComponent<TypewriterEffect>();
            SetProp(taskTypewriter, "charactersPerSecond", 55f);
            SetRef(taskTypewriter, "typeClip", typeTickClip);
            SetProp(taskTypewriter, "typeVolume", 0.07f);

            TextMeshProUGUI taskDetailLabel = NewText("Task Detail", instructionsContentRt, 38f, -145f, 586f, 76f,
                "", 15.5f, ColSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 2f);
            EnableAutoSize(taskDetailLabel, 10.5f, 15.5f);
            TypewriterEffect taskDetailTypewriter = taskDetailLabel.gameObject.AddComponent<TypewriterEffect>();
            SetProp(taskDetailTypewriter, "charactersPerSecond", 85f);
            SetRef(taskDetailTypewriter, "typeClip", typeTickClip);
            SetProp(taskDetailTypewriter, "typeVolume", 0.05f);

            // Sibling of the task content, not a child, so hiding the task leaves this note visible.
            TextMeshProUGUI hiddenNote = NewText("Instructions Hidden Note", instructionsViewRt, 38f, -80f, 586f, 110f,
                "Instructions hidden.\nPress the button below to show them again.", 19f, ColMuted, TextAlignmentOptions.TopLeft, FontStyles.Italic, true, 4f);
            hiddenNote.gameObject.SetActive(false);

            // ---- Outcome view (after Run Anyway) ----
            RectTransform outcomeViewRt = NewRect("Outcome View", cr, 0f, 0f, GuideCanvasW, GuideCanvasH);

            TextMeshProUGUI outcomeOverlineLabel = NewText("Outcome Overline", outcomeViewRt, 38f, -78f, 300f, 18f, "OUTCOME", 12f, ColAmber, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 1.5f);
            TextMeshProUGUI outcomeTitleLabel = NewText("Outcome Title", outcomeViewRt, 38f, -96f, 586f, 34f, "LED stayed off", 22f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, false);
            TextMeshProUGUI outcomeBodyLabel = NewText("Outcome Body", outcomeViewRt, 38f, -134f, 586f, 76f, "", 16f, ColSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 2f);
            EnableAutoSize(outcomeBodyLabel, 10.5f, 16f);
            outcomeViewRt.gameObject.SetActive(false);

            // ---- Footer ----
            AddDivider(cr, 38f, -222f, 586f, 1.5f, panelLine);

            Button toggleButton = NewButton("Toggle Instructions Button", cr, 38f, -234f, 238f, 36f, "flat_button", Color.white);
            TextMeshProUGUI toggleLabel = NewText("Toggle Label", toggleButton.transform, 0f, 0f, 238f, 36f, "Instructions: On", 15f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
            StretchCenter(toggleLabel, 36f);

            Button backButton = NewButton("Back To Experiments Button", cr, 386f, -234f, 238f, 36f, "flat_button", Color.white);
            TextMeshProUGUI backLabel = NewText("Back Label", backButton.transform, 0f, 0f, 238f, 36f, "Back to Experiments", 15f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
            StretchCenter(backLabel, 36f);

            // ---- Separate warning popup: fixed alarm panel, shown on electrical risk ----
            UIPanelTransition warningTransition;
            TextMeshProUGUI warningSeverityLabel;
            TextMeshProUGUI warningTitleLabel;
            TextMeshProUGUI warningBodyLabel;
            TriangleGraphic warningTriangle;
            Image warningAccent;
            Button troubleshootButton;
            TextMeshProUGUI troubleshootLabel;
            Button runAnywayButton;
            GameObject warningAnchor = BuildGuidedWarningPanel(scene, cam,
                out warningTransition,
                out warningSeverityLabel, out warningTitleLabel, out warningBodyLabel,
                out warningTriangle, out warningAccent,
                out troubleshootButton, out troubleshootLabel, out runAnywayButton);

            // ---- Fixed-position panels: Start first, Completion on success ----
            Button startButton;
            TextMeshProUGUI introLabel;
            TypewriterEffect introTypewriter;
            UIPanelTransition startTransition;
            GameObject startAnchor = BuildGuidedStartPanel(scene, cam,
                out startButton, out introLabel, out introTypewriter, out startTransition);

            // Fixed spot the Start panel (circuit reference) moves to after Start is clicked.
            GameObject referenceAnchorGo = new GameObject("Guided Reference Anchor");
            SceneManager.MoveGameObjectToScene(referenceAnchorGo, scene);
            Vector3 refPos = FixedPanelPosition(cam, ReferenceForward, ReferenceRight, ReferenceUp);
            Quaternion refRot = InitialFacingRotation(refPos, cam, ReferenceTilt);
            referenceAnchorGo.transform.SetPositionAndRotation(refPos, refRot);

            Button doItAgainButton;
            Button nextButton;
            Button menuButton;
            TextMeshProUGUI comingSoonLabel;
            GameObject completionAnchor = BuildGuidedCompletionPanel(scene, cam,
                out doItAgainButton, out nextButton, out menuButton, out comingSoonLabel);

            // The experiment begins on the Start panel. The task/assistant panel and
            // the warning popup stay hidden until Start is pressed.
            panelAnchor.SetActive(false);

            // ---- Controller ----
            GameObject controllerGo = new GameObject("Guided Controller");
            SceneManager.MoveGameObjectToScene(controllerGo, scene);
            GuidedLevelController logic = controllerGo.AddComponent<GuidedLevelController>();
            AudioSource audio = AddUiAudio(controllerGo);

            SetRef(logic, "startPanelRoot", startAnchor);
            SetRef(logic, "startButton", startButton);
            SetRef(logic, "introLabel", introLabel);
            SetRef(logic, "introTypewriter", introTypewriter);
            SetRef(logic, "startTransition", startTransition);
            SetRef(logic, "startPanelCanvas", startTransition.transform);
            SetRef(logic, "startReferenceAnchor", referenceAnchorGo.transform);
            SetProp(logic, "startPanelReferenceScale", StartPanelReferenceScale);
            SetString(logic, "introText", "Build this series circuit on the breadboard:");
            SetRef(logic, "hubShortcut", FindSceneComponent<HubShortcutController>(scene));
            SetRef(logic, "shopInputHandler", FindSceneComponent<ShopInputHandler>(scene));
            SetRef(logic, "shopUI", FindSceneComponent<ShopUI>(scene));

            SetRef(logic, "mainPanelRoot", panelAnchor);
            SetRef(logic, "mainTransition", mainTransition);
            SetRef(logic, "instructionsView", instructionsViewRt.gameObject);
            SetRef(logic, "instructionsContent", instructionsContentRt.gameObject);
            SetRef(logic, "instructionsHiddenNote", hiddenNote.gameObject);
            SetRef(logic, "toggleInstructionsButton", toggleButton);
            SetRef(logic, "toggleInstructionsLabel", toggleLabel);
            SetRef(logic, "taskInstructionLabel", taskInstructionLabel);
            SetRef(logic, "taskTypewriter", taskTypewriter);
            SetRef(logic, "taskDetailLabel", taskDetailLabel);
            SetRef(logic, "taskDetailTypewriter", taskDetailTypewriter);
            SetRef(logic, "stepProgressLabel", stepProgressLabel);
            SetRef(logic, "backToGalleryButton", backButton);

            SetRef(logic, "warningPanelRoot", warningAnchor);
            SetRef(logic, "warningTransition", warningTransition);
            SetRef(logic, "warningSeverityLabel", warningSeverityLabel);
            SetRef(logic, "warningTitleLabel", warningTitleLabel);
            SetRef(logic, "warningBodyLabel", warningBodyLabel);
            SetRef(logic, "warningTriangle", warningTriangle);
            SetRef(logic, "warningAccent", warningAccent);
            SetRef(logic, "troubleshootButton", troubleshootButton);
            SetRef(logic, "troubleshootLabel", troubleshootLabel);
            SetRef(logic, "runAnywayButton", runAnywayButton);

            SetRef(logic, "outcomeView", outcomeViewRt.gameObject);
            SetRef(logic, "outcomeOverlineLabel", outcomeOverlineLabel);
            SetRef(logic, "outcomeTitleLabel", outcomeTitleLabel);
            SetRef(logic, "outcomeBodyLabel", outcomeBodyLabel);

            SetRef(logic, "completionPanelRoot", completionAnchor);
            SetRef(logic, "doItAgainButton", doItAgainButton);
            SetRef(logic, "nextExperimentButton", nextButton);
            SetRef(logic, "menuButton", menuButton);
            SetRef(logic, "comingSoonLabel", comingSoonLabel);
            SetProp(logic, "statusCheckInterval", 0.2f);
            SetProp(logic, "highlightColor", new Color(1f, 0.80f, 0.30f, 1f)); // warm amber = next click

            SetRef(logic, "uiAudio", audio);
            SetRef(logic, "clickClip", LoadClip(SoundsDir + "/UI-Btn_Click.mp3"));
            SetRef(logic, "completeClip", LoadClip(SoundsDir + "/UI_LevelComplete.wav"));
            SetRef(logic, "lockedClip", LoadClip(SoundsDir + "/UI_Locked.wav"));

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, Level01Path);
            Log("Level01 scene saved");
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static GameObject BuildGuidedStartPanel(Scene scene, Camera cam,
        out Button startButton,
        out TextMeshProUGUI introLabel, out TypewriterEffect introTypewriter, out UIPanelTransition transition)
    {
        Vector3 pos = FixedPanelPosition(cam, LeftPanelForward, LeftPanelRight, LeftPanelUp);
        Quaternion rot = InitialFacingRotation(pos, cam, LeftPanelTilt);

        Canvas canvas = AddWorldCanvas(scene, "Guided Start Canvas", cam, 860f, 580f, 0.00105f, pos, rot, 18);
        AddWorldBillboard(canvas, cam, LeftPanelTilt);
        GameObject anchor = canvas.transform.parent.gameObject;
        transition = canvas.gameObject.AddComponent<UIPanelTransition>();
        SetProp(transition, "deactivateOnHide", true);

        Transform cr = canvas.transform;
        NewImage("Start Panel", cr, 16f, -16f, 828f, 548f, "flat_panel", Color.white, true, false);

        NewText("Overline", cr, 36f, -24f, 788f, 18f, "GUIDED EXPERIMENT 01", 12.5f, ColMuted, TextAlignmentOptions.Center, FontStyles.Bold, false, 0f, 1.5f);
        NewText("Title", cr, 36f, -42f, 788f, 42f, "Light the LED safely", 29f, ColWhite, TextAlignmentOptions.Center, FontStyles.Bold, false);

        // Short typewriter line only: every detail lives in the circuit diagram below.
        introLabel = NewText("Intro Text", cr, 36f, -86f, 788f, 24f,
            "", 17f, ColSoft, TextAlignmentOptions.Center, FontStyles.Normal, false);
        EnableAutoSize(introLabel, 13f, 17.5f);
        introTypewriter = introLabel.gameObject.AddComponent<TypewriterEffect>();
        SetProp(introTypewriter, "charactersPerSecond", 55f);
        SetRef(introTypewriter, "typeClip", LoadClip(SoundsDir + "/UI_Click_Soft.wav"));
        SetProp(introTypewriter, "typeVolume", 0.09f);

        // ---- Circuit diagram card: values, polarity and every connection ----
        RectTransform card = NewImage("Circuit Card", cr, 36f, -114f, 788f, 340f, "flat_tile", Color.white, true, false).rectTransform;
        Color wireColor = new Color(1f, 0.72f, 0.30f, 1f);
        Color plusColor = new Color(1f, 0.50f, 0.40f, 1f);
        Color minusColor = new Color(0.45f, 0.72f, 1f, 1f);
        Color terminalInk = new Color(0.06f, 0.08f, 0.10f, 1f);

        // Battery 5 V with its + and - terminals.
        RectTransform batteryBlock = NewImage("Battery Block", card, 20f, -44f, 140f, 204f, "flat_tile_active", Color.white, true, false).rectTransform;
        NewText("Battery Value", batteryBlock, 6f, -64f, 94f, 40f, "5 V", 27f, ColWhite, TextAlignmentOptions.Center, FontStyles.Bold, false);
        NewText("Battery Name", batteryBlock, 6f, -104f, 94f, 20f, "Battery", 14f, ColSoft, TextAlignmentOptions.Center, FontStyles.Normal, false);

        Image plusTerminal = NewImage("Positive Terminal", card, 124f, -62f, 28f, 28f, "solid", plusColor, false, false);
        NewText("Plus Sign", plusTerminal.transform, 0f, 0f, 28f, 28f, "+", 18f, terminalInk, TextAlignmentOptions.Center, FontStyles.Bold, false);
        Image minusTerminal = NewImage("Negative Terminal", card, 124f, -198f, 28f, 28f, "solid", minusColor, false, false);
        NewText("Minus Sign", minusTerminal.transform, 0f, 0f, 28f, 28f, "\u2212", 18f, terminalInk, TextAlignmentOptions.Center, FontStyles.Bold, false);

        // Battery + -> jumper wire 1 -> 330 ohm resistor.
        AddWireSegment(card, 152f, -76f, 250f, -76f, 4f, wireColor);
        NewText("Wire 1 Label", card, 146f, -58f, 104f, 16f, "Jumper wire 1", 11f, ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, false);

        RectTransform resistorBlock = NewImage("Resistor Block", card, 250f, -46f, 150f, 60f, "flat_tile_active", Color.white, true, false).rectTransform;
        NewText("Resistor Value", resistorBlock, 0f, -7f, 150f, 30f, "330 \u03a9", 23f, ColWhite, TextAlignmentOptions.Center, FontStyles.Bold, false);
        NewText("Resistor Name", resistorBlock, 0f, -35f, 150f, 18f, "Resistor", 12f, ColSoft, TextAlignmentOptions.Center, FontStyles.Normal, false);

        // Resistor leg and LED anode share one breadboard strip (no wire between them).
        AddWireSegment(card, 400f, -76f, 490f, -76f, 3f, ColSoft);
        NewText("Shared Strip Label", card, 400f, -58f, 90f, 16f, "shared strip", 10.5f, ColMuted, TextAlignmentOptions.Center, FontStyles.Normal, false);

        // LED with anode (longer leg, resistor side) and cathode (shorter leg, battery side).
        RectTransform ledBlock = NewImage("LED Block", card, 490f, -43f, 196f, 66f, "flat_tile_active", Color.white, true, false).rectTransform;
        NewText("LED Name", ledBlock, 0f, -18f, 196f, 30f, "LED", 22f, ColWhite, TextAlignmentOptions.Center, FontStyles.Bold, false);
        NewText("Anode Label", card, 440f, -114f, 100f, 38f,
            "<color=#FFC66B><b>Anode (+)</b></color>\nlonger leg", 11.5f, ColSoft, TextAlignmentOptions.Center, FontStyles.Normal, true, 1f);
        NewText("Cathode Label", card, 636f, -114f, 104f, 38f,
            "<color=#8CC8FF><b>Cathode (\u2212)</b></color>\nshorter leg", 11.5f, ColSoft, TextAlignmentOptions.Center, FontStyles.Normal, true, 1f);

        // LED cathode -> jumper wire 2 -> battery -.
        AddWireSegment(card, 686f, -76f, 750f, -76f, 4f, wireColor);
        AddWireSegment(card, 750f, -76f, 750f, -212f, 4f, wireColor);
        AddWireSegment(card, 750f, -212f, 152f, -212f, 4f, wireColor);
        NewText("Wire 2 Label", card, 340f, -230f, 180f, 18f, "Jumper wire 2", 11f, ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, false);

        NewText("Circuit Tip", card, 24f, -264f, 740f, 58f,
            "LED longer leg = anode (+) \u2192 connects to the resistor side.\n" +
            "LED shorter leg = cathode (\u2212) \u2192 connects to battery \u2212 with jumper wire 2.",
            13.5f, ColSoft, TextAlignmentOptions.Center, FontStyles.Normal, true, 2f);

        startButton = NewButton("Start Button", cr, 260f, -484f, 340f, 58f, "flat_button", Color.white);
        TextMeshProUGUI startLabel = NewText("Start Label", startButton.transform, 0f, 0f, 340f, 58f, "Start", 22f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
        StretchCenter(startLabel, 58f);

        return anchor;
    }

    // Draws a straight wire segment between two points in a panel's top-left UI
    // coordinates (x = right, y = up; y is negative going down the panel).
    private static void AddWireSegment(Transform parent, float x1, float y1, float x2, float y2, float thickness, Color color)
    {
        float xMin = Mathf.Min(x1, x2) - thickness * 0.5f;
        float xMax = Mathf.Max(x1, x2) + thickness * 0.5f;
        float yMax = Mathf.Max(y1, y2) + thickness * 0.5f;
        float yMin = Mathf.Min(y1, y2) - thickness * 0.5f;
        NewImage("Wire Segment", parent, xMin, yMax, xMax - xMin, yMax - yMin, "solid", color, false, false);
    }

    private static GameObject BuildGuidedCompletionPanel(Scene scene, Camera cam,
        out Button doItAgainButton, out Button nextButton, out Button menuButton,
        out TextMeshProUGUI comingSoonLabel)
    {
        Vector3 pos = FixedPanelPosition(cam, LeftPanelForward, LeftPanelRight, LeftPanelUp);
        Quaternion rot = InitialFacingRotation(pos, cam, LeftPanelTilt);

        Canvas canvas = AddWorldCanvas(scene, "Guided Completion Canvas", cam, 760f, 360f, 0.0012f, pos, rot, 18);
        AddWorldBillboard(canvas, cam, LeftPanelTilt);
        GameObject anchor = canvas.transform.parent.gameObject;

        Transform cr = canvas.transform;
        NewImage("Completion Panel", cr, 16f, -16f, 728f, 328f, "flat_panel", Color.white, true, false);

        NewText("Overline", cr, 40f, -30f, 648f, 20f, "EXPERIMENT 01 COMPLETE", 14f, ColCyan, TextAlignmentOptions.Center, FontStyles.Bold, false, 0f, 1.5f);
        NewText("Title", cr, 40f, -54f, 648f, 46f, "The LED is glowing safely", 30f, ColWhite, TextAlignmentOptions.Center, FontStyles.Bold, false);
        NewText("Body", cr, 40f, -104f, 648f, 28f, "You built a safe circuit and completed the experiment.", 18f, ColSoft, TextAlignmentOptions.Center, FontStyles.Normal, false);

        comingSoonLabel = NewText("Coming Soon", cr, 40f, -134f, 648f, 24f, "Experiment 02 is coming soon.", 16f, ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, false);
        comingSoonLabel.gameObject.SetActive(false);

        doItAgainButton = NewButton("Do It Again Button", cr, 40f, -258f, 208f, 52f, "flat_button", Color.white);
        TextMeshProUGUI againLabel = NewText("Again Label", doItAgainButton.transform, 0f, 0f, 208f, 52f, "Do It Again", 17f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
        StretchCenter(againLabel, 52f);

        nextButton = NewButton("Next Experiment Button", cr, 262f, -258f, 208f, 52f, "flat_button", Color.white);
        TextMeshProUGUI nextLabel = NewText("Next Label", nextButton.transform, 0f, 0f, 208f, 52f, "Next Experiment", 17f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
        StretchCenter(nextLabel, 52f);

        menuButton = NewButton("Menu Button", cr, 484f, -258f, 208f, 52f, "flat_button", Color.white);
        TextMeshProUGUI menuLabel = NewText("Menu Label", menuButton.transform, 0f, 0f, 208f, 52f, "Menu", 17f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
        StretchCenter(menuLabel, 52f);

        anchor.SetActive(false);
        return anchor;
    }

    // ------------------------------------------------------------------ warning popup

    // The warning canvas sits at the fixed Warning* position above and turns to face the
    // player via WorldBillboard (yaw only + fixed tilt). It never follows the player.
    private static GameObject BuildGuidedWarningPanel(Scene scene, Camera cam,
        out UIPanelTransition transition,
        out TextMeshProUGUI severityLabel, out TextMeshProUGUI titleLabel, out TextMeshProUGUI bodyLabel,
        out TriangleGraphic triangle, out Image accent,
        out Button troubleshootButton, out TextMeshProUGUI troubleshootLabel, out Button runAnywayButton)
    {
        Vector3 pos = FixedPanelPosition(cam, WarningForward, WarningRight, WarningUp);
        Quaternion rot = InitialFacingRotation(pos, cam, WarningTilt);

        const float w = 660f;
        const float h = 300f;
        Canvas canvas = AddWorldCanvas(scene, "Guided Warning Canvas", cam, w, h, GuideScale, pos, rot, 22);
        AddWorldBillboard(canvas, cam, WarningTilt);
        GameObject anchor = canvas.transform.parent.gameObject;

        transition = canvas.gameObject.AddComponent<UIPanelTransition>();
        SetProp(transition, "deactivateOnHide", true);

        Transform cr = canvas.transform;
        Color panelLine = new Color(0.24f, 0.28f, 0.33f, 1f);

        NewImage("Warning Panel", cr, 16f, -16f, 628f, 268f, "flat_panel", Color.white, true, false);
        accent = NewImage("Risk Accent", cr, 16f, -16f, 6f, 268f, "solid", ColAmber, false, false);

        // Colour-coded risk triangle drawn as a UI mesh graphic.
        RectTransform triangleRt = NewRect("Warning Triangle", cr, 40f, -34f, 104f, 96f);
        triangle = triangleRt.gameObject.AddComponent<TriangleGraphic>();
        triangle.color = ColAmber;
        triangle.raycastTarget = false;

        severityLabel = NewText("Severity", cr, 166f, -34f, 440f, 18f, "MEDIUM RISK", 13f, ColAmber, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 1.5f);
        titleLabel = NewText("Warning Title", cr, 166f, -54f, 440f, 36f, "LED is reversed", 24f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, false);
        bodyLabel = NewText("Warning Body", cr, 166f, -96f, 440f, 88f, "", 17f, ColSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 2f);
        EnableAutoSize(bodyLabel, 12.5f, 17f);

        AddDivider(cr, 40f, -204f, 580f, 1.5f, panelLine);

        troubleshootButton = NewButton("Troubleshoot Button", cr, 40f, -220f, 278f, 42f, "flat_button", Color.white);
        troubleshootLabel = NewText("Label", troubleshootButton.transform, 0f, 0f, 278f, 42f, "Troubleshoot", 17f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
        StretchCenter(troubleshootLabel, 42f);

        runAnywayButton = NewButton("Run Anyway Button", cr, 342f, -220f, 278f, 42f, "flat_button", new Color(0.62f, 0.66f, 0.72f, 1f));
        TextMeshProUGUI runAnywayLabel = NewText("Label", runAnywayButton.transform, 0f, 0f, 278f, 42f, "Run Anyway", 17f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
        StretchCenter(runAnywayLabel, 42f);

        anchor.SetActive(false);
        return anchor;
    }

    // Fixed world point measured in the player's starting view frame:
    // forward along the flat view direction, right = player's right, up = world up.
    private static Vector3 FixedPanelPosition(Camera cam, float forward, float right, float up)
    {
        Vector3 flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;
        flatForward.Normalize();
        Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward).normalized;
        return cam.transform.position + flatForward * forward + flatRight * right + Vector3.up * up;
    }

    // Initial facing rotation at edit time (matches WorldBillboard at runtime: yaw toward the
    // player, plus the fixed pitch tilt).
    private static Quaternion InitialFacingRotation(Vector3 position, Camera cam, float tiltDegrees)
    {
        Vector3 away = position - cam.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f) away = cam.transform.forward;
        return Quaternion.LookRotation(away.normalized, Vector3.up) * Quaternion.Euler(tiltDegrees, 0f, 0f);
    }

    private static Camera FindSceneCamera(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
            {
                if (cam.CompareTag("MainCamera") && cam.gameObject.activeInHierarchy) return cam;
            }
        }
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Camera cam = root.GetComponentInChildren<Camera>(true);
            if (cam != null) return cam;
        }
        return null;
    }

    private static Transform FindSceneTransformByName(Scene scene, string name)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        }
        return null;
    }

    private static T FindSceneComponent<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T found = root.GetComponentInChildren<T>(true);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>Removes every scene object with the given name (root or nested).</summary>
    private static void RemoveNamedObject(Scene scene, string name)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root == null) continue;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == name)
                {
                    Object.DestroyImmediate(t.gameObject);
                    break;
                }
            }
        }
    }

    // ------------------------------------------------------------------ Sandbox Lab controller menu shortcut + delete label

    private static void BuildLabHub(Scene lab)
    {
        Log("Adding controller menu shortcut to Sandbox Lab");
        SceneManager.SetActiveScene(lab);

        Camera cam = FindSceneCamera(lab);
        if (cam == null) throw new System.InvalidOperationException("Lab scene has no camera.");

        // Daytime sky through the windows + glass panes (Level01 copies this).
        BuildLabEnvironment(lab, cam);

        // Rebuild-safe: remove old floating hub plaque objects (the menu no longer floats in the lab).
        RemoveRootIfExists(lab, "Hub Shortcut Controller");
        RemoveRootIfExists(lab, "Lab Hub Canvas Anchor");
        foreach (GameObject root in lab.GetRootGameObjects())
        {
            if (root.name == "Lab Hub Canvas") Object.DestroyImmediate(root);
        }

        // The old single fixed battery socket is replaced by flexible surface placement.
        RemoveNamedObject(lab, "Battery Placement Zone");

        // No world-space menu plaque: the controller Menu button / M key returns to Main Menu instead.
        GameObject controllerGo = new GameObject("Hub Shortcut Controller");
        SceneManager.MoveGameObjectToScene(controllerGo, lab);
        HubShortcutController logic = controllerGo.AddComponent<HubShortcutController>();
        AudioSource audio = AddUiAudio(controllerGo);

        SetRef(logic, "hubButton", null);
        SetProp(logic, "escapeReturnsToMenu", true);
        SetProp(logic, "controllerMenuReturnsToMenu", true);
        SetProp(logic, "keyboardMReturnsToMenu", true);
        SetRef(logic, "uiAudio", audio);
        SetRef(logic, "clickClip", LoadClip(SoundsDir + "/UI-Btn_Click.mp3"));

        // The shop panel is fixed in the world to the player's right and turns to face
        // the player (yaw only + slight tilt). It never follows the player.
        Transform shopCanvas = FindSceneTransformByName(lab, "ShopCanvas");
        if (shopCanvas != null)
        {
            // Parent the shop canvas under a plain anchor transform so its fixed world
            // placement is unambiguous (root RectTransforms derive position from their
            // anchors). The anchor carries WorldBillboard; the canvas stays at local zero.
            // Reuse an existing anchor so rebuilding never destroys the shop canvas along with it.
            Transform shopAnchor = FindSceneTransformByName(lab, "Shop Canvas Anchor");
            if (shopAnchor == null)
            {
                GameObject shopAnchorGo = new GameObject("Shop Canvas Anchor");
                SceneManager.MoveGameObjectToScene(shopAnchorGo, lab);
                shopAnchor = shopAnchorGo.transform;
            }
            else
            {
                WorldBillboard oldAnchorBillboard = shopAnchor.GetComponent<WorldBillboard>();
                if (oldAnchorBillboard != null) Object.DestroyImmediate(oldAnchorBillboard);
            }

            Vector3 shopPos = FixedPanelPosition(cam, ShopForward, ShopRight, ShopUp);
            Quaternion shopRot = InitialFacingRotation(shopPos, cam, ShopTilt);
            shopAnchor.SetPositionAndRotation(shopPos, shopRot);

            Vector3 shopScale = shopCanvas.localScale;
            shopCanvas.SetParent(shopAnchor, false);
            shopCanvas.localPosition = Vector3.zero;
            shopCanvas.localRotation = Quaternion.identity;
            shopCanvas.localScale = shopScale.sqrMagnitude > 0.000001f ? shopScale : Vector3.one * 0.001f;
            RectTransform shopRt = shopCanvas as RectTransform;
            if (shopRt != null)
            {
                shopRt.anchorMin = new Vector2(0.5f, 0.5f);
                shopRt.anchorMax = new Vector2(0.5f, 0.5f);
                shopRt.pivot = new Vector2(0.5f, 0.5f);
                shopRt.anchoredPosition = Vector2.zero;
            }

            // Remove any old follow-player / billboard components from earlier builds.
            foreach (Transform t in shopCanvas.GetComponentsInChildren<Transform>(true))
            {
                UIFollowPlayer oldFollow = t.GetComponent<UIFollowPlayer>();
                if (oldFollow != null) Object.DestroyImmediate(oldFollow);
                WorldBillboard oldBillboard = t.GetComponent<WorldBillboard>();
                if (oldBillboard != null) Object.DestroyImmediate(oldBillboard);
            }

            WorldBillboard billboard = shopAnchor.gameObject.AddComponent<WorldBillboard>();
            SetRef(billboard, "playerHead", cam.transform);
            SetProp(billboard, "tiltDegrees", ShopTilt);
        }

        BuildDeleteLabelUI(lab, cam);

        // Flat-panel restyle of the component shop: keeps every icon and the
        // shop flow untouched, only the visual skin changes.
        RestyleShopUI(lab);

        EditorSceneManager.MarkSceneDirty(lab);
        EditorSceneManager.SaveScene(lab);
        Log("Sandbox Lab hub saved");
    }

    private static void BuildDeleteLabelUI(Scene lab, Camera cam)
    {
        Log("Building delete label UI");

        foreach (GameObject root in lab.GetRootGameObjects())
        {
            if (root.name == "Delete Label Canvas") Object.DestroyImmediate(root);
        }

        GameObject rootGo = new GameObject("Delete Label Canvas", typeof(RectTransform));
        SceneManager.MoveGameObjectToScene(rootGo, lab);
        rootGo.layer = UiLayer;
        RectTransform rt = (RectTransform)rootGo.transform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(580f, 104f);
        rt.localScale = Vector3.one * 0.0013f;
        rt.localPosition = new Vector3(-2.5f, 1.6f, -1.8f);
        rt.localRotation = Quaternion.identity;

        Canvas canvas = rootGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;
        canvas.sortingOrder = 25;
        canvas.pixelPerfect = false;

        // Compact dark panel with a red accent strip and a single clear prompt.
        NewImage("Del Label Panel", rt, 0f, 0f, 580f, 104f, "flat_panel", Color.white, true, false);
        NewImage("Danger Accent", rt, 20f, -20f, 8f, 64f, "solid", ColRed, false, false);
        NewText("Title", rt, 44f, -28f, 500f, 48f, "Release to Delete", 34f, ColWhite,
            TextAlignmentOptions.TopLeft, FontStyles.Bold, false);

        rootGo.SetActive(false);

        foreach (GameObject root in lab.GetRootGameObjects())
        {
            foreach (TriggerRemoveComp trigger in root.GetComponentsInChildren<TriggerRemoveComp>(true))
                SetRef(trigger, "deleteLabelCanvas", rootGo);
        }
    }
    // ------------------------------------------------------------------ shop restyle

    /// <summary>
    /// Re-skins the component shop to match the flat panel/button/tile language of
    /// the guided panels. Only visuals change: sprites, colours, font sizes and
    /// layout numbers. Icons and all shop logic stay exactly as they are.
    /// Covers both the scene objects (ShopCanvas) and the three button prefabs the
    /// shop instantiates at runtime (category / component / value buttons).
    /// </summary>
    private static void RestyleShopUI(Scene lab)
    {
        Log("Restyling shop UI to flat panel style");

        Sprite panel = LoadSprite("flat_panel");
        Sprite button = LoadSprite("flat_button");
        Sprite tile = LoadSprite("flat_tile");
        Sprite tileActive = LoadSprite("flat_tile_active");
        Sprite solid = LoadSprite("solid");

        // Flat palette (matches the guided panels).
        Color white = new Color(0.95f, 0.975f, 1f, 1f);
        Color soft = new Color(0.79f, 0.86f, 0.94f, 1f);
        Color muted = new Color(0.59f, 0.68f, 0.78f, 1f);
        Color cyan = new Color(0.52f, 0.87f, 1f, 1f);

        // ---------------------------------------------------------------- helpers
        System.Action<Image, Sprite, Color, bool> setSprite = (img, sprite, color, sliced) =>
        {
            if (img == null) return;
            img.sprite = sprite;
            img.color = color;
            img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            img.raycastTarget = true;
        };

        System.Action<TextMeshProUGUI, float, Color, FontStyles, float> setText = (tmp, size, color, style, spacing) =>
        {
            if (tmp == null) return;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.characterSpacing = spacing;
            tmp.alignment = TextAlignmentOptions.Center;
        };

        // ---------------------------------------------------------------- scene shop canvas
        Transform shopPanel = FindSceneTransformByName(lab, "ShopPanel");
        if (shopPanel != null)
        {
            Image panelImg = shopPanel.GetComponent<Image>();
            setSprite(panelImg, panel, white, true);

            // Panel headers.
            foreach (TextMeshProUGUI tmp in shopPanel.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (tmp.name == "Heading" || tmp.name.Contains("Heading"))
                {
                    tmp.fontSize = 22f;
                    tmp.color = muted;
                    tmp.fontStyle = FontStyles.Bold;
                    tmp.alignment = TextAlignmentOptions.Center;
                    tmp.characterSpacing = 1.2f;
                    tmp.text = tmp.text.TrimEnd('\n');
                }
            }

            // Scroll container backgrounds -> flat tile.
            foreach (Transform t in shopPanel.GetComponentsInChildren<Transform>(true))
            {
                Image img = t.GetComponent<Image>();
                if (img == null) continue;

                if (t.name == "Viewport" || t.name == "Scrollbar Vertical")
                    setSprite(img, solid, new Color(0.05f, 0.07f, 0.09f, 0.9f), false);
                else if (t.name == "Handle")
                    setSprite(img, solid, new Color(0.30f, 0.38f, 0.48f, 1f), false);
                else if (t.name.Contains("Scroll View"))
                    setSprite(img, tile, new Color(0.85f, 0.88f, 0.92f, 1f), true);
            }

            // Confirm button.
            Transform confirm = FindSceneTransformByName(lab, "Confirm Btn");
            if (confirm != null)
            {
                setSprite(confirm.GetComponent<Image>(), button, white, true);
                TextMeshProUGUI confirmTxt = confirm.GetComponentInChildren<TextMeshProUGUI>(true);
                setText(confirmTxt, 24f, white, FontStyles.Bold, 1.5f);
            }

            // Selected component label.
            Transform selected = FindSceneTransformByName(lab, "Selected Component Label");
            if (selected != null)
                setText(selected.GetComponent<TextMeshProUGUI>(), 30f, white, FontStyles.Bold, 1f);
        }

        // ---------------------------------------------------------------- button prefabs
        RestyleShopButtonPrefab("Assets/Prefabs/UI/Btn Prefabs/CategoryBtnPrefab.prefab",
            panel, button, tile, tileActive, solid, white, soft, muted, cyan);
        RestyleShopButtonPrefab("Assets/Prefabs/UI/Btn Prefabs/ComponentBtnPrefab.prefab",
            panel, button, tile, tileActive, solid, white, soft, muted, cyan);
        RestyleShopButtonPrefab("Assets/Prefabs/UI/Btn Prefabs/ValueBtnPrefab.prefab",
            panel, button, tile, tileActive, solid, white, soft, muted, cyan);
    }

    private static void RestyleShopButtonPrefab(string prefabPath,
        Sprite panel, Sprite button, Sprite tile, Sprite tileActive, Sprite solid,
        Color white, Color soft, Color muted, Color cyan)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            Debug.LogWarning("[OpenLabBuilder] Shop prefab not found: " + prefabPath);
            return;
        }

        Image bg = prefab.GetComponent<Image>();
        bool isValue = prefabPath.Contains("ValueBtnPrefab");

        if (bg != null)
        {
            bg.sprite = isValue ? button : tile;
            bg.color = white;
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;
        }

        Button btn = prefab.GetComponent<Button>();
        if (btn != null)
        {
            btn.targetGraphic = bg;
            ColorBlock cb = btn.colors;
            cb.normalColor = new Color(0.84f, 0.84f, 0.84f, 1f);
            cb.highlightedColor = new Color(1f, 1f, 1f, 1f);
            cb.pressedColor = new Color(0.66f, 0.74f, 0.82f, 1f);
            cb.selectedColor = new Color(0.93f, 0.96f, 1f, 1f);
            cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.65f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.06f;
            btn.colors = cb;
        }

        // Text child: keep names ('txt'), restyle type.
        foreach (TextMeshProUGUI tmp in prefab.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            if (isValue)
            {
                tmp.fontSize = 26f;
                tmp.color = white;
            }
            else if (prefabPath.Contains("ComponentBtnPrefab"))
            {
                tmp.fontSize = 24f;
                tmp.color = soft;
            }
            else // Category
            {
                tmp.fontSize = 28f;
                tmp.color = white;
                tmp.fontStyle = FontStyles.Bold;
                tmp.characterSpacing = 1f;
            }
        }

        EditorUtility.SetDirty(prefab);
    }
}
