using UnityEngine;

/// <summary>
/// Keeps a fixed world-placed UI panel (for example the guided experiment panels
/// or the shop) facing the player. Position NEVER changes; only yaw turns toward
/// the player so the panel stays upright and readable while the player walks
/// around the bench. An optional fixed pitch tilt gives the panel a slight
/// angled "screen" feel without following the player's head pitch or roll.
/// </summary>
public class WorldBillboard : MonoBehaviour
{
    [SerializeField] private Transform playerHead;

    [Tooltip("Optional fixed pitch tilt in degrees applied after facing the player. " +
             "Positive leans the top of the panel away from the player; negative leans it toward the player.")]
    [SerializeField] private float tiltDegrees = 0f;

    [Tooltip("Only re-face the player after the head turned more than this many degrees. " +
             "Stops the panel from matching every tiny head movement, which feels like the panel 'swims' in VR.")]
    [SerializeField] private float refaceThresholdDegrees = 12f;

    [Tooltip("Seconds the panel takes to turn after a re-face. 0 = instant.")]
    [SerializeField] private float turnSmoothing = 0.18f;

    private Quaternion _targetRotation;
    private bool _hasTarget;

    private void OnEnable()
    {
        _hasTarget = false;
        FacePlayer();
    }

    private void LateUpdate()
    {
        UpdateFacing();
    }

    /// <summary>
    /// Makes a named world panel anchor face the player with a fixed tilt.
    /// Menu scenes call this on Awake so the panel leans toward the player
    /// without needing a scene rebuild.
    /// </summary>
    public static void AttachToAnchor(string anchorName, float tilt)
    {
        if (string.IsNullOrEmpty(anchorName)) return;

        GameObject go = GameObject.Find(anchorName);
        if (go == null) return;

        WorldBillboard billboard = go.GetComponent<WorldBillboard>();
        if (billboard == null) billboard = go.AddComponent<WorldBillboard>();
        billboard.tiltDegrees = tilt;
        billboard.FacePlayer();
    }

    public void FacePlayer()
    {
        Quaternion desired;
        if (!TryComputeDesiredRotation(out desired)) return;

        _targetRotation = desired;
        _hasTarget = true;
        transform.rotation = desired;
    }

    private void UpdateFacing()
    {
        Quaternion desired;
        if (!TryComputeDesiredRotation(out desired)) return;

        if (!_hasTarget)
        {
            FacePlayer();
            return;
        }

        // Re-aim only once the head turned far enough; the panel then eases toward
        // the new angle instead of copying every tiny head movement frame by frame.
        float delta = Quaternion.Angle(transform.rotation, desired);
        if (delta >= Mathf.Max(0.5f, refaceThresholdDegrees))
            _targetRotation = desired;

        float t = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(0.0001f, turnSmoothing));
        transform.rotation = Quaternion.Slerp(transform.rotation, _targetRotation, t);
    }

    private bool TryComputeDesiredRotation(out Quaternion rotation)
    {
        rotation = transform.rotation;

        Transform head = ResolveHead();
        if (head == null) return false;

        // World-space Canvases are readable from their -Z side, so the panel's
        // +Z points away from the viewer (from the player toward the panel).
        Vector3 awayFromPlayer = transform.position - head.position;
        awayFromPlayer.y = 0f;
        if (awayFromPlayer.sqrMagnitude < 0.0001f) return false;

        Quaternion yaw = Quaternion.LookRotation(awayFromPlayer.normalized, Vector3.up);
        rotation = yaw * Quaternion.Euler(tiltDegrees, 0f, 0f);
        return true;
    }

    private Transform ResolveHead()
    {
        if (playerHead != null) return playerHead;

        Camera cam = Camera.main;
        if (cam != null)
        {
            playerHead = cam.transform;
            return playerHead;
        }

        return null;
    }
}
