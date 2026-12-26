using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Editor builder for the OpenLab VR menu and guided-experiment flow.
///
/// Run from the menu: OpenLab VR > Rebuild Menu Scenes.
/// It creates / refreshes:
///   Assets/Scenes/MainMenu.unity    (build index 0) - plain studio backdrop, one button panel, About overlay
///   Assets/Scenes/LevelSelect.unity               - plain studio backdrop, 10 experiment tiles (Exp 01 open, Exp 02-10 locked)
///   Assets/Scenes/Level01.unity                   - Sandbox Lab copy + Guided Experiment 01 HUD
/// and gives the existing Assets/Scenes/Lab.unity a controller Menu-button / M-key return shortcut.
///
/// The builder never enters Play mode.
/// </summary>
public static partial class OpenLabSceneBuilder
{
    private const string ScenesDir = "Assets/Scenes";
    private const string MenuArtDir = "Assets/Art/Menu UI";
    private const string GeneratedDir = "Assets/Art/Menu Generated";
    private const string MatDir = "Assets/Materials/OpenLab";
    private const string SoundsDir = "Assets/Sounds";

    private const string LabScenePath = "Assets/Scenes/Lab.unity";
    private const string MainMenuPath = "Assets/Scenes/MainMenu.unity";
    private const string LevelSelectPath = "Assets/Scenes/LevelSelect.unity";
    private const string Level01Path = "Assets/Scenes/Level01.unity";
    private const string SimulatorPrefabPath = "Assets/Samples/XR Interaction Toolkit/2.6.5/XR Device Simulator/XR Device Simulator.prefab";

    private static Scene _labScene;

    [MenuItem("OpenLab VR/Rebuild Menu Scenes")]
    public static void BuildAll()
    {
        Debug.Log("[OpenLabBuilder] Build started");
        if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("OpenLabBuilder must run in Edit mode. Exit Play mode first.");

        _labScene = SceneManager.GetSceneByPath(LabScenePath);
        bool labWasLoaded = _labScene.IsValid() && _labScene.isLoaded;
        if (!labWasLoaded)
        {
            _labScene = EditorSceneManager.OpenScene(LabScenePath, OpenSceneMode.Additive);
        }
        if (_labScene.isDirty)
            throw new InvalidOperationException("The Lab scene has unsaved changes. Save or discard them before rebuilding the menus.");

        Scene originalActive = SceneManager.GetActiveScene();

        try
        {
            PrepareSprites();
            PrepareMaterials();
            PrepareMeshes();

            BuildMainMenuScene();
            BuildLevelSelectScene();
            BuildLabHub(_labScene);
            BuildLevel01Scene();

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainMenuPath, true),
                new EditorBuildSettingsScene(LevelSelectPath, true),
                new EditorBuildSettingsScene(LabScenePath, true),
                new EditorBuildSettingsScene(Level01Path, true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (_labScene.IsValid() && _labScene.isLoaded)
                SceneManager.SetActiveScene(_labScene);

            Debug.Log("[OpenLabBuilder] Build completed successfully");
        }
        catch (Exception e)
        {
            Debug.LogError("[OpenLabBuilder] Build failed: " + e);
            throw;
        }
    }

    // ------------------------------------------------------------------ scene / rig setup

    private static Scene CreateEmptyMenuScene(string name)
    {
        // A previously aborted build can leave an untitled generated scene open; additive NewScene
        // refuses to run while one exists. Discard it only when it is clearly our own half-built scene.
        foreach (Scene loaded in SceneManager.GetAllScenes())
        {
            if (!loaded.isLoaded || !string.IsNullOrEmpty(loaded.path)) continue;
            bool generatedName = string.IsNullOrEmpty(loaded.name) || loaded.name == "MainMenu" || loaded.name == "LevelSelect" || loaded.name == "Level01";
            GameObject[] untitledRoots = loaded.GetRootGameObjects();
            bool generatedRoots = untitledRoots.Length == 0 || untitledRoots.All(r => r != null && (
                r.name == "XR Origin (XR Rig)" || r.name == "XR Interaction Manager" || r.name == "EventSystem" ||
                r.name == "XR Device Simulator" || r.name == "Menu Safety Floor" || r.name == "Menu Ground"));
            if (generatedName && generatedRoots) EditorSceneManager.CloseScene(loaded, true);
        }

        // If an older copy of this generated scene is open, close it first so saving the fresh
        // build over its asset can never collide with an already-loaded scene.
        Scene existing = SceneManager.GetSceneByPath(ScenesDir + "/" + name + ".unity");
        if (existing.IsValid() && existing.isLoaded)
            EditorSceneManager.CloseScene(existing, true);

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        return scene;
    }

