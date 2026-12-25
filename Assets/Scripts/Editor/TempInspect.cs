using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class TempInspect
{
    private const string FlagPath = @"C:\Users\srinu\AppData\Local\Temp\opencode\run_inspect.flag";
    private const string OutPath = @"C:\Users\srinu\AppData\Local\Temp\opencode\inspect_out2.txt";

    static TempInspect() { EditorApplication.update += Tick; }

    private static void Tick()
    {
        if (!File.Exists(FlagPath) || EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(FlagPath);
        var sb = new StringBuilder();
        try
        {
            Scene lab = EditorSceneManager.OpenScene("Assets/Scenes/Lab.unity", OpenSceneMode.Additive);
            SceneManager.SetActiveScene(lab);
            try
            {
                Physics.SyncTransforms();
                // Temporary mesh colliders so the room meshes can be hit by rays.
                foreach (GameObject root in lab.GetRootGameObjects())
                {
                    if (root.name != "LabRoom") continue;
                    foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf == null || mf.sharedMesh == null) continue;
                        if (mf.GetComponent<Collider>() != null) continue;
                        MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                    }
                }
                Physics.SyncTransforms();

                // Floor height across the bench footprint against the +X wall.
                float[] xs = { 1.75f, 2.0f, 2.25f, 2.5f, 2.65f };
                float[] zs = { -2.4f, -1.2f, 0f, 1.2f, 2.1f };
                foreach (float z in zs)
                {
                    var line = new StringBuilder();
                    line.Append($"z={z:F1}: ");
                    foreach (float x in xs)
                    {
                        if (Physics.Raycast(new Vector3(x, 3f, z), Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
                            line.Append($"x{x:F2}->y{hit.point.y:F3}({hit.collider.name}) ");
                        else
                            line.Append($"x{x:F2}->none ");
                    }
                    sb.AppendLine(line.ToString());
                }
                sb.AppendLine("spawn floor: " + FloorAt(-1.2f, 0.36f));
                sb.AppendLine("mid floor: " + FloorAt(-3.5f, 0f));

                // BreadboardWhole full renderer bounds.
                foreach (GameObject root in lab.GetRootGameObjects())
                {
                    if (root.name != "BreadboardWhole") continue;
                    sb.AppendLine($"BOARD root pos={root.transform.position.ToString(\"F3\")} rot={root.transform.eulerAngles.ToString(\"F1\")}");
                    bool has = false;
                    Bounds b = new Bounds(root.transform.position, Vector3.zero);
                    foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r == null) continue;
                        if (!has) { b = r.bounds; has = true; }
                        else b.Encapsulate(r.bounds);
                        sb.AppendLine($"  rend {r.name} c={r.bounds.center.ToString(\"F3\")} s={r.bounds.size.ToString(\"F3\")}");
                    }
                    sb.AppendLine($"BOARD BOUNDS c={b.center.ToString(\"F3\")} s={b.size.ToString(\"F3\")}");
                    foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
                        sb.AppendLine($"  col {c.name} {c.GetType().Name} enabled={c.enabled} isTrigger={c.isTrigger}");
                }

                // DropZone + rig current transforms.
                foreach (GameObject root in lab.GetRootGameObjects())
                {
                    if (root.name == "DropZone")
                        sb.AppendLine($"DROPZONE pos={root.transform.position.ToString(\"F3\")} rot={root.transform.eulerAngles.ToString(\"F1\")} scale={root.transform.localScale.ToString(\"F2\")}");
                    if (root.name.StartsWith("XR Origin"))
                        sb.AppendLine($"RIG pos={root.transform.position.ToString(\"F3\")} rot={root.transform.eulerAngles.ToString(\"F1\")}");
                }

                sb.AppendLine("OK");
            }
            finally { EditorSceneManager.CloseScene(lab, true); }
        }
        catch (Exception e) { sb.AppendLine("ERR " + e); }
        File.WriteAllText(OutPath, sb.ToString());
    }

    private static string FloorAt(float x, float z)
    {
        if (Physics.Raycast(new Vector3(x, 3f, z), Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
            return "y=" + hit.point.y.ToString("F3") + " (" + hit.collider.name + ")";
        return "none";
    }
}
