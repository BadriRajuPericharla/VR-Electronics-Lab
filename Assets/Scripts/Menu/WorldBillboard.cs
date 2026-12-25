using UnityEngine;

/// <summary>
/// Keeps a world-placed UI panel (for example the guided experiment board)
/// facing the player. Position never changes; only yaw turns toward the player
/// so the panel stays upright and readable while walking around the bench.
/// </summary>
public class WorldBillboard : MonoBehaviour
{
    [SerializeField] private Transform playerHead;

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

        transform.rotation = Quaternion.LookRotation(awayFromPlayer.normalized, Vector3.up);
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
