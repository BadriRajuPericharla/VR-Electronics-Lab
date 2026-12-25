using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class ShopSpawner : MonoBehaviour
{
    [SerializeField] private Transform rightHandAttachPoint;
    [SerializeField] private XRDirectInteractor rightHandInteracter;

    [Header("Spawn Placement")]
    [Tooltip("Distance in front of the eyes for the first spawned slot.")]
    [SerializeField] private float spawnDistance = 0.5f;
    [Tooltip("Gap kept between spawned components.")]
    [SerializeField] private float spawnGap = 0.025f;
    [Tooltip("How many grid rings around the centre are checked for a free slot.")]
    [SerializeField] private int maxSpawnRings = 4;

    public void SpawnInFrontOfCam(GameObject prefab, float value, int optionIndex = -1)
    {
        if (prefab == null)
        {
            Debug.LogWarning("Component prefab is not assigned in the scriptable Obj assest");
            return;
        }

        GameObject spawned = InstantiateInFront(prefab);
        ApplyValue(spawned, value, optionIndex);
    }

    private GameObject InstantiateInFront(GameObject prefab)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            GameObject fallback = Instantiate(prefab);
            return fallback;
        }

        Transform view = cam.transform;
        Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f) forward = view.forward;
        forward.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        Vector3 basePosition = view.position + view.forward * spawnDistance;
        GameObject spawned = Instantiate(prefab, basePosition, Quaternion.identity);

        Bounds itemBounds = CalculateBounds(spawned);
        float spacingX = Mathf.Max(0.09f, itemBounds.size.x + spawnGap);
        float spacingY = Mathf.Max(0.09f, itemBounds.size.y + spawnGap);

        // Collect all existing components once so each candidate slot can be
        // checked for overlap without touching the scene's physics state.
        List<Bounds> occupied = new List<Bounds>();
        CircuitComponent[] existing = FindObjectsByType<CircuitComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (CircuitComponent comp in existing)
        {
            if (comp == null) continue;
            if (comp.transform == spawned.transform || comp.transform.IsChildOf(spawned.transform) || spawned.transform.IsChildOf(comp.transform))
                continue;

            Bounds bounds = CalculateBounds(comp.gameObject);
            if (bounds.size.sqrMagnitude > 0.000001f) occupied.Add(bounds);
        }

        List<Vector2Int> slots = BuildSlots(Mathf.Max(1, maxSpawnRings));
        // Order candidate slots by their actual physical distance for this
        // component, so a wide or tall prefab stays as compact and visible as possible.
        slots.Sort((a, b) =>
        {
            float ax = a.x * spacingX, ay = a.y * spacingY;
            float bx = b.x * spacingX, by = b.y * spacingY;
            float distA = ax * ax + ay * ay;
            float distB = bx * bx + by * by;
            int cmp = distA.CompareTo(distB);
            if (cmp != 0) return cmp;
            int rowA = Mathf.Abs(a.y), rowB = Mathf.Abs(b.y);
            if (rowA != rowB) return rowA.CompareTo(rowB);
            return b.x.CompareTo(a.x);
        });

        Vector3 chosenCenter = basePosition;
        bool found = false;

        foreach (Vector2Int slot in slots)
        {
            Vector3 candidateCenter = basePosition + right * (slot.x * spacingX) + Vector3.up * (slot.y * spacingY);
            if (IsFree(candidateCenter, itemBounds.size, occupied))
            {
                chosenCenter = candidateCenter;
                found = true;
                break;
            }
        }

        if (!found)
        {
            Vector2Int last = slots[slots.Count - 1];
            chosenCenter = basePosition + right * (last.x * spacingX) + Vector3.up * (last.y * spacingY);
            Debug.LogWarning("[ShopSpawner] No free spawn slot found; placing component in the next available ring.");
        }

        Vector3 delta = chosenCenter - itemBounds.center;
        spawned.transform.position += delta;
        return spawned;
    }

    private bool IsFree(Vector3 center, Vector3 size, List<Bounds> occupied)
    {
        Bounds candidate = new Bounds(center, size + Vector3.one * spawnGap);
        for (int i = 0; i < occupied.Count; i++)
        {
            if (candidate.Intersects(occupied[i]))
                return false;
        }
        return true;
    }

    private static List<Vector2Int> BuildSlots(int rings)
    {
        List<Vector2Int> slots = new List<Vector2Int>();
        for (int y = -rings; y <= rings; y++)
        {
            for (int x = -rings; x <= rings; x++)
                slots.Add(new Vector2Int(x, y));
        }
        return slots;
    }

    private static Bounds CalculateBounds(GameObject root)
    {
        bool hasBounds = false;
        Bounds combined = new Bounds(root.transform.position, Vector3.zero);

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;

            if (!hasBounds)
            {
                combined = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                combined.Encapsulate(renderer.bounds);
            }
        }

        if (!hasBounds)
        {
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            foreach (Collider collider in colliders)
            {
                if (collider == null || !collider.enabled) continue;

                if (!hasBounds)
                {
                    combined = collider.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(collider.bounds);
                }
            }
        }

        if (!hasBounds)
            combined = new Bounds(root.transform.position, Vector3.one * 0.1f);

        return combined;
    }

    private void ApplyValue(GameObject spawned, float value, int optionIndex)
    {
        if (spawned == null) return;
        CircuitComponent comp = spawned.GetComponent<CircuitComponent>();
        if (comp != null) comp.SetValue(value, optionIndex);
    }
}
