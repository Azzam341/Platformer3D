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

    [Header("Shake")]
    [Tooltip("Shake oscillation speed (noise cycles per second).")]
    [SerializeField, Range(1f, 60f)] private float shakeFrequency = 28f;
    [Tooltip("Rotational shake per metre of shake amplitude (degrees).")]
    [SerializeField, Range(0f, 30f)] private float shakeRotation = 6f;
    [Tooltip("Global multiplier for every shake request (0 = shake disabled).")]
    [SerializeField, Range(0f, 2f)] private float shakeScale = 1f;

    [Header("Aim view (Gun mode)")]
    [Tooltip("Extra focus offset while aiming (x = to the right of the view, y = up): the camera moves over the right " +
             "shoulder and a little higher, so the crosshair isn't covered by the character.")]
    [SerializeField] private Vector3 aimOffset = new Vector3(0.55f, 0.5f, 0f);
    [Tooltip("Camera distance while aiming.")]
    [SerializeField, Range(1f, 15f)] private float aimDistance = 4.3f;

    public float Yaw => yaw;
    private float aimBlend;

    /// <summary>0 = normal view, 1 = aim view (set every frame by PlayerWeaponMode while the gun is out).</summary>
    public void SetAimBlend(float blend) => aimBlend = Mathf.Clamp01(blend);

    private float yaw, pitch;
    private float smoothYaw, smoothPitch, yawVelocity, pitchVelocity;
    private Vector3 focus, focusVelocity;
    private readonly RaycastHit[] hits = new RaycastHit[16];
    private float shakeAmplitude, shakeDuration, shakeTimeLeft, shakeSeed;

    /// <summary>Player setting: multiplies the follow and aim distances (Settings > Gameplay > Camera distance).</summary>
    public float DistanceScale { get; set; } = 1f;
    /// <summary>Player setting: multiplies every shake (Settings > Gameplay > Camera shake; 0 = off).</summary>
    public float UserShakeScale { get; set; } = 1f;

    /// <summary>
    /// Shakes the camera. Uses unscaled time, so it keeps playing during hitstop. A new request only
    /// replaces the current shake if it is stronger than what is left of it.
    /// </summary>
    /// <param name="amplitude">Peak positional offset in metres.</param>
    /// <param name="duration">Seconds until the shake has fully decayed.</param>
    public void Shake(float amplitude, float duration)
    {
        if (amplitude <= 0f || duration <= 0f) return;
        if (amplitude < CurrentShakeAmplitude()) return;
        shakeAmplitude = amplitude;
        shakeDuration = shakeTimeLeft = duration;
        shakeSeed = Random.value * 100f;
    }

    /// <summary>Puts the camera straight behind the target at the starting pitch, without smoothing (respawn).</summary>
    public void SnapBehindTarget()
    {
        if (target == null) return;
        yaw = smoothYaw = target.eulerAngles.y;
        pitch = smoothPitch = startPitch;
        yawVelocity = pitchVelocity = 0f;
        focus = target.position + targetOffset;
        focusVelocity = Vector3.zero;
        shakeTimeLeft = 0f;
    }

    private float CurrentShakeAmplitude() =>
        shakeTimeLeft > 0f ? shakeAmplitude * (shakeTimeLeft / shakeDuration) : 0f;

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
            if (input.RecenterCameraPressed)
            {
                yaw = target.eulerAngles.y;
                pitch = startPitch;
            }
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
        if (aimBlend > 0f) desiredFocus += ResolveAimOffset(desiredFocus, Quaternion.Euler(0f, smoothYaw, 0f) * new Vector3(aimOffset.x, aimOffset.y, 0f) * aimBlend);
        focus = followSmoothTime > 0f
            ? Vector3.SmoothDamp(focus, desiredFocus, ref focusVelocity, followSmoothTime, Mathf.Infinity, dt)
            : desiredFocus;

        Quaternion rotation = Quaternion.Euler(smoothPitch, smoothYaw, 0f);
        Vector3 back = rotation * Vector3.back;
        float actualDistance = ResolveCollision(focus, back, Mathf.Lerp(distance, aimDistance, aimBlend) * DistanceScale);

        Vector3 position = focus + back * actualDistance;
        ApplyShake(ref position, ref rotation, dt);
        transform.SetPositionAndRotation(position, rotation);
    }

    private void ApplyShake(ref Vector3 position, ref Quaternion rotation, float dt)
    {
        if (shakeTimeLeft <= 0f) return;
        shakeTimeLeft = Mathf.Max(0f, shakeTimeLeft - dt);

        float k = shakeTimeLeft / shakeDuration;
        float strength = shakeAmplitude * k * k * shakeScale * UserShakeScale; // quadratic decay: sharp hit, quick settle
        float t = (shakeDuration - shakeTimeLeft) * shakeFrequency;
        float x = Mathf.PerlinNoise(shakeSeed, t) * 2f - 1f;
        float y = Mathf.PerlinNoise(shakeSeed + 31.7f, t) * 2f - 1f;
        float r = Mathf.PerlinNoise(shakeSeed + 63.1f, t) * 2f - 1f;

        position += rotation * new Vector3(x, y, 0f) * strength;
        rotation *= Quaternion.Euler(-y * strength * shakeRotation, x * strength * shakeRotation, r * strength * shakeRotation);
    }

    /// <summary>Shortens the shoulder offset if a wall is in the way, so the camera never ends up inside it.</summary>
    private Vector3 ResolveAimOffset(Vector3 from, Vector3 offset)
    {
        float length = offset.magnitude;
        if (length < 1e-4f) return offset;
        Vector3 dir = offset / length;
        int count = Physics.SphereCastNonAlloc(from, collisionRadius, dir, hits, length, collisionMask, QueryTriggerInteraction.Ignore);
        float closest = length;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].transform.IsChildOf(target.root)) continue;
            if (hits[i].distance > 0f && hits[i].distance < closest) closest = hits[i].distance;
        }
        return dir * Mathf.Max(0f, closest - 0.05f);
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
