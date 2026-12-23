using UnityEngine;

/// <summary>
/// Gives the menu environments a little life: slow hologram rotation and optional gentle bobbing.
/// </summary>
public class HoloSpin : MonoBehaviour
{
    [SerializeField] private Vector3 degreesPerSecond = new Vector3(0f, 12f, 0f);
    [SerializeField] private float bobAmplitude = 0f;
    [SerializeField] private float bobSpeed = 1f;

    private Vector3 _startLocalPosition;

    /// <summary>Editor/builder helper to configure the motion before the scene is saved.</summary>
    public void Configure(Vector3 rotationDegreesPerSecond, float bob = 0f, float bobFrequency = 1f)
    {
        degreesPerSecond = rotationDegreesPerSecond;
        bobAmplitude = bob;
        bobSpeed = bobFrequency;
    }

    private void Awake()
    {
        _startLocalPosition = transform.localPosition;
    }

    private void Update()
    {
        if (degreesPerSecond.sqrMagnitude > 0.0001f)
            transform.Rotate(degreesPerSecond * Time.deltaTime, Space.Self);

        if (bobAmplitude > 0f)
        {
            Vector3 p = _startLocalPosition;
            p.y += Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
            transform.localPosition = p;
        }
    }
}
