using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Procedural assets (materials, meshes) and 3D environments for the OpenLab menu scenes.
/// MainMenu  -> "OpenLab Holo-Deck": orbital hub with luminous deck rings, atom hologram, orb and gate.
/// LevelSelect -> "Training Gallery": indigo vault hall with amber-lit columns and experiment pedestals.
/// </summary>
public static partial class OpenLabSceneBuilder
{
    private const string MenuSkyMat = "OpenLab_MenuSky";
    private const string GallerySkyMat = "OpenLab_GallerySky";

    // Shared materials (created once per build).
    private static Material _menuSky, _gallerySky;
    private static Material _menuDeck, _menuMetal, _menuMetalDark, _menuOrbCore;
    private static Material _galleryFloor, _galleryStone, _galleryMetal, _galleryBrass, _galleryRunner;
    private static Material _emCyan, _emCyanDim, _emBlue, _emViolet, _emAmber, _emAmberDim, _emWhite;
    private static Material _menuRoomFloor, _menuRoomWall, _menuRoomTrim;
    private static Material _labSky;

    // Generated meshes.
    private static Mesh _torusUnit, _torusThin, _torusBead, _octaMesh;

    // ------------------------------------------------------------------ asset creation

    private static Material CreateStandard(string name, Color color, float metallic, float smoothness, Color emission, float emissionIntensity = 1f)
    {
        string path = MatDir + "/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader == null || mat.shader.name != "Standard")
        {
            mat.shader = Shader.Find("Standard");
        }

        mat.color = color;
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Glossiness", smoothness);

        if (emission.maxColorComponent > 0.0001f)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission * emissionIntensity);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateSky(string name, Color top, Color horizon, Color bottom, float horizonGlow, float starScale, float starThreshold, float starBrightness, float exposure)
    {
        string path = MatDir + "/" + name + ".mat";
        Shader shader = Shader.Find("Custom/OpenLabSkybox");
        if (shader == null)
            throw new System.InvalidOperationException("Custom/OpenLabSkybox shader was not found. Check the shader for compile errors.");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }

        mat.SetColor("_TopColor", top);
        mat.SetColor("_HorizonColor", horizon);
        mat.SetColor("_BottomColor", bottom);
        mat.SetFloat("_HorizonGlow", horizonGlow);
        mat.SetFloat("_StarScale", starScale);
        mat.SetFloat("_StarThreshold", starThreshold);
        mat.SetFloat("_StarBrightness", starBrightness);
        mat.SetFloat("_Exposure", exposure);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void PrepareMaterials()
    {
        Directory.CreateDirectory(MatDir);
        AssetDatabase.Refresh();

        _menuSky = CreateSky(MenuSkyMat,
            top: new Color(0.006f, 0.012f, 0.040f),
            horizon: new Color(0.035f, 0.115f, 0.255f),
            bottom: new Color(0.004f, 0.008f, 0.020f),
            horizonGlow: 3.4f, starScale: 150f, starThreshold: 0.984f, starBrightness: 1.9f, exposure: 1.0f);

        _gallerySky = CreateSky(GallerySkyMat,
            top: new Color(0.010f, 0.007f, 0.034f),
            horizon: new Color(0.175f, 0.078f, 0.085f),
            bottom: new Color(0.007f, 0.005f, 0.018f),
            horizonGlow: 2.1f, starScale: 120f, starThreshold: 0.987f, starBrightness: 1.35f, exposure: 1.0f);

        // Holo-Deck materials
        _menuDeck = CreateStandard("Menu_Deck", new Color(0.052f, 0.070f, 0.105f), 0.55f, 0.82f, Color.black);
        _menuMetal = CreateStandard("Menu_Metal", new Color(0.085f, 0.115f, 0.160f), 0.85f, 0.74f, Color.black);
        _menuMetalDark = CreateStandard("Menu_MetalDark", new Color(0.032f, 0.044f, 0.068f), 0.80f, 0.62f, Color.black);
        _menuOrbCore = CreateStandard("Menu_OrbCore", new Color(0.025f, 0.060f, 0.110f), 0.55f, 0.86f, new Color(0.10f, 0.42f, 0.80f), 0.65f);

        // Training Gallery materials
        _galleryFloor = CreateStandard("Gallery_Floor", new Color(0.040f, 0.034f, 0.075f), 0.35f, 0.76f, Color.black);
        _galleryStone = CreateStandard("Gallery_Stone", new Color(0.072f, 0.060f, 0.110f), 0.18f, 0.42f, Color.black);
        _galleryMetal = CreateStandard("Gallery_Metal", new Color(0.070f, 0.060f, 0.125f), 0.82f, 0.70f, Color.black);
        _galleryBrass = CreateStandard("Gallery_Brass", new Color(0.55f, 0.38f, 0.15f), 0.90f, 0.64f, Color.black);
        _galleryRunner = CreateStandard("Gallery_Runner", new Color(0.075f, 0.048f, 0.080f), 0.25f, 0.68f, Color.black);

        // Emissive accents
        _emCyan = CreateStandard("Emissive_Cyan", Color.white, 0f, 0.5f, new Color(0.16f, 0.72f, 1.0f), 3.4f);
        _emCyanDim = CreateStandard("Emissive_CyanDim", Color.white, 0f, 0.5f, new Color(0.14f, 0.52f, 0.95f), 1.45f);
        _emBlue = CreateStandard("Emissive_Blue", Color.white, 0f, 0.5f, new Color(0.10f, 0.32f, 1.0f), 2.8f);
        _emViolet = CreateStandard("Emissive_Violet", Color.white, 0f, 0.5f, new Color(0.48f, 0.24f, 1.0f), 2.8f);
        _emAmber = CreateStandard("Emissive_Amber", Color.white, 0f, 0.5f, new Color(1.0f, 0.52f, 0.12f), 3.2f);
        _emAmberDim = CreateStandard("Emissive_AmberDim", Color.white, 0f, 0.5f, new Color(1.0f, 0.48f, 0.12f), 1.4f);
        _emWhite = CreateStandard("Emissive_White", Color.white, 0f, 0.5f, new Color(0.75f, 0.88f, 1.0f), 2.6f);

        // Simple lit studio room used by the menu scenes.
        _menuRoomFloor = CreateStandard("Menu_RoomFloor", new Color(0.20f, 0.23f, 0.27f), 0f, 0.28f, Color.black);
        _menuRoomWall = CreateStandard("Menu_RoomWall", new Color(0.14f, 0.17f, 0.21f), 0f, 0.20f, Color.black);
        _menuRoomTrim = CreateStandard("Menu_RoomTrim", new Color(0.30f, 0.36f, 0.42f), 0f, 0.35f, Color.black);

        // Daytime sky for the Lab / Level01 classroom windows.
        _labSky = CreateSky("OpenLab_LabSky",
            top: new Color(0.22f, 0.46f, 0.78f),
            horizon: new Color(0.72f, 0.84f, 0.95f),
            bottom: new Color(0.55f, 0.62f, 0.66f),
            horizonGlow: 1.1f, starScale: 150f, starThreshold: 0.99999f, starBrightness: 0f, exposure: 1.0f);
    }

