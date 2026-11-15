using UnityEngine;

/// <summary>
/// Horizontal, camera-relative movement and facing. Pure logic driven by <see cref="PlayerController"/>;
/// it knows nothing about input devices.
/// </summary>
public class PlayerMovement : MonoBehaviour
{
    [Header("Speed")]
    [Tooltip("Speed at full stick / key deflection without sprint (m/s).")]
    [SerializeField, Range(0.5f, 15f)] private float walkSpeed = 4f;
    [Tooltip("Speed at full deflection while sprinting (m/s).")]
    [SerializeField, Range(1f, 25f)] private float sprintSpeed = 7.5f;
    [Tooltip("Minimum input magnitude for sprint to apply.")]
    [SerializeField, Range(0f, 1f)] private float sprintInputThreshold = 0.5f;

    [Header("Smoothing")]
    [Tooltip("Seconds to reach target speed when speeding up. 0 = instant.")]
    [SerializeField, Range(0f, 0.5f)] private float accelerationTime = 0.1f;
    [Tooltip("Seconds to reach target speed when slowing down. 0 = instant.")]
    [SerializeField, Range(0f, 0.5f)] private float decelerationTime = 0.08f;
    [Tooltip("Fraction of ground control available in the air (lower = floatier).")]
    [SerializeField, Range(0f, 1f)] private float airControl = 0.6f;
    [Tooltip("Seconds for the character to turn toward the movement direction.")]
    [SerializeField, Range(0f, 0.5f)] private float rotationSmoothTime = 0.08f;

    public Vector3 Velocity => velocity;
    public float HorizontalSpeed => new Vector3(velocity.x, 0f, velocity.z).magnitude;
    public float WalkSpeed => walkSpeed;
    public float SprintSpeed => sprintSpeed;
    public bool IsSprinting { get; private set; }

    private Vector3 velocity;
    private Vector3 smoothVelocityRef;
    private float turnVelocityRef;

    /// <summary>Computes this frame's horizontal velocity and rotates the character.</summary>
    /// <param name="airControlOverride">Air control to use instead of the default while airborne (e.g. hovering). Negative = default.</param>
    /// <param name="allowRotation">False keeps the current facing (e.g. while an attack is committed).</param>
    public Vector3 Tick(Vector2 moveInput, bool sprintHeld, float cameraYaw, bool grounded, float deltaTime,
                        float airControlOverride = -1f, bool allowRotation = true)
    {
        float inputMagnitude = Mathf.Clamp01(moveInput.magnitude);
        IsSprinting = sprintHeld && inputMagnitude >= sprintInputThreshold;

        Vector3 direction = Quaternion.Euler(0f, cameraYaw, 0f) * new Vector3(moveInput.x, 0f, moveInput.y);
        if (direction.sqrMagnitude > 1f) direction.Normalize();

        float maxSpeed = IsSprinting ? sprintSpeed : walkSpeed;
        Vector3 target = direction * maxSpeed;

        bool speedingUp = target.sqrMagnitude > velocity.sqrMagnitude;
        float smoothTime = speedingUp ? accelerationTime : decelerationTime;
        float control = airControlOverride >= 0f ? airControlOverride : airControl;
        if (!grounded) smoothTime /= Mathf.Max(control, 0.01f);

        velocity = smoothTime <= 0f
            ? target
            : Vector3.SmoothDamp(velocity, target, ref smoothVelocityRef, smoothTime, Mathf.Infinity, deltaTime);
        velocity.y = 0f;

        if (allowRotation && inputMagnitude > 0.01f)
        {
            float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float yaw = rotationSmoothTime <= 0f
                ? targetYaw
                : Mathf.SmoothDampAngle(transform.eulerAngles.y, targetYaw, ref turnVelocityRef, rotationSmoothTime, Mathf.Infinity, deltaTime);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        return velocity;
    }

    public void ResetVelocity()
    {
        velocity = smoothVelocityRef = Vector3.zero;
    }

    private void OnValidate()
    {
        if (sprintSpeed < walkSpeed) sprintSpeed = walkSpeed;
    }
}
