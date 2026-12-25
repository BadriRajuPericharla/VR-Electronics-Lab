using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Flexible placement for a battery on the top surface of the breadboard.
///
/// While the player holds the battery, the component projects its current
/// orientation onto the breadboard's top surface and validates the footprint:
/// it must fit inside the board and must not overlap another placed component.
/// A green/red hologram preview shows the result. Releasing over a valid spot
/// seats the battery on the surface and activates it; releasing anywhere else
/// leaves it unplaced and electrically inert.
/// </summary>
[DisallowMultipleComponent]
public class BatteryPlacement : MonoBehaviour
{
    [Header("Placement")]
    [Tooltip("Gap kept between the bottom of the battery and the breadboard top.")]
    public float surfaceGap = 0.004f;

    [Tooltip("Extra clearance required around already placed components.")]
    public float clearance = 0.008f;

    [Tooltip("How far beyond the board edge the footprint may be before the preview hides.")]
    public float previewEdgeMargin = 0.18f;

    [Tooltip("Maximum height above the breadboard at which a release still places the battery.")]
    public float maxPlaceHeight = 0.45f;

    [Header("Preview")]
    [Range(0.1f, 0.9f)] public float previewAlpha = 0.4f;

    private BatteryComponent battery;
    private XRGrabInteractable grab;
    private BreadboardManager breadboard;

    private bool hasBoard;
    private Bounds boardSurface;

    private bool hasLocalBounds;
    private Bounds localBounds;

    private GameObject ghost;
    private readonly List<Renderer> ghostRenderers = new List<Renderer>();
    private Material ghostValidMaterial;
    private Material ghostInvalidMaterial;

    private bool holding;

    public void Initialize(BatteryComponent owner)
    {
        battery = owner;
    }

    private void Awake()
    {
        if (battery == null) battery = GetComponent<BatteryComponent>();
        grab = GetComponent<XRGrabInteractable>();
        if (grab != null)
        {
            grab.selectEntered.AddListener(OnGrabbed);
            grab.selectExited.AddListener(OnReleased);
        }
    }

    private void OnDestroy()
    {
        if (grab != null)
        {
            grab.selectEntered.RemoveListener(OnGrabbed);
            grab.selectExited.RemoveListener(OnReleased);
        }

        if (ghost != null)
        {
            if (Application.isPlaying) Destroy(ghost);
            else DestroyImmediate(ghost);
        }

        if (ghostValidMaterial != null)
        {
            if (Application.isPlaying) Destroy(ghostValidMaterial);
            else DestroyImmediate(ghostValidMaterial);
        }
        if (ghostInvalidMaterial != null)
        {
            if (Application.isPlaying) Destroy(ghostInvalidMaterial);
            else DestroyImmediate(ghostInvalidMaterial);
        }
    }

    private void OnGrabbed(SelectEnterEventArgs args)
    {
        holding = true;
        HideGhost();

        // Picking a placed battery back up breaks the circuit until it is set
        // down on the board again.
        if (battery != null && battery.IsPlacedOnBoard)
        {
            battery.SetPlacedOnBoard(false);
            AudioManager.instance?.PlayDetachSound();
        }
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        holding = false;
        HideGhost();

        if (battery == null) return;

        if (TryComputeCandidate(out Vector3 pos, out Quaternion rot, out bool valid) && valid)
        {
            transform.SetPositionAndRotation(pos, rot);
            battery.SetPlacedOnBoard(true);
            AudioManager.instance?.PlayAttachSound();
        }
        else
        {
            battery.SetPlacedOnBoard(false);
        }
    }

    private void LateUpdate()
    {
        if (!holding) return;

        if (grab != null && !grab.isSelected)
        {
            holding = false;
            HideGhost();
            return;
        }

        if (TryComputeCandidate(out Vector3 pos, out Quaternion rot, out bool valid))
        {
            ShowGhost(pos, rot, valid);
        }
        else
        {
            HideGhost();
        }
    }

    // ------------------------------------------------------------------ placement math

