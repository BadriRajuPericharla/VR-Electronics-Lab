using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Small editor conveniences for the resistor burnout VFX. Everything here is
/// optional: the effect already runs when ResistorThermalVFX is on an object.
/// </summary>
public static class ResistorBurnTools
{
    private const string MaterialPath = "Assets/Materials/Components/Resistor/ResistorBurn_Mat.mat";
    private const string TestMaterialPath = "Assets/Materials/Components/Resistor/ResistorBurn_TestCapsule.mat";
    private const string PrefabPath = "Assets/Prefabs/Components/Resistor.prefab";
    private const string ScenePath = "Assets/Scenes/ResistorBurnTest.unity";

    private static readonly Vector3 TestPosition = new Vector3(0f, 0.12f, 0.4f);

    [MenuItem("Tools/Resistor Burn VFX/Add Test Resistor To Open Scene", priority = 10)]
    public static void AddTestResistorToOpenScene()
    {
        Material shared = LoadBurnMaterial();
        if (shared == null) return;

        BuildTestResistor(shared, TestPosition);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Selection.activeGameObject = GameObject.Find("TestResistor");

        Debug.Log("[ResistorBurn] Added TestResistor. Press Play and drag the 'Overheat Ratio' slider on ResistorThermalVFX.");
    }

    [MenuItem("Tools/Resistor Burn VFX/Create Test Scene", priority = 11)]
    public static void CreateTestScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Material shared = LoadBurnMaterial();
        if (shared == null) return;

        UnityEngine.SceneManagement.Scene scene =
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.06f, 0.065f, 0.075f);
        cameraObject.transform.position = new Vector3(0.22f, 0.17f, 0.16f);
        cameraObject.transform.LookAt(TestPosition);

        var lightObject = new GameObject("Directional Light");
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.15f;
        light.color = new Color(1f, 0.96f, 0.9f);
        lightObject.transform.rotation = Quaternion.Euler(48f, -34f, 0f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = new Vector3(0f, 0f, 0.4f);
        ground.transform.localScale = new Vector3(0.4f, 1f, 0.4f);
        ground.GetComponent<MeshRenderer>().sharedMaterial =
            AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");

        BuildTestResistor(shared, TestPosition);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();

        Debug.Log($"[ResistorBurn] Test scene saved to {ScenePath}. Press Play and drag 'Overheat Ratio'.");
    }

    [MenuItem("Tools/Resistor Burn VFX/Ensure Resistor Prefab Wiring", priority = 30)]
    public static void EnsureResistorPrefabWiring()
    {
        Material material = LoadBurnMaterial();
        if (material == null) return;

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        if (root == null)
        {
            Debug.LogError($"[ResistorBurn] Could not load {PrefabPath}.");
            return;
        }

        try
        {
            var renderer = root.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                Material[] materials = renderer.sharedMaterials;
                if (materials.Length == 0) materials = new Material[1];
                materials[0] = material;
                renderer.sharedMaterials = materials;
            }
            else
            {
                Debug.LogWarning("[ResistorBurn] The resistor prefab has no MeshRenderer.");
            }

            var vfx = root.GetComponent<ResistorThermalVFX>();
            if (vfx == null) vfx = root.AddComponent<ResistorThermalVFX>();

            vfx.resistor = root.GetComponent<ResisterComponent>();
            vfx.bodyRenderer = renderer;
            vfx.overheatProperty = "_OverheatRatio";
            vfx.charProperty = "_CharAmount";

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[ResistorBurn] Resistor prefab wired: body material + ResistorThermalVFX.");
    }

    // ------------------------------------------------------------------
    private static Material LoadBurnMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
            Debug.LogError($"[ResistorBurn] Missing material at {MaterialPath}.");
        return material;
    }

    private static Material GetTestMaterial(Material shared)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(TestMaterialPath);
        if (material == null)
        {
            material = new Material(shared) { name = "ResistorBurn_TestCapsule" };
            AssetDatabase.CreateAsset(material, TestMaterialPath);
        }

        // The capsule primitive is 2 units tall and 1 unit in radius in object
        // space, so the heat band is measured on its local Y axis.
        material.SetFloat("_HeatLength", 0.9f);
        material.SetFloat("_HeatRadius", 1.3f);
        material.SetVector("_HeatAxis", new Vector4(0f, 1f, 0f, 0f));
        material.SetFloat("_HeatFocus", 1.7f);
        EditorUtility.SetDirty(material);

        return material;
    }

    private static GameObject BuildTestResistor(Material shared, Vector3 position)
    {
        var existing = GameObject.Find("TestResistor");
        if (existing != null) Object.DestroyImmediate(existing);

        var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        go.name = "TestResistor";
        go.transform.position = position;
        go.transform.localScale = new Vector3(0.04f, 0.08f, 0.04f);

        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = GetTestMaterial(shared);

        var vfx = go.AddComponent<ResistorThermalVFX>();
        vfx.resistor = null;
        vfx.bodyRenderer = renderer;
        vfx.overheatRatio = 0f;

        return go;
    }
}
