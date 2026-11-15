using UnityEngine;

/// <summary>
/// Orbiting third-person camera. Rotation comes only from <see cref="PlayerInputHandler.CameraInput"/>
/// (already in degrees and sensitivity-scaled), so mouse, gamepad and touch all behave identically.
/// </summary>
public class ThirdPersonCamera : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerInputHandler input;
    [SerializeField] private Transform target;

    [Header("Framing")]
    [Tooltip("Point on the target the camera orbits around (local offset, metres).")]
    [SerializeField] private Vector3 targetOffset = new Vector3(0f, 1.2f, 0f);
    [SerializeField, Range(1f, 15f)] private float distance = 4.5f;
    [Tooltip("Seconds for the orbit point to catch up with the target. 0 = rigid follow.")]
    [SerializeField, Range(0f, 0.5f)] private float followSmoothTime = 0.05f;

    [Header("Rotation")]
    [SerializeField, Range(-89f, 0f)] private float minPitch = -30f;
    [SerializeField, Range(0f, 89f)] private float maxPitch = 70f;
    [SerializeField, Range(-89f, 89f)] private float startPitch = 15f;
    [Tooltip("Seconds of rotation smoothing. 0 = raw input (most responsive).")]
    [SerializeField, Range(0f, 0.2f)] private float rotationSmoothTime = 0.03f;

    [Header("Collision")]
    [SerializeField] private LayerMask collisionMask = ~0;
    [SerializeField, Range(0.05f, 1f)] private float collisionRadius = 0.25f;
    [SerializeField, Range(0.1f, 3f)] private float minDistance = 0.6f;

    public float Yaw => yaw;

    private float yaw, pitch;
    private float smoothYaw, smoothPitch, yawVelocity, pitchVelocity;
    private Vector3 focus, focusVelocity;
    private readonly RaycastHit[] hits = new RaycastHit[16];

    private void Awake()
    {
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
    }

    private void Start()
    {
        yaw = smoothYaw = target != null ? target.eulerAngles.y : transform.eulerAngles.y;
        pitch = smoothPitch = startPitch;
        if (target != null) focus = target.position + targetOffset;
    }

    private void LateUpdate()
    {
        if (target == null) return;
        float dt = Time.unscaledDeltaTime;

        if (input != null)
        {
            Vector2 look = input.CameraInput;
            yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, minPitch, maxPitch); // positive y = look up
        }

        if (rotationSmoothTime > 0f)
        {
            smoothYaw = Mathf.SmoothDampAngle(smoothYaw, yaw, ref yawVelocity, rotationSmoothTime, Mathf.Infinity, dt);
            smoothPitch = Mathf.SmoothDamp(smoothPitch, pitch, ref pitchVelocity, rotationSmoothTime, Mathf.Infinity, dt);
        }
        else
        {
            smoothYaw = yaw;
            smoothPitch = pitch;
        }

        Vector3 desiredFocus = target.position + targetOffset;
        focus = followSmoothTime > 0f
            ? Vector3.SmoothDamp(focus, desiredFocus, ref focusVelocity, followSmoothTime, Mathf.Infinity, dt)
            : desiredFocus;

        Quaternion rotation = Quaternion.Euler(smoothPitch, smoothYaw, 0f);
        Vector3 back = rotation * Vector3.back;
        float actualDistance = ResolveCollision(focus, back, distance);

        transform.SetPositionAndRotation(focus + back * actualDistance, rotation);
    }

    private float ResolveCollision(Vector3 origin, Vector3 direction, float maxDistance)
    {
        int count = Physics.SphereCastNonAlloc(origin, collisionRadius, direction, hits, maxDistance,
            collisionMask, QueryTriggerInteraction.Ignore);
        float closest = maxDistance;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].transform.IsChildOf(target.root)) continue; // ignore the player itself
            if (hits[i].distance > 0f && hits[i].distance < closest) closest = hits[i].distance;
        }
        return Mathf.Max(closest, minDistance);
    }

    private void OnValidate()
    {
        startPitch = Mathf.Clamp(startPitch, minPitch, maxPitch);
    }
}