    private bool EnsureBoard()
    {
        if (hasBoard && boardSurface.size.x > 0.0001f && boardSurface.size.z > 0.0001f) return true;

        if (breadboard == null) breadboard = FindAnyObjectByType<BreadboardManager>();
        if (breadboard == null) return false;

        Transform root = breadboard.breadboardRoot != null ? breadboard.breadboardRoot : breadboard.transform;
        bool has = false;
        Bounds bounds = new Bounds(root.position, Vector3.zero);

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;
            // Placed components or wires parented under the breadboard are not the board surface.
            if (renderer.GetComponentInParent<CircuitComponent>() != null) continue;

            if (!has)
            {
                bounds = renderer.bounds;
                has = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (!has) return false;
        boardSurface = bounds;
        hasBoard = true;
        return true;
    }

    private bool EnsureLocalBounds()
    {
        if (hasLocalBounds && localBounds.size.sqrMagnitude > 0.0000001f) return true;

        bool has = false;
        Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
        Matrix4x4 worldToLocal = transform.worldToLocalMatrix;
        Vector3 rootScale = transform.lossyScale;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;
            if (ghost != null && renderer.transform.IsChildOf(ghost.transform)) continue;

            Bounds meshBounds;
            Matrix4x4 localMatrix;

            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
            if (filter != null && filter.sharedMesh != null)
            {
                meshBounds = filter.sharedMesh.bounds;
                localMatrix = worldToLocal * filter.transform.localToWorldMatrix;
            }
            else if (skinned != null && skinned.sharedMesh != null)
            {
                meshBounds = skinned.localBounds;
                if (meshBounds.size.sqrMagnitude < 1e-10f)
                    meshBounds = skinned.sharedMesh.bounds;
                localMatrix = worldToLocal * skinned.transform.localToWorldMatrix;
            }
            else
            {
                // Generic fallback: take the world-space renderer bounds.
                meshBounds = renderer.bounds;
                localMatrix = worldToLocal;
            }

            Vector3 min = meshBounds.min;
            Vector3 max = meshBounds.max;

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? min.x : max.x,
                    (i & 2) == 0 ? min.y : max.y,
                    (i & 4) == 0 ? min.z : max.z);
                // Convert to root-local coordinates measured in world units so
                // extents are independent of the prefab's serialized scale.
                Vector3 localPoint = Vector3.Scale(localMatrix.MultiplyPoint3x4(corner), rootScale);
                if (!has)
                {
                    bounds = new Bounds(localPoint, Vector3.zero);
                    has = true;
                }
                else
                {
                    bounds.Encapsulate(localPoint);
                }
            }
        }

        if (!has) return false;
        localBounds = bounds;
        hasLocalBounds = true;
        return true;
    }

    private bool TryComputeCandidate(out Vector3 rootPos, out Quaternion rootRot, out bool valid)
    {
        rootPos = transform.position;
        rootRot = transform.rotation;
        valid = false;

        if (!EnsureBoard() || !EnsureLocalBounds()) return false;

        Quaternion rot = transform.rotation;
        Vector3 rotatedCenterOffset = rot * localBounds.center;
        Vector3 currentCenter = transform.position + rotatedCenterOffset;
        float surfaceY = boardSurface.max.y;

        // Only preview while the battery is being held near the board, not
        // while it is still across the room or below the work surface.
        if (currentCenter.y < surfaceY - 0.1f || currentCenter.y > surfaceY + maxPlaceHeight)
            return false;

        float dx = 0f;
        if (currentCenter.x < boardSurface.min.x) dx = boardSurface.min.x - currentCenter.x;
        else if (currentCenter.x > boardSurface.max.x) dx = currentCenter.x - boardSurface.max.x;

        float dz = 0f;
        if (currentCenter.z < boardSurface.min.z) dz = boardSurface.min.z - currentCenter.z;
        else if (currentCenter.z > boardSurface.max.z) dz = currentCenter.z - boardSurface.max.z;

        if (Mathf.Sqrt(dx * dx + dz * dz) > previewEdgeMargin) return false;

        Vector3 extents = localBounds.extents;
        Vector3 worldExtents = AbsRotate(rot, extents);

        rootPos = new Vector3(
            currentCenter.x - rotatedCenterOffset.x,
            surfaceY + surfaceGap - rotatedCenterOffset.y + worldExtents.y,
            currentCenter.z - rotatedCenterOffset.z);
        rootRot = rot;

        Vector3 candidateCenter = rootPos + rotatedCenterOffset;
        float minX = candidateCenter.x - worldExtents.x;
        float maxX = candidateCenter.x + worldExtents.x;
        float minZ = candidateCenter.z - worldExtents.z;
        float maxZ = candidateCenter.z + worldExtents.z;

        const float edgeInset = 0.004f;
        bool insideBoard =
            minX >= boardSurface.min.x + edgeInset && maxX <= boardSurface.max.x - edgeInset &&
            minZ >= boardSurface.min.z + edgeInset && maxZ <= boardSurface.max.z - edgeInset;

        if (!insideBoard)
        {
            valid = false;
            return true;
        }

        Bounds footprint = new Bounds(
            new Vector3(candidateCenter.x, candidateCenter.y, candidateCenter.z),
            new Vector3(worldExtents.x * 2f + clearance, worldExtents.y * 2f + clearance, worldExtents.z * 2f + clearance));

        valid = !OverlapsPlacedComponents(footprint);
        return true;
    }

    private static Vector3 AbsRotate(Quaternion rotation, Vector3 extents)
    {
        Vector3 x = rotation * new Vector3(extents.x, 0f, 0f);
        Vector3 y = rotation * new Vector3(0f, extents.y, 0f);
        Vector3 z = rotation * new Vector3(0f, 0f, extents.z);
        return new Vector3(
            Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
            Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
            Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
    }

    private bool OverlapsPlacedComponents(Bounds candidate)
    {
        CircuitComponent[] components = FindObjectsByType<CircuitComponent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (CircuitComponent component in components)
        {
            if (component == null || component == battery) continue;
            if (!IsOccupyingSurface(component)) continue;

            if (!TryGetVisualBounds(component.gameObject, out Bounds occupied)) continue;
            if (occupied.max.y < boardSurface.max.y - 0.02f || occupied.min.y > boardSurface.max.y + 1.2f) continue;

            if (candidate.Intersects(occupied))
                return true;
        }
        return false;
    }

    private static bool IsOccupyingSurface(CircuitComponent component)
    {
        if (component is BatteryComponent otherBattery)
            return otherBattery.IsPlacedOnBoard;

        SnappableComponent snappable = component.GetComponent<SnappableComponent>();
        if (snappable != null) return snappable.isPlaced;

        return false;
    }

    private static bool TryGetVisualBounds(GameObject root, out Bounds bounds)
    {
        bounds = new Bounds(root.transform.position, Vector3.zero);
        bool has = false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;

            if (!has)
            {
                bounds = renderer.bounds;
                has = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }
        return has;
    }

    // ------------------------------------------------------------------ hologram preview

    private void ShowGhost(Vector3 pos, Quaternion rot, bool valid)
    {
        EnsureGhost();
        if (ghost == null) return;

        ghost.transform.SetPositionAndRotation(pos, rot);
        if (!ghost.activeSelf) ghost.SetActive(true);

        Material mat = valid ? ghostValidMaterial : ghostInvalidMaterial;
        if (mat == null) return;
        for (int i = 0; i < ghostRenderers.Count; i++)
        {
            if (ghostRenderers[i] != null) ghostRenderers[i].sharedMaterial = mat;
        }
    }

    private void HideGhost()
    {
        if (ghost != null && ghost.activeSelf) ghost.SetActive(false);
    }

    private void EnsureGhost()
    {
        if (ghost != null) return;
        if (!EnsureLocalBounds()) return;

        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) return;

        ghostValidMaterial = CreatePreviewMaterial(shader, new Color(0.30f, 0.95f, 0.55f, previewAlpha));
        ghostInvalidMaterial = CreatePreviewMaterial(shader, new Color(1f, 0.32f, 0.28f, previewAlpha));

        // Instantiate a visual copy so every renderer type (mesh, skinned, nested
        // prefab models) is previewed exactly as the battery looks in hand.
        ghost = Instantiate(gameObject);
        ghost.name = name + " Placement Preview";
        ghost.transform.SetParent(null, true);
        ghost.layer = gameObject.layer;

        // Strip every behaviour that could interact, collide, simulate or show
        // its own preview on the clone.
        foreach (BatteryPlacement placement in ghost.GetComponentsInChildren<BatteryPlacement>(true))
        {
            placement.enabled = false;
            DestroyComponent(placement);
        }
        foreach (BatteryComponent component in ghost.GetComponentsInChildren<BatteryComponent>(true))
        {
            component.enabled = false;
            DestroyComponent(component);
        }
        foreach (XRGrabInteractable interactable in ghost.GetComponentsInChildren<XRGrabInteractable>(true))
        {
            interactable.enabled = false;
            DestroyComponent(interactable);
        }
        foreach (Rigidbody body in ghost.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            DestroyComponent(body);
        }
        foreach (Collider collider in ghost.GetComponentsInChildren<Collider>(true))
        {
            collider.enabled = false;
            DestroyComponent(collider);
        }
        foreach (SnapTarget target in ghost.GetComponentsInChildren<SnapTarget>(true))
            DestroyComponent(target);
        foreach (ComponentLeg leg in ghost.GetComponentsInChildren<ComponentLeg>(true))
            DestroyComponent(leg);

        foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null) continue;
            renderer.sharedMaterial = ghostValidMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ghostRenderers.Add(renderer);
        }

        ghost.SetActive(false);
    }

    private static void DestroyComponent(Object component)
    {
        if (component == null) return;
        if (Application.isPlaying) Destroy(component);
        else DestroyImmediate(component);
    }

    private static Material CreatePreviewMaterial(Shader shader, Color color)
    {
        Material material = new Material(shader);
        material.name = "Battery Placement Preview Material";
        material.color = color;

        if (material.HasProperty("_Mode")) material.SetFloat("_Mode", 3f); // Standard: Transparent
        if (material.HasProperty("_SrcBlend")) material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend")) material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_ZWrite")) material.SetInt("_ZWrite", 0);
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.15f);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);

        material.DisableKeyword("_ALPHATEST_ON");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.renderQueue = (int)RenderQueue.Transparent;
        return material;
    }
}
