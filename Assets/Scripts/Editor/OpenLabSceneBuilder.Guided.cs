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

    // TASK / ASSISTANT PANEL PLACEMENT (customisation):
    // The single task/assistant panel follows the player with UIFollowPlayer.
    //   distance       - how far in front of the player's eyes (metres)
    //   lateralOffset  - to the player's right (0 = centred, negative = left)
    //   verticalOffset - below the eye line (negative = lower)
    // The defaults sit just below the shop panel so it never covers shop buttons.
    private const float TaskDistance = 1.50f;
    private const float TaskLateral = 0f;
    private const float TaskVertical = -0.80f;

    // WARNING POPUP PLACEMENT (customisation): pops up in front of the player.
    //   distance       - how far in front of the player's eyes (metres).
    //                    Kept closer than the shop (1.0 m) so the warning sits in
    //                    front of it when the shop is open.
    //   lateralOffset  - to the player's right (negative = left)
    //   verticalOffset - down from eye line (negative = lower)
    private const float WarningDistance = 0.90f;
    private const float WarningLateral = 0f;
    private const float WarningVertical = 0f;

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

            // ---- Task / Assistant panel: single follow HUD for the whole experiment ----
            Vector3 eye = cam.transform.position;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;

            Vector3 panelPos = eye + fwd * TaskDistance + Vector3.up * TaskVertical;
            Quaternion panelRot = Quaternion.LookRotation(fwd, Vector3.up);

            Canvas canvas = AddWorldCanvas(scene, "Guided Learning Canvas", cam, GuideCanvasW, GuideCanvasH, GuideScale, panelPos, panelRot, 12);
            GameObject panelAnchor = canvas.transform.parent.gameObject;
            AddUiFollow(canvas, cam, TaskDistance, TaskLateral, TaskVertical);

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

            TextMeshProUGUI taskInstructionLabel = NewText("Task Instruction", instructionsContentRt, 38f, -77f, 586f, 66f,
                "", 20f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, true, 1f);
            TypewriterEffect taskTypewriter = taskInstructionLabel.gameObject.AddComponent<TypewriterEffect>();
            SetProp(taskTypewriter, "charactersPerSecond", 55f);

            TextMeshProUGUI taskDetailLabel = NewText("Task Detail", instructionsContentRt, 38f, -145f, 586f, 76f,
                "", 15.5f, ColSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 2f);
            TypewriterEffect taskDetailTypewriter = taskDetailLabel.gameObject.AddComponent<TypewriterEffect>();
            SetProp(taskDetailTypewriter, "charactersPerSecond", 85f);

            // Sibling of the task content, not a child, so hiding the task leaves this note visible.
            TextMeshProUGUI hiddenNote = NewText("Instructions Hidden Note", instructionsViewRt, 38f, -80f, 586f, 110f,
                "Instructions hidden.\nPress the button below to show them again.", 19f, ColMuted, TextAlignmentOptions.TopLeft, FontStyles.Italic, true, 4f);
            hiddenNote.gameObject.SetActive(false);

            // ---- Outcome view (after Run Anyway) ----
            RectTransform outcomeViewRt = NewRect("Outcome View", cr, 0f, 0f, GuideCanvasW, GuideCanvasH);

            TextMeshProUGUI outcomeOverlineLabel = NewText("Outcome Overline", outcomeViewRt, 38f, -78f, 300f, 18f, "OUTCOME", 12f, ColAmber, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 1.5f);
            TextMeshProUGUI outcomeTitleLabel = NewText("Outcome Title", outcomeViewRt, 38f, -96f, 586f, 34f, "LED stayed off", 22f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, false);
            TextMeshProUGUI outcomeBodyLabel = NewText("Outcome Body", outcomeViewRt, 38f, -134f, 586f, 76f, "", 16f, ColSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 2f);
            outcomeViewRt.gameObject.SetActive(false);

            // ---- Footer ----
            AddDivider(cr, 38f, -222f, 586f, 1.5f, panelLine);

            Button toggleButton = NewButton("Toggle Instructions Button", cr, 38f, -234f, 238f, 36f, "flat_button", Color.white);
            TextMeshProUGUI toggleLabel = NewText("Toggle Label", toggleButton.transform, 0f, 0f, 238f, 36f, "Instructions: On", 15f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
            StretchCenter(toggleLabel, 36f);

            Button backButton = NewButton("Back To Experiments Button", cr, 386f, -234f, 238f, 36f, "flat_button", Color.white);
            TextMeshProUGUI backLabel = NewText("Back Label", backButton.transform, 0f, 0f, 238f, 36f, "Back to Experiments", 15f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
            StretchCenter(backLabel, 36f);

            // ---- Separate warning popup: follows the player, shown on electrical risk ----
            UIFollowPlayer warningFollow;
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
                out warningFollow, out warningTransition,
                out warningSeverityLabel, out warningTitleLabel, out warningBodyLabel,
                out warningTriangle, out warningAccent,
                out troubleshootButton, out troubleshootLabel, out runAnywayButton);

            // ---- Panels that follow the player: Start first, Completion on success ----
            UIFollowPlayer startFollow;
            Button startButton;
            Button skipButton;
            TextMeshProUGUI introLabel;
            TypewriterEffect introTypewriter;
            UIPanelTransition startTransition;
            GameObject startAnchor = BuildGuidedStartPanel(scene, cam,
                out startFollow, out startButton, out skipButton,
                out introLabel, out introTypewriter, out startTransition);

            UIFollowPlayer completionFollow;
            Button doItAgainButton;
            Button nextButton;
            Button menuButton;
            TextMeshProUGUI comingSoonLabel;
            GameObject completionAnchor = BuildGuidedCompletionPanel(scene, cam,
                out completionFollow, out doItAgainButton, out nextButton, out menuButton, out comingSoonLabel);

            // The experiment begins on the Start panel. The task/assistant panel and
            // the warning popup stay hidden until Start is pressed.
            panelAnchor.SetActive(false);

            // ---- Controller ----
            GameObject controllerGo = new GameObject("Guided Controller");
            SceneManager.MoveGameObjectToScene(controllerGo, scene);
            GuidedLevelController logic = controllerGo.AddComponent<GuidedLevelController>();
            AudioSource audio = AddUiAudio(controllerGo);

            SetRef(logic, "startPanelRoot", startAnchor);
            SetRef(logic, "startFollow", startFollow);
            SetRef(logic, "startButton", startButton);
            SetRef(logic, "skipButton", skipButton);
            SetRef(logic, "introLabel", introLabel);
            SetRef(logic, "introTypewriter", introTypewriter);
            SetRef(logic, "startTransition", startTransition);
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
            SetRef(logic, "warningFollow", warningFollow);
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
            SetRef(logic, "completionFollow", completionFollow);
            SetRef(logic, "doItAgainButton", doItAgainButton);
            SetRef(logic, "nextExperimentButton", nextButton);
            SetRef(logic, "menuButton", menuButton);
            SetRef(logic, "comingSoonLabel", comingSoonLabel);
            SetProp(logic, "statusCheckInterval", 0.2f);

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
        out UIFollowPlayer follow, out Button startButton, out Button skipButton,
        out TextMeshProUGUI introLabel, out TypewriterEffect introTypewriter, out UIPanelTransition transition)
    {
        Vector3 eye = cam.transform.position;
        Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        const float distance = 1.4f;
        Vector3 pos = eye + fwd * distance;
        Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);

        Canvas canvas = AddWorldCanvas(scene, "Guided Start Canvas", cam, 820f, 520f, 0.00115f, pos, rot, 18);
        AddUiFollow(canvas, cam, distance, 0f, 0f);
        GameObject anchor = canvas.transform.parent.gameObject;
        follow = anchor.GetComponent<UIFollowPlayer>();
        if (follow == null) follow = anchor.AddComponent<UIFollowPlayer>();
        transition = canvas.gameObject.AddComponent<UIPanelTransition>();
        SetProp(transition, "deactivateOnHide", true);

        Transform cr = canvas.transform;
        NewImage("Start Panel", cr, 16f, -16f, 788f, 488f, "flat_panel", Color.white, true, false);

        NewText("Overline", cr, 36f, -26f, 716f, 20f, "GUIDED EXPERIMENT 01", 14f, ColMuted, TextAlignmentOptions.Center, FontStyles.Bold, false, 0f, 1.5f);
        NewText("Title", cr, 36f, -46f, 716f, 44f, "Light the LED safely", 32f, ColWhite, TextAlignmentOptions.Center, FontStyles.Bold, false);
        NewText("Body", cr, 36f, -92f, 716f, 26f, "Build a safe 5 V circuit that lights the LED.", 18f, ColSoft, TextAlignmentOptions.Center, FontStyles.Normal, false);

        // Intro card with typewriter welcome text.
        Image introCard = NewImage("Intro Card", cr, 36f, -132f, 716f, 196f, "flat_tile", Color.white, true, false);
        NewText("Intro Header", introCard.transform, 16f, -14f, 684f, 18f, "BEFORE YOU START", 13f, ColMuted, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 1.2f);
        introLabel = NewText("Intro Text", introCard.transform, 16f, -42f, 684f, 140f,
            "", 18f, ColSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 2f);
        introTypewriter = introLabel.gameObject.AddComponent<TypewriterEffect>();
        SetProp(introTypewriter, "charactersPerSecond", 55f);

        NewText("Hint", cr, 36f, -344f, 716f, 22f, "You can turn the step-by-step instructions on or off at any time.", 15f, ColMuted, TextAlignmentOptions.Center, FontStyles.Normal, false);

        startButton = NewButton("Start Button", cr, 36f, -398f, 552f, 56f, "flat_button", Color.white);
        TextMeshProUGUI startLabel = NewText("Start Label", startButton.transform, 0f, 0f, 552f, 56f, "Start", 22f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
        StretchCenter(startLabel, 56f);

        // Skip finishes the intro text instantly; the panel stays until Start.
        skipButton = NewButton("Skip Button", cr, 604f, -398f, 148f, 56f, "flat_button", new Color(0.62f, 0.66f, 0.72f, 1f));
        TextMeshProUGUI skipLabel = NewText("Skip Label", skipButton.transform, 0f, 0f, 148f, 56f, "Skip", 18f, ColWhite, TextAlignmentOptions.Center, FontStyles.Normal, false);
        StretchCenter(skipLabel, 56f);

        return anchor;
    }

    private static GameObject BuildGuidedCompletionPanel(Scene scene, Camera cam,
        out UIFollowPlayer follow, out Button doItAgainButton, out Button nextButton, out Button menuButton,
        out TextMeshProUGUI comingSoonLabel)
    {
        Vector3 eye = cam.transform.position;
        Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        const float distance = 1.4f;
        Vector3 pos = eye + fwd * distance;
        Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);

        Canvas canvas = AddWorldCanvas(scene, "Guided Completion Canvas", cam, 760f, 360f, 0.0012f, pos, rot, 18);
        AddUiFollow(canvas, cam, distance, 0f, 0f);
        GameObject anchor = canvas.transform.parent.gameObject;
        follow = anchor.GetComponent<UIFollowPlayer>();
        if (follow == null) follow = anchor.AddComponent<UIFollowPlayer>();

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

    // The warning canvas follows the player with the Warning* offsets above, set on its
    // UIFollowPlayer component at build time. Change them there (or on the
    // "Guided Warning Canvas Anchor" object in the Level01 scene) to move it.
    private static GameObject BuildGuidedWarningPanel(Scene scene, Camera cam,
        out UIFollowPlayer follow, out UIPanelTransition transition,
        out TextMeshProUGUI severityLabel, out TextMeshProUGUI titleLabel, out TextMeshProUGUI bodyLabel,
        out TriangleGraphic triangle, out Image accent,
        out Button troubleshootButton, out TextMeshProUGUI troubleshootLabel, out Button runAnywayButton)
    {
        Vector3 eye = cam.transform.position;
        Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        Vector3 pos = eye + fwd * WarningDistance;
        Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);

        const float w = 660f;
        const float h = 300f;
        Canvas canvas = AddWorldCanvas(scene, "Guided Warning Canvas", cam, w, h, GuideScale, pos, rot, 22);
        AddUiFollow(canvas, cam, WarningDistance, WarningLateral, WarningVertical);
        GameObject anchor = canvas.transform.parent.gameObject;
        follow = anchor.GetComponent<UIFollowPlayer>();
        if (follow == null) follow = anchor.AddComponent<UIFollowPlayer>();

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

        // Keep the shop panel in front of the player the whole time it is open.
        Transform shopPanel = FindSceneTransformByName(lab, "ShopPanel");
        if (shopPanel != null)
        {
            UIFollowPlayer shopFollow = shopPanel.GetComponent<UIFollowPlayer>();
            if (shopFollow == null) shopFollow = shopPanel.gameObject.AddComponent<UIFollowPlayer>();
            SetRef(shopFollow, "playerHead", cam.transform);
            SetProp(shopFollow, "distance", 1.0f);
            SetProp(shopFollow, "lateralOffset", 0f);
            SetProp(shopFollow, "verticalOffset", 0f);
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
