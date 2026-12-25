using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Places a battery on the blank strips of the breadboard.
///
/// While the battery is held near the board, this component previews it
/// standing upright inside the nearest hole-free strip (the blank channel
/// between the breadboard's hole rows). The preview is seated flush on the
/// board top, aligned with the board axes and clear of every hole, so the
/// battery never floats, tilts or covers a hole. Releasing over a valid spot
/// seats the battery there and activates it; releasing anywhere else leaves
/// it unplaced and electrically inert.
/// </summary>
[DisallowMultipleComponent]
public class BatteryPlacement : MonoBehaviour
{
    [Header("Placement")]
    [Tooltip("Gap kept between the bottom of the battery and the breadboard top. Keep this tiny so the battery visibly touches the board.")]
    public float surfaceGap = 0.0005f;

    [Tooltip("Extra clearance required around already placed components.")]
    public float clearance = 0.008f;

    [Tooltip("How far beyond the board outline the battery may be held and still show a preview.")]
    public float previewEdgeMargin = 0.25f;

    [Tooltip("Maximum height above the breadboard at which a release still places the battery.")]
    public float maxPlaceHeight = 0.45f;

    [Tooltip("Clearance kept between the battery footprint and every breadboard hole.")]
    public float holeMargin = 0.015f;

    [Tooltip("Clearance kept between the battery footprint and the board edge.")]
    public float edgeInset = 0.01f;

    [Header("Preview")]
    [Range(0.1f, 0.9f)] public float previewAlpha = 0.4f;

    // The battery prefab is modelled standing along its local Z axis with the
    // terminals on top. Rotating 270 degrees around X stands it upright with
    // its broad face toward the player and its root origin on the board top.
    private static readonly Quaternion UprightRotation = Quaternion.Euler(270f, 0f, 0f);

    private BatteryComponent battery;
    private XRGrabInteractable grab;
    private BreadboardManager breadboard;

    private bool hasBoard;
    private Bounds boardSurface;       // world-space bounds of the board meshes
    private Bounds boardLocalBounds;   // board extents in breadboard-local space

    private bool hasChannels;
    private readonly List<Vector2> channels = new List<Vector2>(); // free X intervals in board-local space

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

    private Transform BoardRoot
    {
        get
        {
            if (breadboard == null) breadboard = FindAnyObjectByType<BreadboardManager>();
            if (breadboard == null) return null;
            return breadboard.breadboardRoot != null ? breadboard.breadboardRoot : breadboard.transform;
        }
    }

