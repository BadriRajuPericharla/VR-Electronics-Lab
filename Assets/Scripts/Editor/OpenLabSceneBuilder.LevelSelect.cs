using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds Assets/Scenes/LevelSelect.unity in the simple shop-style UI language:
/// a pure black backdrop, one dark slate panel, a 5 x 2 grid of experiment tiles
/// (Experiment 01 open, Experiments 02-10 locked) and a single status line.
/// </summary>
public static partial class OpenLabSceneBuilder
{
    private const float LevelsCanvasW = 1700f;
    private const float LevelsCanvasH = 900f;

    private const string IdleStatusText = "Complete Experiment 01 to unlock the remaining experiments.";

    private static readonly Color ColPanelLine = new Color(0.24f, 0.28f, 0.33f, 1f);
    private static readonly Color ColLockGrey = new Color(0.50f, 0.55f, 0.61f, 1f);

    private static void BuildLevelSelectScene()
    {
        Log("Building LevelSelect scene");
        Scene scene = CreateEmptyMenuScene("LevelSelect");
        SceneManager.SetActiveScene(scene);

        Camera cam = SetupMenuInfrastructure(scene);
        ClearToBlackVoid();

        Canvas canvas = AddWorldCanvas(scene, "LevelSelectCanvas", cam, LevelsCanvasW, LevelsCanvasH, 0.0019f,
            new Vector3(0f, cam.transform.position.y, 2.2f), Quaternion.identity, 10);
        Transform cr = canvas.transform;

        // ---- Panel shell ----
        const float pw = 1180f, ph = 640f;
        float px = (LevelsCanvasW - pw) * 0.5f;
        float py = -(LevelsCanvasH - ph) * 0.5f;
        NewImage("Panel", cr, px, py, pw, ph, "flat_panel", Color.white, true, true);

        // ---- Header ----
        NewText("Title", cr, px + 34f, py - 24f, 760f, 62f, "Select Experiment", 46f, ColWhite,
            TextAlignmentOptions.TopLeft, FontStyles.Bold, false);
        Button backButton = AddMenuButton(cr, "Back Button", "Back", px + pw - 34f - 150f, py - 26f, 150f, 56f, 27f);
        AddDivider(cr, px + 34f, py - 96f, pw - 68f, 1.5f, ColPanelLine);

        // ---- 5 x 2 grid of experiment tiles ----
        const float tileW = 200f, tileH = 170f, gapX = 20f, gapY = 18f;
        float startX = px + 50f;
        float startY = py - 116f;

        Button experimentOneButton = BuildUnlockedTile(cr, "Experiment 01 Tile", 1, "Light the LED safely", startX, startY, tileW, tileH);

        var lockedButtons = new List<Button>(9);
        for (int i = 0; i < 9; i++)
        {
            int number = i + 2;
            int col = (i + 1) % 5;
            int row = (i + 1) / 5;
            float x = startX + col * (tileW + gapX);
            float y = startY - row * (tileH + gapY);
            lockedButtons.Add(BuildLockedTile(cr, $"Experiment {number:00} Locked Tile", number, x, y, tileW, tileH));
        }

        // ---- Single status line (always visible; locked clicks update it briefly) ----
        TextMeshProUGUI statusLabel = NewText("Status Label", cr, px + 50f, py - 566f, pw - 100f, 36f, IdleStatusText, 24f, ColMuted,
            TextAlignmentOptions.Center, FontStyles.Normal, false);
        GameObject statusObject = statusLabel.gameObject;

        // ---- Controller ----
        GameObject controllerGo = new GameObject("LevelSelect Controller");
        SceneManager.MoveGameObjectToScene(controllerGo, scene);
        LevelSelectUI logic = controllerGo.AddComponent<LevelSelectUI>();
        AudioSource audio = AddUiAudio(controllerGo);

        SetRef(logic, "experimentOneButton", experimentOneButton);
        SetRef(logic, "backButton", backButton);
        SetRefList(logic, "lockedLevelButtons", lockedButtons);
        SetRef(logic, "toastObject", statusObject);
        SetRef(logic, "toastLabel", statusLabel);
        SetProp(logic, "toastDuration", 3f);
        SetProp(logic, "keepToastVisible", true);
        SetString(logic, "idleToastText", IdleStatusText);
        SetRef(logic, "uiAudio", audio);
        SetRef(logic, "clickClip", LoadClip(SoundsDir + "/UI-Btn_Click.mp3"));
        SetRef(logic, "lockedClip", LoadClip(SoundsDir + "/UI_Locked.wav"));

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, LevelSelectPath);
        Log("LevelSelect scene saved");
        EditorSceneManager.CloseScene(scene, true);
    }

    private static Button BuildUnlockedTile(Transform parent, string name, int number, string subtitle, float x, float y, float w, float h)
    {
        Button button = NewButton(name, parent, x, y, w, h, "flat_tile_active", Color.white);
        NewText("Title", button.transform, 8f, -40f, w - 16f, 34f, $"Experiment {number:00}", 23f, ColWhite,
            TextAlignmentOptions.Center, FontStyles.Bold, false);
        NewText("Subtitle", button.transform, 12f, -78f, w - 24f, 58f, subtitle, 18f, ColCyanSoft,
            TextAlignmentOptions.Top, FontStyles.Normal, true);
        return button;
    }

    private static Button BuildLockedTile(Transform parent, string name, int number, float x, float y, float w, float h)
    {
        Button button = NewButton(name, parent, x, y, w, h, "flat_tile", Color.white);

        const float lockSize = 42f;
        NewImageSprite("Lock", button.transform, (w - lockSize) * 0.5f, -22f, lockSize, lockSize, "icon_lock", ColLockGrey);
        NewText("Label", button.transform, 0f, -74f, w, 34f, $"Experiment {number:00}", 23f, ColSoft,
            TextAlignmentOptions.Center, FontStyles.Normal, false);
        NewText("State", button.transform, 0f, -108f, w, 28f, "Locked", 17f, ColFaint,
            TextAlignmentOptions.Center, FontStyles.Normal, false);

        return button;
    }
}
