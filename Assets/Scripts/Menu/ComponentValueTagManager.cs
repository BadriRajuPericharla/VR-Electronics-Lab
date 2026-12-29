using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Makes sure every spawnable circuit component gets a <see cref="ComponentValueTag"/>
/// (the hover value label) without any scene wiring: it scans for new components
/// a couple of times per second and adds the tag when missing.
/// </summary>
public class ComponentValueTagManager : MonoBehaviour
{
    private static ComponentValueTagManager _instance;
    private float _nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (_instance != null) return;

        GameObject go = new GameObject("Component Value Tags");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<ComponentValueTagManager>();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextScan) return;
        _nextScan = Time.unscaledTime + 0.5f;

        CircuitComponent[] comps = FindObjectsByType<CircuitComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < comps.Length; i++)
        {
            CircuitComponent comp = comps[i];
            if (comp == null) continue;
            if (comp.GetComponent<ComponentValueTag>() != null) continue;
            if (comp.GetComponentInChildren<XRBaseInteractable>(true) == null) continue;

            comp.gameObject.AddComponent<ComponentValueTag>();
        }
    }
}
