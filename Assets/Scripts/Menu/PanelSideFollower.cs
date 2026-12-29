using UnityEngine;

/// <summary>
/// Slides a fixed world-placed panel anchor to a comfortable spot beside the
/// player (left side for the assistant panel, right side for the shop).
///
/// The move is triggered explicitly (on a step change or when the shop opens)
/// and slides smoothly with unscaled time so a panel never "swims" while the
/// player is just looking around. Rotation is still handled by WorldBillboard
/// on the same anchor.
/// </summary>
public class PanelSideFollower : MonoBehaviour
{
    [SerializeField] private Transform playerHead;

    [Header("Offset from the player (metres)")]
    [SerializeField] private float forward = 1.55f;
    [Tooltip("Negative = player's left, positive = player's right.")]
    [SerializeField] private float lateral = -1.25f;
    [SerializeField] private float up = -0.05f;

    [Header("Motion")]
    [SerializeField] private float moveDuration = 0.55f;

    private Vector3 _fromPos;
    private Vector3 _toPos;
    private float _elapsed;
    private bool _moving;

    public void Configure(Transform head, float forwardDistance, float lateralOffset, float upOffset, float duration)
    {
        playerHead = head;
        forward = forwardDistance;
        lateral = lateralOffset;
        up = upOffset;
        moveDuration = Mathf.Max(0.05f, duration);
    }

    /// <summary>Smoothly slides the anchor to the player's side spot.</summary>
    public void MoveToPlayerSide()
    {
        _fromPos = transform.position;
        _toPos = ComputeTarget();
        if ((_toPos - _fromPos).sqrMagnitude < 0.0001f)
        {
            _moving = false;
            return;
        }
        _elapsed = 0f;
        _moving = true;
    }

    /// <summary>Jumps straight to the player's side spot.</summary>
    public void SnapToPlayerSide()
    {
        transform.position = ComputeTarget();
        _moving = false;
    }

    public void Cancel()
    {
        _moving = false;
    }

    private void Update()
    {
        if (!_moving) return;

        _elapsed += Time.unscaledDeltaTime;
        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_elapsed / Mathf.Max(0.01f, moveDuration)));
        transform.position = Vector3.Lerp(_fromPos, _toPos, k);
        if (k >= 1f) _moving = false;
    }

    private Vector3 ComputeTarget()
    {
        Transform head = ResolveHead();
        if (head == null) return transform.position;

        Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;
        flatForward.Normalize();

        Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward).normalized;
        return head.position + flatForward * forward + flatRight * lateral + Vector3.up * up;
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