    private bool EnsureBoard()
    {
        if (hasBoard && boardSurface.size.x > 0.0001f && boardSurface.size.z > 0.0001f) return true;

        Transform root = BoardRoot;
        if (root == null) return false;

        bool has = false;
        Bounds worldBounds = new Bounds(root.position, Vector3.zero);
        bool hasLocal = false;
        Bounds local = new Bounds(Vector3.zero, Vector3.zero);
        Matrix4x4 worldToBoard = root.worldToLocalMatrix;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;
            // Placed components or wires parented under the breadboard are not the board surface.
            if (renderer.GetComponentInParent<CircuitComponent>() != null) continue;

            if (!has)
            {
                worldBounds = renderer.bounds;
                has = true;
            }
            else
            {
                worldBounds.Encapsulate(renderer.bounds);
            }

            Vector3 min = renderer.bounds.min;
            Vector3 max = renderer.bounds.max;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? min.x : max.x,
                    (i & 2) == 0 ? min.y : max.y,
                    (i & 4) == 0 ? min.z : max.z);
                Vector3 localPoint = worldToBoard.MultiplyPoint3x4(corner);
                if (!hasLocal)
                {
                    local = new Bounds(localPoint, Vector3.zero);
                    hasLocal = true;
                }
                else
                {
                    local.Encapsulate(localPoint);
                }
            }
        }

        if (!has) return false;

        boardSurface = worldBounds;
        if (hasLocal) boardLocalBounds = local;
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

    /// <summary>
    /// Builds the list of free strips (channels) between the breadboard's hole
    /// rows. The battery stands inside a channel, so its footprint never covers
    /// a hole. A channel is only kept when it is wide enough for the battery.
    /// </summary>
    private void EnsureChannels()
    {
        if (hasChannels) return;
        channels.Clear();

        if (!EnsureBoard() || !EnsureLocalBounds()) return;

        Transform root = BoardRoot;
        if (root == null) return;

        float footprintHalfX = localBounds.extents.x;
        float minWidth = footprintHalfX * 2f + 0.004f; // 2 mm breathing room each side
        float boardMinX = boardLocalBounds.min.x + edgeInset;
        float boardMaxX = boardLocalBounds.max.x - edgeInset;
        if (boardMaxX <= boardMinX) { hasChannels = true; return; }

        List<Vector2> bands = new List<Vector2>();
        if (breadboard != null)
        {
            GridRegion[] regions =
            {
                breadboard.topPowerRail,
                breadboard.mainAreaUpper,
                breadboard.mainAreaLower,
                breadboard.bottomPowerRail
            };

            foreach (GridRegion region in regions)
            {
                if (region == null || region.rows <= 0) continue;

                Vector3 origin = region.localOrigin;
                if (region.originMaker != null)
                    origin = root.InverseTransformPoint(region.originMaker.position);

                float x0 = origin.x;
                float x1 = origin.x + (region.rows - 1) * region.rowSpacing;
                float min = Mathf.Min(x0, x1) - holeMargin;
                float max = Mathf.Max(x0, x1) + holeMargin;
                bands.Add(new Vector2(min, max));
            }
        }

        bands.Sort((a, b) => a.x.CompareTo(b.x));

        // Merge overlapping bands so the gaps between them are clean channels.
        List<Vector2> merged = new List<Vector2>();
        foreach (Vector2 band in bands)
        {
            if (merged.Count == 0)
            {
                merged.Add(band);
                continue;
            }
            Vector2 last = merged[merged.Count - 1];
            if (band.x <= last.y)
                merged[merged.Count - 1] = new Vector2(last.x, Mathf.Max(last.y, band.y));
            else
                merged.Add(band);
        }

        if (merged.Count == 0)
        {
            // No grid info available: use the whole board surface.
            if (boardMaxX - boardMinX >= minWidth)
                channels.Add(new Vector2(boardMinX, boardMaxX));
            hasChannels = true;
            return;
        }

        float cursor = boardMinX;
        foreach (Vector2 band in merged)
        {
            float gapMax = Mathf.Min(band.x, boardMaxX);
            if (gapMax - cursor >= minWidth)
                channels.Add(new Vector2(cursor, gapMax));
            cursor = Mathf.Max(cursor, band.y);
            if (cursor >= boardMaxX) break;
        }
        if (boardMaxX - cursor >= minWidth)
            channels.Add(new Vector2(cursor, boardMaxX));

        hasChannels = true;
    }

    private bool TryComputeCandidate(out Vector3 rootPos, out Quaternion rootRot, out bool valid)
    {
        rootPos = transform.position;
        rootRot = transform.rotation;
        valid = false;

        if (!EnsureBoard() || !EnsureLocalBounds()) return false;
        EnsureChannels();
        if (channels.Count == 0) return false;

        Transform root = BoardRoot;
        if (root == null) return false;

        // Track the held battery's visual centre so the preview follows the
        // part the player is actually holding.
        Vector3 heldCenter = transform.position + transform.rotation * localBounds.center;
        float surfaceY = boardSurface.max.y;

        // Only preview while the battery is being held near the board, not
        // while it is still across the room or below the work surface.
        if (heldCenter.y < surfaceY - 0.1f || heldCenter.y > surfaceY + maxPlaceHeight)
            return false;

        Vector3 localHeld = root.InverseTransformPoint(heldCenter);

        float outX = 0f;
        if (localHeld.x < boardLocalBounds.min.x) outX = boardLocalBounds.min.x - localHeld.x;
        else if (localHeld.x > boardLocalBounds.max.x) outX = localHeld.x - boardLocalBounds.max.x;

        float outZ = 0f;
        if (localHeld.z < boardLocalBounds.min.z) outZ = boardLocalBounds.min.z - localHeld.z;
        else if (localHeld.z > boardLocalBounds.max.z) outZ = localHeld.z - boardLocalBounds.max.z;

        if (Mathf.Sqrt(outX * outX + outZ * outZ) > previewEdgeMargin) return false;

        // Snap across the board width into the nearest hole-free channel.
        Vector2 bestChannel = channels[0];
        float bestDistance = float.MaxValue;
        for (int i = 0; i < channels.Count; i++)
        {
            Vector2 channel = channels[i];
            float distance = localHeld.x < channel.x
                ? channel.x - localHeld.x
                : (localHeld.x > channel.y ? localHeld.x - channel.y : 0f);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestChannel = channel;
            }
        }
        if (bestDistance > previewEdgeMargin) return false;

        float snapX = (bestChannel.x + bestChannel.y) * 0.5f;

        // Slide freely along the channel, staying inside the board edges.
        float halfZ = localBounds.extents.y;
        float minZ = boardLocalBounds.min.z + edgeInset + halfZ;
        float maxZ = boardLocalBounds.max.z - edgeInset - halfZ;
        if (minZ > maxZ) return false;
        float snapZ = Mathf.Clamp(localHeld.z, minZ, maxZ);

        rootRot = root.rotation * UprightRotation;

        Vector3 boardPoint = root.TransformPoint(new Vector3(snapX, 0f, snapZ));
        Vector3 rotatedCenterOffset = rootRot * localBounds.center;
        Vector3 worldExtents = AbsRotate(rootRot, localBounds.extents);

        rootPos = new Vector3(
            boardPoint.x,
            surfaceY + surfaceGap - rotatedCenterOffset.y + worldExtents.y,
            boardPoint.z);

        Vector3 candidateCenter = rootPos + rotatedCenterOffset;
        Bounds footprint = new Bounds(
            candidateCenter,
            new Vector3(
                worldExtents.x * 2f + clearance * 2f,
                worldExtents.y * 2f + clearance * 2f,
                worldExtents.z * 2f + clearance * 2f));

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
