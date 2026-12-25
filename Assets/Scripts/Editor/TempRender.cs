using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class TempRender
{
    private const string FlagPath = @"C:\Users\srinu\AppData\Local\Temp\opencode\run_render.flag";
    private const string OutPath = @"C:\Users\srinu\AppData\Local\Temp\opencode\render_out.txt";

    static TempRender() { EditorApplication.update += Tick; }

    private static void Tick()
    {
        if (!File.Exists(FlagPath) || EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(FlagPath);
        try
        {
            Scene lab = EditorSceneManager.OpenScene("Assets/Scenes/Lab.unity", OpenSceneMode.Additive);
            SceneManager.SetActiveScene(lab);
            try
            {
                // Hide UI canvases for clean room shots.
                foreach (GameObject root in lab.GetRootGameObjects())
                {
                    if (root.name.Contains("Canvas")) root.SetActive(false);
                }
                Vector3 eye = new Vector3(-4.38f, 2.13f, 0.36f);
                string[] dirs = { "pX", "pZ", "nX", "nZ" };
                Vector3[] dirVecs = { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
                for (int i = 0; i < dirs.Length; i++)
                    Shoot(eye, dirVecs[i], 75f, "room_" + dirs[i] + ".png", 1280, 800);

                // View toward the +X wall from mid-room (where board is).
                Shoot(new Vector3(-2.5f, 2.0f, -0.18f), Vector3.right, 75f, "room_wallx.png", 1280, 800);
                // Top-down-ish from y=4.0 looking at floor.
                Shoot(new Vector3(-1.5f, 4.0f, 1.0f), new Vector3(0.01f, -1f, 0.01f), 100f, "room_top.png", 1400, 1400);

                File.WriteAllText(OutPath, "OK");
            }
            finally { EditorSceneManager.CloseScene(lab, true); }
        }
        catch (Exception e) { File.WriteAllText(OutPath, "ERR " + e); }
    }

    private static void Shoot(Vector3 pos, Vector3 dir, float fov, string file, int w, int h)
    {
        GameObject go = new GameObject("TempCam", typeof(Camera));
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        Camera cam = go.GetComponent<Camera>();
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 100f;
        Render(cam, @"C:\Users\srinu\AppData\Local\Temp\opencode\" + file, w, h);
        UnityEngine.Object.DestroyImmediate(go);
    }

    private static void Render(Camera cam, string path, int w, int h)
    {
        RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        RenderTexture prev = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(rt);
        UnityEngine.Object.DestroyImmediate(tex);
    }
}
