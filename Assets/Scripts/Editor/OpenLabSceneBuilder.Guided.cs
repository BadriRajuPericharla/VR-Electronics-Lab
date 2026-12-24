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
    private const float GuideCanvasW = 1320f;
    private const float GuideCanvasH = 940f;
    private const float GuideDistance = 1.75f;
    private const float GuideLateralOffset = -0.74f;
    private const float GuideVerticalOffset = 0.02f;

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
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Guided Learning Canvas") Object.DestroyImmediate(root);
            }

            // Esc must back out to the gallery here, not to the main hub. The plaque's click still works.
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != "Hub Shortcut Controller") continue;
                HubShortcutController hub = root.GetComponent<HubShortcutController>();
                if (hub != null) SetProp(hub, "escapeReturnsToMenu", false);
            }

            // Cooler accent lighting so the guided room reads differently from the sandbox lab.
            TintLabLighting(scene, new Color(0.80f, 0.90f, 1.0f, 1f), 0.92f);

            Camera cam = FindSceneCamera(scene);
            if (cam == null) throw new System.InvalidOperationException("Level01 has no camera.");

            // A subtle cool hologram ring above the bench area marks the guided lab.
            BuildGuidedAccent(scene);

            // Build the world-space coach panel to the left of the player's initial view of the breadboard.
            Vector3 eye = cam.transform.position;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            Vector3 panelPos = eye + fwd * GuideDistance + right * GuideLateralOffset + Vector3.up * GuideVerticalOffset;
            Quaternion panelRot = Quaternion.LookRotation(panelPos - eye, Vector3.up);

            Canvas canvas = AddWorldCanvas(scene, "Guided Learning Canvas", cam, GuideCanvasW, GuideCanvasH, 0.00112f, panelPos, panelRot, 12);
            AddUiFollow(canvas, cam, GuideDistance, GuideLateralOffset, GuideVerticalOffset);
            Transform cr = canvas.transform;

            // Panel shell.
            NewImage("Guided Panel", cr, 20f, -20f, 1280f, 900f, "ui_panel", Color.white, true, true);

            // Header.
            AddIconDisc(cr, 46f, -42f, 86f, "icon_disc_amber", "icon_guided", 48f);
            NewText("Overline", cr, 150f, -44f, 720f, 24f, "EXPERIMENT 01  /  GUIDED MODE", 17f, ColAmber, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 7f);
            NewText("Title", cr, 148f, -66f, 820f, 54f, "Light the LED safely", 41f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, false);

            Image guidedPill = NewImage("Mode Pill", cr, 1042f, -52f, 194f, 42f, "pill_amber_outline", Color.white, true);
            TextMeshProUGUI guidedPillLabel = NewText("Label", guidedPill.transform, 0f, 0f, 194f, 42f, "GUIDED", 18f, ColAmber, TextAlignmentOptions.Center, FontStyles.Bold, false, 0f, 5f);
            StretchCenter(guidedPillLabel, 42f);
            AddDivider(cr, 46f, -134f, 1188f, 2f, new Color(0.85f, 0.64f, 0.36f, 0.38f));

            // ---- Instructions column (toggleable) ----
            RectTransform instructionsContent = NewRect("Instructions Content", cr, 0f, 0f, GuideCanvasW, GuideCanvasH);

            NewText("Mission Label", instructionsContent, 48f, -148f, 500f, 26f, "YOUR MISSION", 18f, ColCyan, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 7f);
            NewText("Mission Text", instructionsContent, 48f, -178f, 836f, 62f, "Make the LED glow without burning it out. A series resistor limits the current - build the loop on the breadboard and watch the live status panel.", 21f, ColSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 3f);

            BuildGuideStep(instructionsContent, 48f, -246f, 1, "Place the parts",
                "Spawn a 5V battery, a 330 ohm resistor and a red LED from the shop, then place them on the breadboard.");
            BuildGuideStep(instructionsContent, 48f, -324f, 2, "Wire the series loop",
                "Connect 5V+ to the resistor, resistor to the LED anode, then LED cathode to GND. One loop, no shortcuts.");
            BuildGuideStep(instructionsContent, 48f, -402f, 3, "Check the current limit",
                "A 330 ohm resistor keeps the LED near 9 mA at 5V - safely below its 30 mA limit. Keep resistor and LED in series.");
            BuildGuideStep(instructionsContent, 48f, -480f, 4, "Confirm the glow",
                "The live status panel turns green as soon as the LED is glowing. If it stays dark, check battery polarity and LED direction.");

            // Safety callout.
            NewImage("Safety Panel", instructionsContent, 48f, -572f, 838f, 96f, "ui_panel_inset", Color.white, true);
            AddIconDisc(instructionsContent, 64f, -594f, 50f, "icon_disc_amber", "icon_bolt", 28f);
            NewText("Safety Heading", instructionsContent, 128f, -586f, 480f, 24f, "SAFETY CHECK", 17f, ColAmber, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 5f);
            NewText("Safety Copy", instructionsContent, 128f, -610f, 730f, 50f, "Never wire the LED straight across the 5V source. Without the resistor it draws too much current and will burn out.", 18f, ColAmberSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 2f);

            // Extra quick reference under the safety note.
            NewText("Quick Reference", instructionsContent, 48f, -690f, 838f, 86f,
                "<b><color=#85DEFF>QUICK CHECK</color></b>   Red LED forward voltage ~ 2 V   |   330 ohm at 5 V   |   Current ~ 9 mA\nIf the LED is blown, delete it, spawn a fresh one and rebuild the loop with the resistor in series.",
                18f, ColMuted, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 4f);

            // Shown only while instructions are hidden.
            TextMeshProUGUI hiddenNote = NewText("Instructions Hidden Note", cr, 48f, -310f, 600f, 120f,
                "Instructions hidden.\nUse the toggle below to bring the steps back.", 25f, ColMuted, TextAlignmentOptions.TopLeft, FontStyles.Italic, true, 6f);
            hiddenNote.gameObject.SetActive(false);

            // ---- Live status column ----
            NewImage("Status Panel", cr, 912f, -148f, 322f, 478f, "ui_panel_inset", Color.white, true);
            NewText("Status Label", cr, 936f, -168f, 280f, 26f, "LIVE STATUS", 18f, ColCyan, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 7f);

            Image statusDisc = NewImage("Status Disc", cr, 1034f, -208f, 96f, 96f, "icon_disc_cyan", Color.white, false);
            Image statusIcon = NewImageSprite("Status Icon", statusDisc.transform, 23f, -23f, 50f, 50f, "icon_led", new Color(0.72f, 0.80f, 0.88f, 1f));

            TextMeshProUGUI statusLabel = NewText("Status Text", cr, 934f, -322f, 296f, 112f,
                "Waiting for your circuit...\nStatus updates automatically when an LED glows or fails.", 20f, ColSoft, TextAlignmentOptions.Top, FontStyles.Normal, true, 4f);
            statusLabel.alignment = TextAlignmentOptions.Top;

            AddDivider(cr, 936f, -442f, 274f, 1.5f, new Color(0.42f, 0.56f, 0.70f, 0.30f));
            NewText("Auto Check Heading", cr, 936f, -458f, 276f, 24f, "AUTO-CHECK", 16f, ColFaint, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 5f);
            NewText("Auto Check Copy", cr, 936f, -482f, 276f, 64f, "Watches every LED in the room and updates the moment one is glowing or blown.", 17f, ColMuted, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 3f);
            NewText("Goal Copy", cr, 936f, -554f, 276f, 52f, "Goal: LED glowing, not blown.", 18f, ColGreen, TextAlignmentOptions.TopLeft, FontStyles.Bold, true, 2f);

            NewText("Status Tip", cr, 920f, -646f, 322f, 150f,
                "<b><color=#8FD8FF>TROUBLESHOOTING</color></b>\nLED stays dark? Check battery polarity, LED direction and that all legs sit in the right breadboard rows.\nLED blown? Remove it, spawn a new LED and keep the 330 ohm resistor in series.",
                17f, ColMuted, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 4f);

            // ---- Footer ----
            AddDivider(cr, 46f, -812f, 1188f, 2f, new Color(0.42f, 0.56f, 0.70f, 0.34f));

            Button toggleButton = NewButton("Toggle Instructions Button", cr, 46f, -846f, 360f, 62f, "ui_btn_ghost", Color.white);
            NewImageSprite("Toggle Icon", toggleButton.transform, 22f, -18f, 26f, 26f, "icon_info", ColCyanSoft);
            TextMeshProUGUI toggleLabel = NewText("Toggle Label", toggleButton.transform, 60f, -18f, 280f, 30f, "Instructions: ON", 21f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, false);

            Button backButton = NewButton("Back To Gallery Button", cr, 1004f, -846f, 230f, 62f, "ui_btn_primary", Color.white);
            NewImageSprite("Back Icon", backButton.transform, 22f, -18f, 26f, 26f, "icon_back", Color.white);
            NewText("Back Label", backButton.transform, 56f, -18f, 164f, 30f, "BACK TO GALLERY", 18f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, false, 0f, 1f);

            // ---- Controller ----
            GameObject controllerGo = new GameObject("Guided Controller");
            SceneManager.MoveGameObjectToScene(controllerGo, scene);
            GuidedLevelController logic = controllerGo.AddComponent<GuidedLevelController>();
            AudioSource audio = AddUiAudio(controllerGo);

            SetRef(logic, "instructionsContent", instructionsContent.gameObject);
            SetRef(logic, "instructionsHiddenNote", hiddenNote.gameObject);
            SetRef(logic, "toggleInstructionsButton", toggleButton);
            SetRef(logic, "toggleInstructionsLabel", toggleLabel);
            SetRef(logic, "backToGalleryButton", backButton);
            SetRef(logic, "statusLabel", statusLabel);
            SetRef(logic, "statusIcon", statusIcon);
            SetProp(logic, "statusCheckInterval", 0.35f);
            SetRef(logic, "uiAudio", audio);
            SetRef(logic, "clickClip", LoadClip(SoundsDir + "/UI-Btn_Click.mp3"));
            SetRef(logic, "completeClip", LoadClip(SoundsDir + "/UI_LevelComplete.wav"));

            hiddenNote.gameObject.SetActive(false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, Level01Path);
            Log("Level01 scene saved");
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void BuildGuideStep(Transform parent, float x, float y, int number, string heading, string body)
    {
        Image disc = NewImage($"Step {number} Disc", parent, x, y - 2f, 46f, 46f, "icon_disc_cyan", Color.white, false);
        TextMeshProUGUI num = NewText("Number", disc.transform, 0f, 0f, 46f, 46f, number.ToString(), 21f, ColCyan, TextAlignmentOptions.Center, FontStyles.Bold, false);
        StretchCenter(num, 46f);

        NewText($"Step {number} Heading", parent, x + 60f, y, 770f, 30f, heading, 23f, ColWhite, TextAlignmentOptions.TopLeft, FontStyles.Bold, false);
        NewText($"Step {number} Body", parent, x + 60f, y - 28f, 772f, 44f, body, 18f, ColSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 2f);
    }

    private static void TintLabLighting(Scene scene, Color tint, float intensityScale)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Light light in root.GetComponentsInChildren<Light>(true))
            {
                if (light.type == LightType.Directional || light.name == "Light" || light.name == "Light 2" || light.name == "Directional Light")
                {
                    // Only touch the room's white key lights, not colored component glows.
                    Color c = light.color;
                    if (c.r > 0.7f && c.g > 0.7f && c.b > 0.7f)
                    {
                        light.color = new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, c.a);
                        light.intensity *= intensityScale;
                    }
                }
            }
        }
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

    private static void BuildGuidedAccent(Scene scene)
    {
        // A cool cyan "coach ring" in the upper corner of the lab to mark the guided room.
        Transform accent = AddGroup(scene, "Guided Room Accent", null, new Vector3(-2.35f, 3.20f, 0.95f), new Vector3(90f, 0f, 0f));
        GameObject ring = AddMesh(scene, "Guided Accent Ring", _torusThin, accent, Vector3.zero, Quaternion.identity, new Vector3(0.82f, 0.82f, 0.82f), _emCyan);
        ring.AddComponent<HoloSpin>().Configure(new Vector3(0f, 8f, 0f));
        AddMesh(scene, "Guided Accent Inner", _torusBead, accent, Vector3.zero, Quaternion.Euler(0f, 0f, 35f), new Vector3(0.46f, 0.46f, 0.46f), _emBlue).AddComponent<HoloSpin>().Configure(new Vector3(0f, -14f, 0f));

        AddPointLight(scene, "Guided Cool Fill", null, new Vector3(-3.0f, 2.9f, 0.7f), new Color(0.42f, 0.72f, 1.0f), 1.5f, 5.5f);
        AddPointLight(scene, "Guided Cool Rim", null, new Vector3(-1.6f, 2.8f, 1.5f), new Color(0.50f, 0.62f, 1.0f), 1.2f, 4.5f);
    }

    // ------------------------------------------------------------------ Sandbox Lab controller menu shortcut + delete label

    private static void BuildLabHub(Scene lab)
    {
        Log("Adding controller menu shortcut to Sandbox Lab");
        SceneManager.SetActiveScene(lab);

        Camera cam = FindSceneCamera(lab);
        if (cam == null) throw new System.InvalidOperationException("Lab scene has no camera.");

        // Rebuild-safe: remove old floating hub plaque objects (the menu no longer floats in the lab).
        RemoveRootIfExists(lab, "Hub Shortcut Controller");
        RemoveRootIfExists(lab, "Lab Hub Canvas Anchor");
        foreach (GameObject root in lab.GetRootGameObjects())
        {
            if (root.name == "Lab Hub Canvas") Object.DestroyImmediate(root);
        }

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
}
