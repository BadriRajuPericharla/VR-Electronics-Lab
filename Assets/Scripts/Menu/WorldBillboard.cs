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

    private void OnEnable()
    {
        FacePlayer();
    }

    private void LateUpdate()
    {
        FacePlayer();
    }

    public void FacePlayer()
    {
        Transform head = ResolveHead();
        if (head == null) return;

        // World-space Canvases are readable from their -Z side, so the panel's
        // +Z points away from the viewer (from the player toward the panel).
        Vector3 awayFromPlayer = transform.position - head.position;
        awayFromPlayer.y = 0f;
        if (awayFromPlayer.sqrMagnitude < 0.0001f) return;

        Quaternion yaw = Quaternion.LookRotation(awayFromPlayer.normalized, Vector3.up);
        transform.rotation = yaw * Quaternion.Euler(tiltDegrees, 0f, 0f);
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
