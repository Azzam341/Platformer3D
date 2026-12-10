using UnityEngine;

/// <summary>
/// The title screen's slow cinematic camera: it drifts back and forth on an arc around a subject (the broken pod),
/// easing out at each end, so the set behind it slides past with real parallax. The view is turned a fixed angle to
/// the left of the subject, which keeps the subject right of centre and leaves the left of the screen to the menu.
/// A light hand-held sway and an opening push-in finish it. Unscaled time; needs no input and never stops.
/// </summary>
public class TitleCameraDrift : MonoBehaviour
{
    [Header("Arc around the subject (world space)")]
    [Tooltip("The point the camera circles and frames (its height is the height the camera looks at).")]
    [SerializeField] private Vector3 subject = new Vector3(3f, 1.9f, 6.8f);
    [SerializeField, Min(1f)] private float distance = 8.5f;
    [Tooltip("Degrees around the subject at each end of the drift (0 = straight south of it, positive = to the east).")]
    [SerializeField] private float angleA = -8f;
    [SerializeField] private float angleB = 12f;
    [Tooltip("Camera height (world) at each end.")]
    [SerializeField] private float heightA = 1.6f;
    [SerializeField] private float heightB = 1.95f;
    [Tooltip("Degrees the view is turned left of the subject, so the subject sits right of centre.")]
    [SerializeField, Range(-40f, 40f)] private float frameOffset = 17f;
    [Tooltip("Seconds for one pass from A to B (the camera then drifts back).")]
    [SerializeField, Min(2f)] private float travelTime = 30f;

    [Header("Feel")]
    [Tooltip("Hand-held sway in metres.")]
    [SerializeField, Range(0f, 0.2f)] private float sway = 0.03f;
    [SerializeField, Range(0.05f, 2f)] private float swaySpeed = 0.3f;
    [Tooltip("The camera starts this far behind its path and pushes in over Intro Time.")]
    [SerializeField, Range(0f, 4f)] private float introDistance = 1.4f;
    [SerializeField, Range(0f, 10f)] private float introTime = 5f;

    private float startTime;

    private void OnEnable() => startTime = Time.unscaledTime;

    /// <summary>The camera's pose at drift phase <paramref name="e"/> (0 = end A, 1 = end B), without sway or intro.</summary>
    public Pose PoseAt(float e)
    {
        float angle = Mathf.Lerp(angleA, angleB, e);
        Vector3 pos = subject + Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, -distance);
        pos.y = Mathf.Lerp(heightA, heightB, e);
        Quaternion rot = Quaternion.Euler(0f, -frameOffset, 0f) * Quaternion.LookRotation(subject - pos, Vector3.up);
        return new Pose(pos, rot);
    }

    private void LateUpdate()
    {
        float t = Time.unscaledTime - startTime;
        float phase = Mathf.PingPong(t / travelTime, 1f);
        var pose = PoseAt(0.5f - 0.5f * Mathf.Cos(phase * Mathf.PI)); // eases out at both ends
        Vector3 pos = pose.position;
        Quaternion rot = pose.rotation;

        float s = t * swaySpeed;
        pos += rot * new Vector3(Mathf.PerlinNoise(s, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, s) - 0.5f, 0f) * (sway * 2f);
        rot *= Quaternion.Euler((Mathf.PerlinNoise(9.3f, s * 0.7f) - 0.5f) * sway * 20f, (Mathf.PerlinNoise(s * 0.7f, 5.1f) - 0.5f) * sway * 20f, 0f);

        if (introTime > 0f && t < introTime)
        {
            float k = 1f - Mathf.Clamp01(t / introTime);
            k = k * k * (3f - 2f * k);
            pos -= rot * Vector3.forward * (introDistance * k);
        }
        transform.SetPositionAndRotation(pos, rot);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(subject, 0.15f);
        Vector3 prev = PoseAt(0f).position;
        for (int i = 1; i <= 12; i++)
        {
            Vector3 p = PoseAt(i / 12f).position;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
