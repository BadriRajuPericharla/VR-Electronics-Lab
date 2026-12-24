using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Central scene routing for the OpenLab VR menu flow.
/// Scene names must match the scenes enabled in Build Settings.
/// Every load goes through the persistent LoadingOverlay (async load + spinner).
/// </summary>
public static class SceneNavigator
{
    public const string MainMenuScene = "MainMenu";
    public const string LevelSelectScene = "LevelSelect";
    public const string SandboxScene = "Lab";
    public const string Level01Scene = "Level01";

    public static void LoadMainMenu() => Load(MainMenuScene);
    public static void LoadLevelSelect() => Load(LevelSelectScene);
    public static void LoadSandbox() => Load(SandboxScene);
    public static void LoadLevel01() => Load(Level01Scene);

    public static void Load(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return;
        if (LoadingOverlay.IsLoading) return;

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"[SceneNavigator] Scene '{sceneName}' is not in Build Settings.");
            return;
        }

        if (SceneManager.GetActiveScene().name == sceneName) return;

        LoadingOverlay.LoadScene(sceneName);
    }

    public static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