    // ------------------------------------------------------------------ mesh builders

    private static Mesh SaveMeshData(string name, Vector3[] vertices, Vector2[] uvs, int[] triangles)
    {
        Directory.CreateDirectory(GeneratedDir);
        string path = GeneratedDir + "/" + name + ".asset";

        Mesh temp = new Mesh();
        temp.name = name;
        temp.vertices = vertices;
        temp.uv = uvs;
        temp.triangles = triangles;
        temp.RecalculateNormals();
        temp.RecalculateBounds();

        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            existing.Clear();
            existing.vertices = vertices;
            existing.uv = uvs;
            existing.triangles = triangles;
            existing.RecalculateNormals();
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(temp);
            return existing;
        }

        AssetDatabase.CreateAsset(temp, path);
        return temp;
    }

    // Annulus in the XZ plane, top face up (+Y).
    private static Mesh SaveRing(string name, float inner, float outer, float startDeg, float endDeg, int segments)
    {
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var t = new List<int>();

        float a0 = startDeg * Mathf.Deg2Rad;
        float a1 = endDeg * Mathf.Deg2Rad;

        // Shared vertices on two radial edges so normals stay smooth all the way round.
        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.Lerp(a0, a1, i / (float)segments);
            float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
            v.Add(new Vector3(cs * inner, 0f, sn * inner));
            v.Add(new Vector3(cs * outer, 0f, sn * outer));

            float u = i / (float)segments;
            uv.Add(new Vector2(u, 0f));
            uv.Add(new Vector2(u, 1f));
        }

        for (int i = 0; i < segments; i++)
        {
            int b = i * 2;
            int ni = b + 2;
            // Clockwise seen from above -> normal +Y.
            t.Add(b); t.Add(ni + 1); t.Add(b + 1);
            t.Add(b); t.Add(ni); t.Add(ni + 1);
        }

        return SaveMeshData(name, v.ToArray(), uv.ToArray(), t.ToArray());
    }

    private static Mesh SaveRing(string name, float inner, float outer, int segments = 96)
        => SaveRing(name, inner, outer, 0f, 360f, segments);

    // A torus in the XZ plane around the Y axis.
    private static Mesh SaveTorus(string name, float minor, int majorSeg = 72, int minorSeg = 10)
    {
        float major = 1f;
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var t = new List<int>();

        for (int i = 0; i <= majorSeg; i++)
        {
            float u = i / (float)majorSeg;
            float theta = u * Mathf.PI * 2f;
            float cosT = Mathf.Cos(theta), sinT = Mathf.Sin(theta);

            for (int j = 0; j <= minorSeg; j++)
            {
                float w = j / (float)minorSeg;
                float phi = w * Mathf.PI * 2f;
                float r = major + minor * Mathf.Cos(phi);
                v.Add(new Vector3(cosT * r, minor * Mathf.Sin(phi), sinT * r));
                uv.Add(new Vector2(u, w));
            }
        }

        int stride = minorSeg + 1;
        for (int i = 0; i < majorSeg; i++)
        {
            for (int j = 0; j < minorSeg; j++)
            {
                int a = i * stride + j;
                int b = (i + 1) * stride + j;
                int c = i * stride + j + 1;
                int d = (i + 1) * stride + j + 1;

                // Outward-facing winding.
                t.Add(a); t.Add(c); t.Add(b);
                t.Add(b); t.Add(c); t.Add(d);
            }
        }

        return SaveMeshData(name, v.ToArray(), uv.ToArray(), t.ToArray());
    }

    private static Mesh SaveOctahedron(string name)
    {
        var v = new[]
        {
            new Vector3(0.5f, 0, 0), new Vector3(-0.5f, 0, 0),
            new Vector3(0, 0.65f, 0), new Vector3(0, -0.65f, 0),
            new Vector3(0, 0, 0.5f), new Vector3(0, 0, -0.5f)
        };
        var uv = new Vector2[v.Length];
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(0.5f, 0.5f);

        int[] t =
        {
            0, 2, 4,  2, 1, 4,  1, 3, 4,  3, 0, 4,
            2, 0, 5,  0, 3, 5,  3, 1, 5,  1, 2, 5
        };
        return SaveMeshData(name, v, uv, t);
    }

    private static void PrepareMeshes()
    {
        _torusUnit = SaveTorus("OpenLab_Torus", 0.030f);
        _torusThin = SaveTorus("OpenLab_TorusThin", 0.011f, 80, 8);
        _torusBead = SaveTorus("OpenLab_TorusBead", 0.050f, 56, 8);
        _octaMesh = SaveOctahedron("OpenLab_Octahedron");
        AssetDatabase.SaveAssets();
    }

    // ------------------------------------------------------------------ scene object helpers

    private static GameObject AddPrimitive(Scene scene, PrimitiveType type, string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale, Material material, bool worldPositionStays = false)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);

        if (go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);
        if (parent != null) go.transform.SetParent(parent, worldPositionStays);
        if (!worldPositionStays && parent == null)
        {
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
        }
        else
        {
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
        }
        go.transform.localScale = scale;

        Renderer r = go.GetComponent<Renderer>();
        if (r != null && material != null) r.sharedMaterial = material;
        return go;
    }

    private static GameObject AddPrimitive(Scene scene, PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 euler, Vector3 scale, Material material)
        => AddPrimitive(scene, type, name, parent, position, Quaternion.Euler(euler), scale, material);

    private static GameObject AddMesh(Scene scene, string name, Mesh mesh, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale, Material material)
    {
        GameObject go = new GameObject(name);
        if (go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = rotation;
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go;
    }

    private static Transform AddGroup(Scene scene, string name, Transform parent, Vector3 position = default, Vector3 euler = default)
    {
        GameObject go = new GameObject(name);
        if (go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(euler);
        return go.transform;
    }

    private static Light AddPointLight(Scene scene, string name, Transform parent, Vector3 position, Color color, float intensity, float range)
    {
        GameObject go = new GameObject(name);
        if (go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        l.renderMode = LightRenderMode.Auto;
        return l;
    }

    private static Light AddDirectionalLight(Scene scene, Transform parent, Vector3 euler, Color color, float intensity, LightShadows shadows)
    {
        GameObject go = new GameObject("Key Light");
        if (go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localRotation = Quaternion.Euler(euler);
        Light l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = color;
        l.intensity = intensity;
        l.shadows = shadows;
        if (shadows != LightShadows.None)
        {
            l.shadowStrength = 0.55f;
            l.shadowBias = 0.04f;
            l.shadowNormalBias = 0.3f;
        }
        return l;
    }

    private static Renderer AddEmissiveBox(Scene scene, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        => AddPrimitive(scene, PrimitiveType.Cube, name, parent, pos, rot, scale, mat).GetComponent<Renderer>();
    // ------------------------------------------------------------------ Lab environment: daytime sky + window glass

    /// <summary>
    /// Gives the Lab / Level01 classroom a daytime sky seen through the windows
    /// and makes the window panes act like glass. Runs as part of BuildLabHub, so
    /// the Level01 copy inherits everything automatically.
    /// </summary>
    private static void BuildLabEnvironment(Scene lab, Camera cam)
    {
        Log("Building lab environment (sky + window glass)");

        // Daytime skybox: soft blue gradient with a pale horizon.
        RenderSettings.skybox = _labSky;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.50f, 0.58f, 0.68f);
        RenderSettings.ambientIntensity = 1.05f;
        RenderSettings.fog = false;

        // Turn the opaque white window panes into glass so the sky shows through.
        foreach (GameObject root in lab.GetRootGameObjects())
        {
            if (root.name != "LabRoom") continue;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null || m.shader == null) continue;
                    if (m.shader.name != "Standard") continue;
                    if (m.name != "MI_Window2" && m.name != "glass") continue;

                    string assetPath = AssetDatabase.GetAssetPath(m);
                    if (string.IsNullOrEmpty(assetPath)) continue; // skip scene-only materials

                    m.SetFloat("_Mode", 3f); // Transparent
                    m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite", 0);
                    m.DisableKeyword("_ALPHATEST_ON");
                    m.EnableKeyword("_ALPHABLEND_ON");
                    m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

                    Color c = m.color;
                    c.a = m.name == "glass" ? 0.22f : 0.16f;
                    m.color = c;

                    if (m.HasProperty("_EmissionColor"))
                    {
                        m.DisableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", Color.black);
                        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                    }

                    EditorUtility.SetDirty(m);
                    changed = true;
                }
                if (changed)
                {
                    r.sharedMaterials = mats;
                    EditorUtility.SetDirty(r);
                }
            }
        }
        AssetDatabase.SaveAssets();
    }


    // ------------------------------------------------------------------ MainMenu: Holo-Deck environment

    private static void BuildHoloDeckEnvironment(Scene scene)
    {
        Log("Building Holo-Deck environment");
        Transform env = AddGroup(scene, "HoloDeck Environment", null);

        // Deck floor: raised circular platform with dark glossy finish.
        AddPrimitive(scene, PrimitiveType.Cylinder, "Deck Floor", env, new Vector3(0f, -0.15f, 0f), Quaternion.identity, new Vector3(9.6f, 0.15f, 9.6f), _menuDeck);
        AddPrimitive(scene, PrimitiveType.Cylinder, "Deck Sub Base", env, new Vector3(0f, -0.34f, 0f), Quaternion.identity, new Vector3(10.1f, 0.10f, 10.1f), _menuMetalDark);

        // Luminous deck rings (top face just above the floor).
        AddMesh(scene, "Deck Ring Rim", SaveRing("Deck_Ring_Rim", 4.50f, 4.60f, 144), env, new Vector3(0f, 0.008f, 0f), Quaternion.identity, Vector3.one, _emBlue);
        AddMesh(scene, "Deck Ring Outer", SaveRing("Deck_Ring_Outer", 3.35f, 3.41f, 128), env, new Vector3(0f, 0.012f, 0f), Quaternion.identity, Vector3.one, _emCyanDim);
        AddMesh(scene, "Deck Ring Mid", SaveRing("Deck_Ring_Mid", 2.08f, 2.15f, 128), env, new Vector3(0f, 0.014f, 0f), Quaternion.identity, Vector3.one, _emBlue);
        AddMesh(scene, "Deck Ring Inner", SaveRing("Deck_Ring_Inner", 1.14f, 1.20f, 96), env, new Vector3(0f, 0.016f, 0f), Quaternion.identity, Vector3.one, _emCyan);

        // Broken accent arcs between the rings.
        AddMesh(scene, "Deck Arc Left A", SaveRing("Deck_Arc_A", 1.52f, 1.58f, 196f, 244f, 28), env, new Vector3(0f, 0.015f, 0f), Quaternion.identity, Vector3.one, _emCyanDim);
        AddMesh(scene, "Deck Arc Right A", SaveRing("Deck_Arc_B", 1.52f, 1.58f, -64f, -16f, 28), env, new Vector3(0f, 0.015f, 0f), Quaternion.identity, Vector3.one, _emCyanDim);
        AddMesh(scene, "Deck Arc Rear", SaveRing("Deck_Arc_C", 2.62f, 2.69f, 116f, 244f, 64), env, new Vector3(0f, 0.014f, 0f), Quaternion.identity, Vector3.one, _emViolet);
        AddMesh(scene, "Deck Arc Front L", SaveRing("Deck_Arc_D", 2.62f, 2.69f, 205f, 235f, 16), env, new Vector3(0f, 0.014f, 0f), Quaternion.identity, Vector3.one, _emCyanDim);

        // Radial ticks around the outer ring.
        Transform ticks = AddGroup(scene, "Deck Ticks", env);
        for (int i = 0; i < 36; i++)
        {
            float deg = i * 10f;
            float rad = deg * Mathf.Deg2Rad;
            bool major = i % 3 == 0;
            Vector3 pos = new Vector3(Mathf.Sin(rad) * (major ? 3.84f : 3.82f), 0.014f, Mathf.Cos(rad) * (major ? 3.84f : 3.82f));
            AddPrimitive(scene, PrimitiveType.Cube, major ? "Tick Major" : "Tick", ticks, pos, Quaternion.Euler(0f, deg, 0f),
                new Vector3(major ? 0.055f : 0.028f, 0.012f, major ? 0.30f : 0.16f), major ? _emCyanDim : _emBlue);
        }

        // Inlaid radial spokes near the rim.
        Transform spokes = AddGroup(scene, "Deck Spokes", env);
        for (int i = 0; i < 8; i++)
        {
            float deg = i * 45f + 22.5f;
            float rad = deg * Mathf.Deg2Rad;
            float r = 4.05f;
            AddPrimitive(scene, PrimitiveType.Cube, "Spoke", spokes,
                new Vector3(Mathf.Sin(rad) * r, 0.012f, Mathf.Cos(rad) * r), Quaternion.Euler(0f, deg, 0f),
                new Vector3(0.035f, 0.012f, 0.62f), _menuMetal);
        }

        // --- Two framing emitter pylons, one on each side of the main panel. ---
        BuildHoloPylon(scene, env, "Holo Pylon L", new Vector3(-1.42f, 0f, 3.05f), -1f, _emCyan);
        BuildHoloPylon(scene, env, "Holo Pylon R", new Vector3(1.42f, 0f, 3.05f), 1f, _emCyan);

        // Background pylons around the deck (visible when turning in VR).
        Vector3[] bgPylons =
        {
            new Vector3(-3.30f, 0f, 1.35f), new Vector3(3.30f, 0f, 1.35f),
            new Vector3(-3.95f, 0f, 3.85f), new Vector3(3.95f, 0f, 3.85f),
            new Vector3(-2.80f, 0f, -3.55f), new Vector3(2.80f, 0f, -3.55f),
            new Vector3(0f, 0f, -4.55f)
        };
        for (int i = 0; i < bgPylons.Length; i++)
            BuildHoloPylon(scene, env, "Deck Beacon " + (i + 1), bgPylons[i], i % 2 == 0 ? -1f : 1f, i % 3 == 0 ? _emViolet : _emBlue, 0.82f);

        // --- Holo gate ring far behind the panel. ---
        Transform gate = AddGroup(scene, "Holo Gate", env, new Vector3(0f, 2.30f, 7.6f), new Vector3(90f, 0f, 0f));
        GameObject gateRing = AddMesh(scene, "Gate Ring", _torusThin, gate, Vector3.zero, Quaternion.identity, new Vector3(3.10f, 3.10f, 3.10f), _emBlue);
        gateRing.AddComponent<HoloSpin>().Configure(new Vector3(0f, 2.2f, 0f));
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f * Mathf.Deg2Rad;
            GameObject marker = AddPrimitive(scene, PrimitiveType.Cube, "Gate Marker " + i, gateRing.transform,
                new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), Quaternion.Euler(0f, 0f, i * 90f),
                new Vector3(0.035f, 0.010f, 0.022f), i % 2 == 0 ? _emCyanDim : _emViolet);
        }
        // Add fixed outer structural hoop in world orientation.
        GameObject gateHoop = AddMesh(scene, "Gate Outer Hoop", _torusUnit, env, new Vector3(0f, 2.30f, 7.72f), Quaternion.Euler(90f, 0f, 0f), new Vector3(3.42f, 3.42f, 3.42f), _menuMetal);

        // Gate support pillars (so the ring feels built into the Holo-Deck).
        AddPrimitive(scene, PrimitiveType.Cube, "Gate Foot L", env, new Vector3(-2.62f, 0.35f, 7.72f), Quaternion.identity, new Vector3(0.34f, 0.70f, 0.52f), _menuMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Gate Foot R", env, new Vector3(2.62f, 0.35f, 7.72f), Quaternion.identity, new Vector3(0.34f, 0.70f, 0.52f), _menuMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Gate Foot Strip L", env, new Vector3(-2.62f, 0.72f, 7.45f), Quaternion.identity, new Vector3(0.10f, 0.035f, 0.03f), _emCyanDim);
        AddPrimitive(scene, PrimitiveType.Cube, "Gate Foot Strip R", env, new Vector3(2.62f, 0.72f, 7.45f), Quaternion.identity, new Vector3(0.10f, 0.035f, 0.03f), _emCyanDim);

        // --- Left hologram: atom emblem hovering over an emitter pad. ---
        Vector3 atomPos = new Vector3(-2.42f, 2.02f, 4.35f);
        Transform atom = AddGroup(scene, "Atom Hologram", env, atomPos);
        AddPrimitive(scene, PrimitiveType.Sphere, "Atom Core", atom, Vector3.zero, Quaternion.identity, new Vector3(0.34f, 0.34f, 0.34f), _emCyan);
        AddMesh(scene, "Atom Ring A", _torusUnit, atom, Vector3.zero, Quaternion.Euler(68f, 0f, 24f), new Vector3(0.80f, 0.80f, 0.80f), _emCyan).AddComponent<HoloSpin>().Configure(new Vector3(0f, 34f, 0f));
        AddMesh(scene, "Atom Ring B", _torusUnit, atom, Vector3.zero, Quaternion.Euler(72f, 60f, -32f), new Vector3(0.80f, 0.80f, 0.80f), _emBlue).AddComponent<HoloSpin>().Configure(new Vector3(0f, -26f, 0f));
        AddMesh(scene, "Atom Ring C", _torusUnit, atom, Vector3.zero, Quaternion.Euler(64f, 120f, 26f), new Vector3(0.66f, 0.66f, 0.66f), _emViolet).AddComponent<HoloSpin>().Configure(new Vector3(0f, 42f, 0f));
        AddMesh(scene, "Atom Outer Halo", _torusThin, atom, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(1.02f, 1.02f, 1.02f), _emCyanDim).AddComponent<HoloSpin>().Configure(new Vector3(0f, 12f, 0f));
        AddPrimitive(scene, PrimitiveType.Sphere, "Atom Electron 1", atom, new Vector3(0.80f, 0f, 0f), Quaternion.identity, new Vector3(0.075f, 0.075f, 0.075f), _emWhite);
        AddPrimitive(scene, PrimitiveType.Sphere, "Atom Electron 2", atom, new Vector3(-0.66f, 0f, 0f), Quaternion.identity, new Vector3(0.065f, 0.065f, 0.065f), _emAmber);

        // Emitter pad below atom.
        AddPrimitive(scene, PrimitiveType.Cylinder, "Atom Emitter Base", env, new Vector3(atomPos.x, 0.08f, atomPos.z), Quaternion.identity, new Vector3(1.34f, 0.08f, 1.34f), _menuMetalDark);
        AddMesh(scene, "Atom Emitter Ring", SaveRing("Deck_Emitter_Ring", 0.48f, 0.56f, 48), env, new Vector3(atomPos.x, 0.17f, atomPos.z), Quaternion.identity, Vector3.one, _emCyanDim);
        AddPrimitive(scene, PrimitiveType.Cylinder, "Atom Emitter Beam", env, new Vector3(atomPos.x, 0.55f, atomPos.z), Quaternion.identity, new Vector3(0.055f, 0.42f, 0.055f), _emCyanDim);

        // --- Right hologram: ringed orb (gyroscope core). ---
        Vector3 orbPos = new Vector3(2.56f, 2.12f, 4.65f);
        Transform orb = AddGroup(scene, "Orb Hologram", env, orbPos);
        AddPrimitive(scene, PrimitiveType.Sphere, "Orb Core", orb, Vector3.zero, Quaternion.identity, new Vector3(1.02f, 1.02f, 1.02f), _menuOrbCore);
        AddMesh(scene, "Orb Ring A", _torusBead, orb, Vector3.zero, Quaternion.Euler(74f, 0f, 18f), new Vector3(0.72f, 0.72f, 0.72f), _emBlue).AddComponent<HoloSpin>().Configure(new Vector3(0f, 30f, 0f));
        AddMesh(scene, "Orb Ring B", _torusUnit, orb, Vector3.zero, Quaternion.Euler(60f, 68f, -28f), new Vector3(0.84f, 0.84f, 0.84f), _emCyan).AddComponent<HoloSpin>().Configure(new Vector3(0f, -22f, 0f));
        AddMesh(scene, "Orb Ring C", _torusThin, orb, Vector3.zero, Quaternion.Euler(22f, 0f, 44f), new Vector3(0.95f, 0.95f, 0.95f), _emViolet).AddComponent<HoloSpin>().Configure(new Vector3(0f, 17f, 0f));
        AddPrimitive(scene, PrimitiveType.Sphere, "Orb Satellite", orb, new Vector3(0f, 0.84f, 0f), Quaternion.identity, new Vector3(0.09f, 0.09f, 0.09f), _emWhite);
        AddMesh(scene, "Orb Halo", _torusThin, orb, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(1.12f, 1.12f, 1.12f), _emCyanDim).AddComponent<HoloSpin>().Configure(new Vector3(0f, -9f, 0f));

        // Emitter pad below orb.
        AddPrimitive(scene, PrimitiveType.Cylinder, "Orb Emitter Base", env, new Vector3(orbPos.x, 0.08f, orbPos.z), Quaternion.identity, new Vector3(1.46f, 0.08f, 1.46f), _menuMetalDark);
        AddMesh(scene, "Orb Emitter Ring", SaveRing("Deck_Emitter_Ring_B", 0.54f, 0.60f, 48), env, new Vector3(orbPos.x, 0.17f, orbPos.z), Quaternion.identity, Vector3.one, _emViolet);
        AddPrimitive(scene, PrimitiveType.Cylinder, "Orb Emitter Beam", env, new Vector3(orbPos.x, 0.55f, orbPos.z), Quaternion.identity, new Vector3(0.055f, 0.42f, 0.055f), _emViolet);

        // --- Floating shards / data motes. ---
        Vector3[] motes =
        {
            new Vector3(-3.15f, 3.05f, 5.25f), new Vector3(1.15f, 3.30f, 5.30f),
            new Vector3(3.25f, 3.15f, 4.05f), new Vector3(-1.05f, 3.75f, 6.40f),
            new Vector3(0.45f, 4.20f, 7.10f), new Vector3(-2.05f, 3.45f, 6.00f)
        };
        Material[] moteMats = { _emAmber, _emCyan, _emBlue, _emViolet, _emCyanDim, _emCyanDim };
        for (int i = 0; i < motes.Length; i++)
        {
            GameObject mote = AddPrimitive(scene, PrimitiveType.Cube, "Data Mote " + (i + 1), env, motes[i],
                Quaternion.Euler(28f + i * 13f, 35f + i * 22f, 18f + i * 9f), Vector3.one * (i % 2 == 0 ? 0.13f : 0.09f), moteMats[i]);
            HoloSpin spin = mote.AddComponent<HoloSpin>();
            spin.Configure(new Vector3(14f + i * 4f, 22f + i * 5f, 9f), 0.07f, 0.9f + i * 0.13f);
        }

        // Low deck bollards around the edge (adds scale cues when looking around in VR).
        for (int i = 0; i < 8; i++)
        {
            float deg = i * 45f + 22.5f;
            float rad = deg * Mathf.Deg2Rad;
            Vector3 pos = new Vector3(Mathf.Cos(rad) * 4.22f, 0f, Mathf.Sin(rad) * 4.22f);
            if (pos.z > 0.8f && Mathf.Abs(pos.x) < 1.3f) continue; // keep the path to the panel clear
            AddPrimitive(scene, PrimitiveType.Cube, "Deck Marker " + i, env, pos + new Vector3(0f, 0.12f, 0f), Quaternion.Euler(0f, -deg, 0f),
                new Vector3(0.16f, 0.24f, 0.34f), _menuMetal);
            AddPrimitive(scene, PrimitiveType.Cube, "Deck Marker Glow " + i, env, pos + new Vector3(0f, 0.25f, 0f), Quaternion.Euler(0f, -deg, 0f),
                new Vector3(0.09f, 0.025f, 0.22f), _emCyanDim);
        }

        // Lighting: cool space fill, deck bounce and colored accents around the holograms.
        AddDirectionalLight(scene, env, new Vector3(48f, -32f, 0f), new Color(0.58f, 0.72f, 0.96f), 0.78f, LightShadows.Soft);
        AddPointLight(scene, "Deck Fill Cyan", env, new Vector3(0f, 2.9f, 1.6f), new Color(0.35f, 0.72f, 1.0f), 1.5f, 8.5f);
        AddPointLight(scene, "Atom Accent Light", env, new Vector3(atomPos.x, atomPos.y, atomPos.z - 0.2f), new Color(0.25f, 0.72f, 1.0f), 2.0f, 4.2f);
        AddPointLight(scene, "Orb Accent Light", env, new Vector3(orbPos.x, orbPos.y, orbPos.z - 0.2f), new Color(0.45f, 0.46f, 1.0f), 2.0f, 4.4f);
        AddPointLight(scene, "Gate Backlight", env, new Vector3(0f, 2.4f, 6.7f), new Color(0.22f, 0.40f, 1.0f), 2.2f, 7f);
        AddPointLight(scene, "Rear Deck Glow", env, new Vector3(0f, 2.0f, -2.8f), new Color(0.25f, 0.40f, 0.95f), 1.4f, 7f);

        RenderSettings.skybox = _menuSky;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.085f, 0.12f, 0.19f);
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.reflectionIntensity = 0.85f;
        RenderSettings.fog = false;
    }

    private static void BuildHoloPylon(Scene scene, Transform parent, string name, Vector3 basePos, float innerSide, Material accent, float heightScale = 1f)
    {
        Transform pylon = AddGroup(scene, name, parent, basePos);

        float h = heightScale;
        AddPrimitive(scene, PrimitiveType.Cube, "Base", pylon, new Vector3(0f, 0.22f * h, 0f), Quaternion.identity, new Vector3(0.64f, 0.44f, 0.64f), _menuMetalDark);
        AddPrimitive(scene, PrimitiveType.Cube, "Base Trim", pylon, new Vector3(0f, 0.46f * h, 0f), Quaternion.identity, new Vector3(0.54f, 0.06f, 0.54f), _menuMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Tower", pylon, new Vector3(0f, 1.72f * h, 0f), Quaternion.identity, new Vector3(0.34f, 2.64f * h, 0.34f), _menuMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Crown", pylon, new Vector3(0f, 3.10f * h, 0f), Quaternion.identity, new Vector3(0.5f, 0.14f, 0.5f), _menuMetalDark);
        AddPrimitive(scene, PrimitiveType.Cube, "Crown Glow", pylon, new Vector3(0f, 3.18f * h, 0f), Quaternion.identity, new Vector3(0.30f, 0.035f, 0.30f), accent);
        if (heightScale >= 0.95f)
            AddPrimitive(scene, PrimitiveType.Cube, "Crown Finial", pylon, new Vector3(0f, 3.48f * h, 0f), Quaternion.Euler(0f, 45f, 0f), new Vector3(0.24f, 0.24f, 0.24f), accent)
                .AddComponent<HoloSpin>().Configure(new Vector3(0f, 26f, 0f), 0.05f, 1.2f);

        // Front face glow (towards the viewer).
        AddPrimitive(scene, PrimitiveType.Cube, "Front Glow", pylon, new Vector3(0f, 1.74f * h, -0.175f), Quaternion.identity, new Vector3(0.045f, 2.18f * h, 0.022f), accent);
        AddPrimitive(scene, PrimitiveType.Cube, "Front Glow Low", pylon, new Vector3(0f, 0.68f * h, -0.175f), Quaternion.identity, new Vector3(0.16f, 0.035f, 0.024f), _emWhite);
        // Inner face glow (towards the deck centre).
        AddPrimitive(scene, PrimitiveType.Cube, "Inner Glow", pylon, new Vector3(innerSide * 0.175f, 1.90f * h, 0f), Quaternion.identity, new Vector3(0.022f, 1.80f * h, 0.055f), accent);
        // Side vent fins.
        AddPrimitive(scene, PrimitiveType.Cube, "Arm L", pylon, new Vector3(-0.26f, 2.64f * h, 0f), Quaternion.identity, new Vector3(0.18f, 0.08f, 0.26f), _menuMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Arm R", pylon, new Vector3(0.26f, 2.64f * h, 0f), Quaternion.identity, new Vector3(0.18f, 0.08f, 0.26f), _menuMetal);
    }

    // ------------------------------------------------------------------ LevelSelect: Training Gallery environment

    private static void BuildGalleryEnvironment(Scene scene)
    {
        Log("Building Training Gallery environment");
        Transform env = AddGroup(scene, "Gallery Environment", null);

        // Main floor slab and central runner.
        AddPrimitive(scene, PrimitiveType.Cube, "Gallery Floor", env, new Vector3(0f, -0.12f, 5.2f), Quaternion.identity, new Vector3(9.2f, 0.24f, 15.2f), _galleryFloor);
        AddPrimitive(scene, PrimitiveType.Cube, "Gallery Runner", env, new Vector3(0f, 0.008f, 5.2f), Quaternion.identity, new Vector3(2.92f, 0.016f, 14.2f), _galleryRunner);

        // Runner edge lights: amber near the centre, violet further out.
        for (int s = -1; s <= 1; s += 2)
        {
            AddPrimitive(scene, PrimitiveType.Cube, "Runner Amber Edge " + s, env, new Vector3(s * 1.48f, 0.021f, 5.2f), Quaternion.identity, new Vector3(0.032f, 0.016f, 14.0f), _emAmberDim);
            AddPrimitive(scene, PrimitiveType.Cube, "Runner Violet Edge " + s, env, new Vector3(s * 2.38f, 0.018f, 5.2f), Quaternion.identity, new Vector3(0.026f, 0.014f, 14.0f), _emViolet);
        }

        // Runner cross strips (brass inlay rhythm).
        for (int i = 0; i < 8; i++)
        {
            float z = -0.6f + i * 1.7f;
            AddPrimitive(scene, PrimitiveType.Cube, "Runner Inlay " + i, env, new Vector3(0f, 0.019f, z), Quaternion.identity, new Vector3(2.86f, 0.014f, 0.03f), _galleryBrass);
        }

        // Raised side aisles (pedestals and columns sit on these).
        for (int s = -1; s <= 1; s += 2)
        {
            AddPrimitive(scene, PrimitiveType.Cube, "Gallery Aisle " + s, env, new Vector3(s * 3.02f, 0.09f, 5.2f), Quaternion.identity, new Vector3(1.30f, 0.18f, 14.6f), _galleryStone);
            AddPrimitive(scene, PrimitiveType.Cube, "Aisle Edge Glow " + s, env, new Vector3(s * 2.39f, 0.185f, 5.2f), Quaternion.identity, new Vector3(0.04f, 0.016f, 14.3f), _emAmberDim);
        }

        // Front framing columns (just outside the UI panel), then a colonnade receding into the hall.
        float[] columnZ = { 2.72f, 4.85f, 6.95f, 9.05f, 11.15f };
        Material exhibitMats0 = _emAmber, exhibitMats1 = _emCyan, exhibitMats2 = _emViolet;
        for (int row = 0; row < columnZ.Length; row++)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 2.62f;
                float z = columnZ[row];
                Transform col = AddGroup(scene, $"Gallery Column {(s < 0 ? "L" : "R")} {row + 1}", env, new Vector3(x, 0.18f, z));
                BuildGalleryColumn(scene, col, row == 0);
            }
        }
        // Two columns behind the visitor so the hall feels enclosed in VR.
        for (int s = -1; s <= 1; s += 2)
            BuildGalleryColumn(scene, AddGroup(scene, "Gallery Rear Column " + s, env, new Vector3(s * 2.62f, 0.18f, -1.45f)), false);

        // Pedestals with floating experiment relics.
        float[] pedXZ = { 3.05f, 2.05f, 4.10f, 6.20f, 8.30f, 10.40f };
        int exhibitIndex = 0;
        for (int row = 0; row < 4; row++)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * pedXZ[1];
                float z = 3.75f + row * 2.10f;
                Material glow = row % 3 == 0 ? _emAmber : (row % 3 == 1 ? _emCyan : _emViolet);
                BuildGalleryPedestal(scene, env, $"Exhibit {(s < 0 ? "L" : "R")} {row + 1}", new Vector3(x, 0.18f, z), glow, exhibitIndex);
                exhibitIndex++;
            }
        }

        // Front alcove showcase pedestals closer to the visitor (flank the panel low down).
        BuildGalleryPedestal(scene, env, "Front Exhibit L", new Vector3(-1.72f, 0.18f, 2.05f), _emAmber, 2, 0.86f);
        BuildGalleryPedestal(scene, env, "Front Exhibit R", new Vector3(1.72f, 0.18f, 2.05f), _emCyan, 1, 0.86f);

        // Overhead lattice: two longitudinal beams and cross ribs above the hall.
        for (int s = -1; s <= 1; s += 2)
            AddPrimitive(scene, PrimitiveType.Cube, "Gallery Roof Beam " + s, env, new Vector3(s * 2.62f, 4.10f, 5.2f), Quaternion.identity, new Vector3(0.24f, 0.22f, 14.4f), _galleryMetal);
        for (int row = 0; row < columnZ.Length; row++)
        {
            float z = columnZ[row];
            AddPrimitive(scene, PrimitiveType.Cube, "Gallery Cross Beam " + (row + 1), env, new Vector3(0f, 4.08f, z), Quaternion.identity, new Vector3(5.48f, 0.20f, 0.26f), _galleryMetal);
            AddPrimitive(scene, PrimitiveType.Cube, "Gallery Beam Glow " + (row + 1), env, new Vector3(0f, 3.965f, z), Quaternion.identity, new Vector3(3.60f, 0.03f, 0.055f), row % 2 == 0 ? _emAmberDim : _emViolet);
            // Little brass keystone on each beam.
            AddPrimitive(scene, PrimitiveType.Cube, "Gallery Beam Keystone " + (row + 1), env, new Vector3(0f, 3.94f, z), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.14f, 0.14f, 0.10f), _galleryBrass);
        }
        // Rear rib behind the visitor.
        AddPrimitive(scene, PrimitiveType.Cube, "Gallery Rear Cross Beam", env, new Vector3(0f, 4.08f, -1.45f), Quaternion.identity, new Vector3(5.48f, 0.20f, 0.26f), _galleryMetal);

        // Warm hanging pendants near the front columns.
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 top = new Vector3(s * 1.98f, 3.98f, 2.72f);
            AddPrimitive(scene, PrimitiveType.Cylinder, "Pendant Rod " + s, env, top + new Vector3(0f, -0.26f, 0f), Quaternion.identity, new Vector3(0.018f, 0.26f, 0.018f), _galleryBrass);
            AddPrimitive(scene, PrimitiveType.Sphere, "Pendant Lamp " + s, env, top + new Vector3(0f, -0.58f, 0f), Quaternion.identity, new Vector3(0.19f, 0.24f, 0.19f), _emAmber);
            AddMesh(scene, "Pendant Ring " + s, _torusThin, env, top + new Vector3(0f, -0.58f, 0f), Quaternion.Euler(8f, 0f, 0f), new Vector3(0.17f, 0.17f, 0.17f), _galleryBrass);
        }

        // Discreet brass plaques along the runner shoulders.
        for (int row = 0; row < 4; row++)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float z = 3.75f + row * 2.10f;
                AddPrimitive(scene, PrimitiveType.Cube, "Aisle Plaque " + row + " " + s, env, new Vector3(s * 2.18f, 0.30f, z), Quaternion.Euler(0f, 0f, 0f),
                    new Vector3(0.05f, 0.26f, 0.42f), _galleryBrass);
            }
        }

        // Lighting.
        AddDirectionalLight(scene, env, new Vector3(46f, 32f, 0f), new Color(0.58f, 0.48f, 0.72f), 0.62f, LightShadows.Soft);
        AddPointLight(scene, "Gallery Warm Key", env, new Vector3(0f, 3.1f, 1.4f), new Color(1.0f, 0.74f, 0.46f), 1.9f, 8.5f);
        AddPointLight(scene, "Gallery Amber Left", env, new Vector3(-1.85f, 2.6f, 3.9f), new Color(1.0f, 0.62f, 0.30f), 1.7f, 5.5f);
        AddPointLight(scene, "Gallery Amber Right", env, new Vector3(1.85f, 2.6f, 3.9f), new Color(1.0f, 0.62f, 0.30f), 1.7f, 5.5f);
        AddPointLight(scene, "Gallery Violet Back", env, new Vector3(0f, 3.2f, 8.2f), new Color(0.52f, 0.36f, 1.0f), 2.1f, 9f);

        RenderSettings.skybox = _gallerySky;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.115f, 0.085f, 0.155f);
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.reflectionIntensity = 0.75f;
        RenderSettings.fog = false;
    }

    private static void BuildGalleryColumn(Scene scene, Transform col, bool lantern)
    {
        AddPrimitive(scene, PrimitiveType.Cube, "Column Base", col, new Vector3(0f, 0.16f, 0f), Quaternion.identity, new Vector3(0.66f, 0.32f, 0.66f), _galleryMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Column Base Band", col, new Vector3(0f, 0.35f, 0f), Quaternion.identity, new Vector3(0.54f, 0.07f, 0.54f), _galleryBrass);
        AddPrimitive(scene, PrimitiveType.Cube, "Column Shaft", col, new Vector3(0f, 1.90f, 0f), Quaternion.identity, new Vector3(0.36f, 3.02f, 0.36f), _galleryMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Column Top Band", col, new Vector3(0f, 3.34f, 0f), Quaternion.identity, new Vector3(0.48f, 0.08f, 0.48f), _galleryBrass);
        AddPrimitive(scene, PrimitiveType.Cube, "Column Capital", col, new Vector3(0f, 3.52f, 0f), Quaternion.identity, new Vector3(0.60f, 0.24f, 0.60f), _galleryMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Column Cap", col, new Vector3(0f, 3.69f, 0f), Quaternion.identity, new Vector3(0.44f, 0.08f, 0.44f), _galleryBrass);

        // Amber light slot down the shaft (front + both sides so it reads from every angle).
        AddPrimitive(scene, PrimitiveType.Cube, "Column Glow Front", col, new Vector3(0f, 1.92f, -0.185f), Quaternion.identity, new Vector3(0.048f, 2.36f, 0.022f), _emAmber);
        AddPrimitive(scene, PrimitiveType.Cube, "Column Glow Side L", col, new Vector3(-0.185f, 1.92f, 0f), Quaternion.identity, new Vector3(0.022f, 2.36f, 0.048f), _emAmberDim);
        AddPrimitive(scene, PrimitiveType.Cube, "Column Glow Side R", col, new Vector3(0.185f, 1.92f, 0f), Quaternion.identity, new Vector3(0.022f, 2.36f, 0.048f), _emAmberDim);

        if (lantern)
        {
            // Bracket arm and amber lantern facing the UI.
            float side = Mathf.Sign(col.position.x);
            AddPrimitive(scene, PrimitiveType.Cube, "Lantern Arm", col, new Vector3(-side * 0.34f, 3.05f, -0.05f), Quaternion.identity, new Vector3(0.42f, 0.045f, 0.045f), _galleryBrass);
            AddPrimitive(scene, PrimitiveType.Cube, "Lantern Stem", col, new Vector3(-side * 0.52f, 2.95f, -0.05f), Quaternion.identity, new Vector3(0.022f, 0.18f, 0.022f), _galleryBrass);
            AddPrimitive(scene, PrimitiveType.Cube, "Lantern Body", col, new Vector3(-side * 0.52f, 2.76f, -0.05f), Quaternion.Euler(0f, 45f, 0f), new Vector3(0.20f, 0.24f, 0.20f), _emAmber);
            AddPrimitive(scene, PrimitiveType.Cube, "Lantern Cap", col, new Vector3(-side * 0.52f, 2.90f, -0.05f), Quaternion.Euler(0f, 45f, 0f), new Vector3(0.17f, 0.04f, 0.17f), _galleryBrass);
        }
    }

    private static void BuildGalleryPedestal(Scene scene, Transform parent, string name, Vector3 basePos, Material glow, int variant, float scale = 1f)
    {
        Transform ped = AddGroup(scene, name, parent, basePos);
        ped.localScale = Vector3.one * scale;

        // Plinth.
        AddPrimitive(scene, PrimitiveType.Cube, "Plinth Base", ped, new Vector3(0f, 0.07f, 0f), Quaternion.identity, new Vector3(0.66f, 0.14f, 0.66f), _galleryMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Plinth Shaft", ped, new Vector3(0f, 0.47f, 0f), Quaternion.identity, new Vector3(0.50f, 0.74f, 0.50f), _galleryMetal);
        AddPrimitive(scene, PrimitiveType.Cube, "Plinth Brass Band", ped, new Vector3(0f, 0.79f, 0f), Quaternion.identity, new Vector3(0.56f, 0.055f, 0.56f), _galleryBrass);
        AddPrimitive(scene, PrimitiveType.Cube, "Plinth Top", ped, new Vector3(0f, 0.89f, 0f), Quaternion.identity, new Vector3(0.62f, 0.07f, 0.62f), _galleryStone);
        AddPrimitive(scene, PrimitiveType.Cube, "Plinth Glow Strip", ped, new Vector3(0f, 0.89f, -0.313f), Quaternion.identity, new Vector3(0.40f, 0.022f, 0.015f), glow);
        AddPrimitive(scene, PrimitiveType.Cube, "Plinth Glow Strip Rear", ped, new Vector3(0f, 0.89f, 0.313f), Quaternion.identity, new Vector3(0.40f, 0.022f, 0.015f), glow);

        // Floating exhibit relic.
        Vector3 floatPos = new Vector3(0f, 1.34f, 0f);
        GameObject relic;
        switch (variant % 4)
        {
            case 0:
                relic = AddMesh(scene, "Relic Gem", _octaMesh, ped, floatPos, Quaternion.Euler(0f, 25f, 0f), new Vector3(0.66f, 0.66f, 0.66f), glow);
                break;
            case 1:
                relic = AddPrimitive(scene, PrimitiveType.Sphere, "Relic Sphere", ped, floatPos, Quaternion.identity, new Vector3(0.38f, 0.38f, 0.38f), glow);
                break;
            case 2:
                relic = AddMesh(scene, "Relic Ring", _torusBead, ped, floatPos, Quaternion.Euler(66f, 0f, 24f), new Vector3(0.28f, 0.28f, 0.28f), glow);
                break;
            default:
                relic = AddPrimitive(scene, PrimitiveType.Cube, "Relic Cube", ped, floatPos, Quaternion.Euler(32f, 45f, 18f), new Vector3(0.30f, 0.30f, 0.30f), glow);
                break;
        }

        HoloSpin spin = relic.AddComponent<HoloSpin>();
        spin.Configure(new Vector3(0f, 24f + variant * 4f, 6f), 0.045f, 1.05f + variant * 0.07f);

        // Hover rings framing the relic.
        AddMesh(scene, "Relic Halo", _torusThin, ped, new Vector3(0f, 1.10f, 0f), Quaternion.identity, new Vector3(0.33f, 0.33f, 0.33f), glow);
        AddMesh(scene, "Relic Halo Tilt", _torusThin, ped, new Vector3(0f, 1.36f, 0f), Quaternion.Euler(72f, 0f, 18f), new Vector3(0.44f, 0.44f, 0.44f), _galleryBrass)
            .AddComponent<HoloSpin>().Configure(new Vector3(0f, -16f, 0f));
    }
}
