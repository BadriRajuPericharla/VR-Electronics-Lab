using UnityEngine;

/// <summary>
/// Keeps a world-space UI anchor in front of the player's view.
/// Position and yaw follow the player head continuously, while the panel stays
/// upright and at a comfortable fixed distance instead of tilting with head pitch/roll.
/// </summary>
public class UIFollowPlayer : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private Transform playerHead;

    [Header("Placement")]
    [Tooltip("Forward distance from the player's eyes to the UI anchor.")]
    [SerializeField] private float distance = 2f;
    [Tooltip("Horizontal offset to the player's right (negative = left).")]
    [SerializeField] private float lateralOffset = 0f;
    [Tooltip("Vertical offset from the player's eyes.")]
    [SerializeField] private float verticalOffset = 0f;

    private void OnEnable()
    {
        SnapToPlayer();
    }

    private void LateUpdate()
    {
        SnapToPlayer();
    }

    /// <summary>
    /// Immediately places the anchor in front of the player. Also safe to call from UI logic.
    /// </summary>
    public void SnapToPlayer()
    {
        Transform head = ResolveHead();
        if (head == null) return;

        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;
        forward.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        Vector3 targetPosition = head.position
            + forward * distance
            + right * lateralOffset
            + Vector3.up * verticalOffset;

        transform.SetPositionAndRotation(targetPosition, Quaternion.LookRotation(forward, Vector3.up));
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

#if UNITY_EDITOR
    private void OnValidate()
    {
        distance = Mathf.Max(0.2f, distance);
    }
#endif
}