    private static GameObject FindLabRoot(string name)
    {
        foreach (GameObject root in _labScene.GetRootGameObjects())
            if (root.name == name) return root;
        return null;
    }

    private static GameObject CloneLabRoot(Scene target, string name)
    {
        GameObject source = FindLabRoot(name);
        if (source == null) throw new InvalidOperationException($"Lab scene is missing the root object '{name}'.");
        SceneManager.SetActiveScene(target);
        GameObject clone = UnityEngine.Object.Instantiate(source);
        clone.name = name;
        if (clone.scene != target) SceneManager.MoveGameObjectToScene(clone, target);
        return clone;
    }

    private static void RemoveRootIfExists(Scene scene, string name)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root != null && root.name == name) UnityEngine.Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// Gives the MainMenu / LevelSelect scenes a fresh copy of the Lab's XR rig, interaction manager,
    /// EventSystem and XR Device Simulator, positioned at the origin facing +Z.
    /// </summary>
    private static Camera SetupMenuInfrastructure(Scene scene)
    {
        SceneManager.SetActiveScene(scene);

        GameObject manager = CloneLabRoot(scene, "XR Interaction Manager");
        manager.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        GameObject eventSystem = CloneLabRoot(scene, "EventSystem");
        eventSystem.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        GameObject rig = CloneLabRoot(scene, "XR Origin (XR Rig)");
        // Lift the rig so the simulator eye sits at a natural 1.62 m above the menu floor (y = 0).
        rig.transform.position = new Vector3(0f, 0.5f, 0f);
        rig.transform.rotation = Quaternion.identity;
        rig.transform.localScale = Vector3.one;

        // The menu scenes have no room geometry, so keep the player planted: the Lab rig carries a
        // gravity-driven Continuous Move Provider which would otherwise drop the player forever.
        foreach (ActionBasedContinuousMoveProvider move in rig.GetComponentsInChildren<ActionBasedContinuousMoveProvider>(true))
            SetProp(move, "m_UseGravity", false);

        // Invisible safety floor at the CharacterController's sole, so gravity can never drop the player.
        CharacterController controller = rig.GetComponent<CharacterController>();
        float controllerBottom = controller != null ? controller.center.y - controller.height * 0.5f : 0f;
        float floorTop = rig.transform.position.y + controllerBottom;
        GameObject floor = new GameObject("Menu Safety Floor");
        if (floor.scene != scene) SceneManager.MoveGameObjectToScene(floor, scene);
        floor.transform.position = new Vector3(0f, floorTop - 0.1f, 0f);
        BoxCollider floorCollider = floor.AddComponent<BoxCollider>();
        floorCollider.size = new Vector3(40f, 0.2f, 40f);

        GameObject simulatorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SimulatorPrefabPath);
        if (simulatorPrefab == null)
            throw new InvalidOperationException("XR Device Simulator prefab not found: " + SimulatorPrefabPath);
        GameObject simulator = PrefabUtility.InstantiatePrefab(simulatorPrefab, scene) as GameObject;
        if (simulator != null)
        {
            simulator.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        Camera cam = rig.GetComponentInChildren<Camera>(true);
        if (cam == null) throw new InvalidOperationException("XR rig has no camera for scene " + scene.name);
        return cam;
    }

    /// <summary>
    /// Gives MainMenu / LevelSelect a calm, minimal studio room around the UI:
    /// a matte floor and walls plus soft key/fill lighting. This keeps the scene simple
    /// (no props or interaction) while making controllers/hands clearly visible.
    /// </summary>
    private static void SetupMenuStudio(Scene scene, Camera cam)
    {
        SceneManager.SetActiveScene(scene);
        RemoveRootIfExists(scene, "Menu Studio");

        Transform studio = AddGroup(scene, "Menu Studio", null);

        // Matte room shell. Floor top is at y = 0; the rig's eye sits at 1.62 m.
        AddPrimitive(scene, PrimitiveType.Cube, "Studio Floor", studio,
            new Vector3(0f, -0.10f, 0f), Quaternion.identity, new Vector3(15f, 0.20f, 15f), _menuRoomFloor);
        AddPrimitive(scene, PrimitiveType.Cube, "Studio Back Wall", studio,
            new Vector3(0f, 2.5f, 3.7f), Quaternion.identity, new Vector3(15f, 5f, 0.2f), _menuRoomWall);
        AddPrimitive(scene, PrimitiveType.Cube, "Studio Left Wall", studio,
            new Vector3(-7.4f, 2.5f, -2.5f), Quaternion.identity, new Vector3(0.2f, 5f, 12.4f), _menuRoomWall);
        AddPrimitive(scene, PrimitiveType.Cube, "Studio Right Wall", studio,
            new Vector3(7.4f, 2.5f, -2.5f), Quaternion.identity, new Vector3(0.2f, 5f, 12.4f), _menuRoomWall);
        AddPrimitive(scene, PrimitiveType.Cube, "Studio Rear Wall", studio,
            new Vector3(0f, 2.5f, -8.7f), Quaternion.identity, new Vector3(15f, 5f, 0.2f), _menuRoomWall);

        // Subtle trim strip where the back wall meets the floor.
        AddPrimitive(scene, PrimitiveType.Cube, "Studio Back Trim", studio,
            new Vector3(0f, 0.08f, 3.58f), Quaternion.identity, new Vector3(14.6f, 0.06f, 0.04f), _menuRoomTrim);

        // Soft lighting so controller models and hands stay clearly visible in VR and in the editor.
        Light keyLight = AddDirectionalLight(scene, studio, new Vector3(42f, -28f, 0f),
            new Color(1f, 0.96f, 0.90f), 1.15f, LightShadows.Soft);
        AddPointLight(scene, "Studio Fill Light", studio, new Vector3(0f, 2.35f, 1.25f),
            new Color(0.87f, 0.93f, 1f), 1.15f, 8f);
        AddPointLight(scene, "Studio Hand Fill", studio, new Vector3(0f, 1.95f, -0.15f),
            new Color(0.80f, 0.88f, 1f), 0.85f, 5f);

        RenderSettings.skybox = null;
        RenderSettings.sun = keyLight;
        RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.40f, 0.44f, 0.50f, 1f);
        RenderSettings.ambientIntensity = 1f;

        foreach (Camera sceneCamera in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (sceneCamera.gameObject.scene != scene) continue;
            sceneCamera.clearFlags = CameraClearFlags.SolidColor;
            sceneCamera.backgroundColor = new Color(0.075f, 0.095f, 0.125f, 1f);
        }
    }

    // ------------------------------------------------------------------ serialized reference helpers

    private static SerializedProperty RequireProp(UnityEngine.Object target, string field)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null) throw new InvalidOperationException($"Field '{field}' was not found on {target.GetType().Name}.");
        return prop;
    }

    private static void SetRef(UnityEngine.Object target, string field, UnityEngine.Object value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null) throw new InvalidOperationException($"Field '{field}' was not found on {target.GetType().Name}.");
        if (prop.propertyType != SerializedPropertyType.ObjectReference)
            throw new InvalidOperationException($"Field '{field}' on {target.GetType().Name} is not an object reference.");
        prop.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetRefList(UnityEngine.Object target, string field, IList values)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null || !prop.isArray) throw new InvalidOperationException($"List field '{field}' was not found on {target.GetType().Name}.");
        prop.arraySize = values.Count;
        for (int i = 0; i < values.Count; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i] as UnityEngine.Object;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetProp(UnityEngine.Object target, string field, bool value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null) throw new InvalidOperationException($"Field '{field}' was not found on {target.GetType().Name}.");
        prop.boolValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetProp(UnityEngine.Object target, string field, float value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null) throw new InvalidOperationException($"Field '{field}' was not found on {target.GetType().Name}.");
        prop.floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetProp(UnityEngine.Object target, string field, Color value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null) throw new InvalidOperationException($"Field '{field}' was not found on {target.GetType().Name}.");
        prop.colorValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetString(UnityEngine.Object target, string field, string value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null) throw new InvalidOperationException($"Field '{field}' was not found on {target.GetType().Name}.");
        prop.stringValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Log(string message)
    {
        Debug.Log("[OpenLabBuilder] " + message);
    }
}
