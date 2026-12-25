using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds Assets/Scenes/MainMenu.unity in the simple shop-style UI language:
/// a plain, softly lit studio backdrop and one dark slate panel with four buttons.
/// </summary>
public static partial class OpenLabSceneBuilder
{
    private const float MenuCanvasW = 1400f;
    private const float MenuCanvasH = 900f;

    private static void BuildMainMenuScene()
    {
        Log("Building MainMenu scene");
        Scene scene = CreateEmptyMenuScene("MainMenu");
        SceneManager.SetActiveScene(scene);

        Camera cam = SetupMenuInfrastructure(scene);
        SetupMenuStudio(scene, cam);

        Canvas canvas = AddWorldCanvas(scene, "MainMenuCanvas", cam, MenuCanvasW, MenuCanvasH, 0.0021f,
            new Vector3(0f, cam.transform.position.y, 2.05f), Quaternion.identity, 10);
        // Fixed in the world: the menu is a wall the player walks up to, not a
        // panel glued to their face. No UIFollowPlayer here.
        Transform cr = canvas.transform;

        // ---- Single plain panel ----
        const float pw = 640f, ph = 560f;
        float px = (MenuCanvasW - pw) * 0.5f;
        float py = -(MenuCanvasH - ph) * 0.5f;
        NewImage("Panel", cr, px, py, pw, ph, "flat_panel", Color.white, true, true);

        NewText("Title", cr, px + 40f, py - 30f, pw - 80f, 66f, "OpenLab VR", 50f, ColWhite,
            TextAlignmentOptions.Center, FontStyles.Bold, false);

        float bx = px + 40f;
        float bw = pw - 80f;
        const float bh = 78f, gap = 18f;
        float by = py - 140f;

        Button sandboxButton = AddMenuButton(cr, "Sandbox Lab Button", "Sandbox Lab", bx, by, bw, bh, 30f);
        by -= bh + gap;
        Button guidedButton = AddMenuButton(cr, "Guided Experiments Button", "Guided Experiments", bx, by, bw, bh, 30f);
        by -= bh + gap;
        Button aboutButton = AddMenuButton(cr, "About Button", "About", bx, by, bw, bh, 30f);
        by -= bh + gap;
        Button quitButton = AddMenuButton(cr, "Exit Button", "Exit", px + pw - 40f - 150f, by, 150f, 62f, 27f);

        // ---- About overlay (starts hidden; toggled by MainMenuUI) ----
        GameObject aboutOverlay = BuildSimpleAboutOverlay(cr, out Button closeAboutButton);

        // ---- Controller ----
        GameObject controllerGo = new GameObject("MainMenu Controller");
        SceneManager.MoveGameObjectToScene(controllerGo, scene);
        MainMenuUI menu = controllerGo.AddComponent<MainMenuUI>();
        AudioSource audio = AddUiAudio(controllerGo);

        SetRef(menu, "sandboxButton", sandboxButton);
        SetRef(menu, "guidedButton", guidedButton);
        SetRef(menu, "aboutButton", aboutButton);
        SetRef(menu, "closeAboutButton", closeAboutButton);
        SetRef(menu, "closeAboutTopButton", null);
        SetRef(menu, "quitButton", quitButton);
        SetRef(menu, "aboutOverlay", aboutOverlay);
        SetRef(menu, "uiAudio", audio);
        SetRef(menu, "clickClip", LoadClip(SoundsDir + "/UI-Btn_Click.mp3"));

        aboutOverlay.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, MainMenuPath);
        Log("MainMenu scene saved");
        EditorSceneManager.CloseScene(scene, true);
    }

    private static Button AddMenuButton(Transform parent, string name, string label, float x, float y, float w, float h, float fontSize)
    {
        Button button = NewButton(name, parent, x, y, w, h, "flat_button", Color.white);
        TextMeshProUGUI tmp = NewText("Label", button.transform, 0f, 0f, w, h, label, fontSize, ColWhite,
            TextAlignmentOptions.Center, FontStyles.Normal, false);
        StretchCenter(tmp, h);
        return button;
    }

    private static GameObject BuildSimpleAboutOverlay(Transform canvasRoot, out Button closeButton)
    {
        // Cover the full camera view with the dim layer so the About modal reads like a proper overlay
        // instead of a dim rectangle with visible hard edges inside the world canvas.
        RectTransform root = NewRect("About Overlay", canvasRoot, -350f, 100f, MenuCanvasW + 700f, MenuCanvasH + 200f);
        Image dim = root.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.72f);
        dim.raycastTarget = true;

        const float aw = 820f, ah = 460f;
        // Centre the modal against the original 1400 x 900 canvas inside the oversized dim layer.
        float ax = (MenuCanvasW + 700f - aw) * 0.5f;
        float ay = -(MenuCanvasH + 200f - ah) * 0.5f;
        NewImage("About Panel", root, ax, ay, aw, ah, "flat_panel", Color.white, true, true);

        NewText("Title", root, ax + 40f, ay - 28f, aw - 80f, 60f, "About", 44f, ColWhite,
            TextAlignmentOptions.Center, FontStyles.Bold, false);

        NewText("Body", root, ax + 40f, ay - 112f, aw - 80f, 220f,
            "OpenLab VR is a virtual electronics workbench.\n\nSandbox Lab - free build with every component.\nGuided Experiments - step-by-step experiments on the breadboard.",
            27f, ColSoft, TextAlignmentOptions.TopLeft, FontStyles.Normal, true, 6f);

        closeButton = AddMenuButton(root, "Close Button", "Close", ax + aw - 40f - 160f, ay - ah + 36f + 64f, 160f, 64f, 27f);
        return root.gameObject;
    }
}
