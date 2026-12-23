using UnityEngine;

/// <summary>
/// How the motorcycle looks while it moves (no physics, all procedural on a pivot above the contact patch):
///   • leans into the steering (roll grows with the sideways speed and settles back upright when steering stops),
///     and yaws a little towards where it is heading;
///   • pitches nose-up on take-off and nose-down as it falls, compresses its suspension on landing;
///   • spins both wheels at the road speed; a small engine shimmer;
///   • wobbles after a hit, blinks while invulnerable, and topples over in a crash.
/// Also drives the rider's lean and air tuck (<see cref="RiderRig"/>).
/// </summary>
[DefaultExecutionOrder(50)] // after BikeController has moved the bike
public class BikeVisual : MonoBehaviour
{
    [SerializeField] private BikeController bike;
    [Tooltip("Child that rolls / pitches (holds the model and the rider), pivot on the ground under the bike's centre.")]
    [SerializeField] private Transform leanPivot;
    [SerializeField] private Transform frontWheel;
    [SerializeField] private Transform rearWheel;
    [SerializeField, Range(0.1f, 1f)] private float wheelRadius = 0.36f;
    [SerializeField] private RiderRig rider;
    [Tooltip("Renderers hidden on and off while the bike is invulnerable.")]
    [SerializeField] private Renderer[] blinkRenderers = new Renderer[0];

    [Header("Feel")]
    [SerializeField, Range(0f, 45f)] private float maxLean = 26f;
    [SerializeField, Range(0.01f, 0.5f)] private float leanSmoothing = 0.09f;
    [SerializeField, Range(0f, 1f)] private float headingYaw = 0.7f;
    [SerializeField, Range(0f, 30f)] private float airPitch = 11f;
    [SerializeField, Range(0f, 0.4f)] private float landingDip = 0.16f;
    [SerializeField, Range(1f, 30f)] private float suspensionStiffness = 16f;

    /// <summary>
    /// While set, the bike takes exactly this pose (local Euler angles of the lean pivot) instead of the steering's: the
    /// ending's jump and slide (<see cref="ChaseFinale"/>). Wheels, suspension and the rider keep working.
    /// </summary>
    public Vector3? CinematicPose { get; set; }
    /// <summary>Brakes locked (the slide): the wheels stand still at their modelled angle.</summary>
    public bool WheelsLocked { get; set; }

    private float lean, leanVel, pitch, pitchVel;
    private float compression, compressionVel;
    private float wobble;
    private float crashT;
    private float wheelAngle;
    private float blinkTimer;

    private void Awake()
    {
        if (bike == null) bike = GetComponent<BikeController>();
    }

    private void OnEnable()
    {
        if (bike == null) return;
        bike.Jump.Landed += OnLanded;
        bike.HitHazard += OnHit;
        bike.FellIntoGap += OnFall;
    }

    private void OnDisable()
    {
        if (bike == null) return;
        bike.Jump.Landed -= OnLanded;
        bike.HitHazard -= OnHit;
        bike.FellIntoGap -= OnFall;
    }

    private void OnLanded(float impact) => compressionVel -= Mathf.Clamp(impact, 0f, 14f) * landingDip;
    private void OnHit(ChaseHazard h) => wobble = 1f;
    private void OnFall() => wobble = 1f;

    private void LateUpdate()
    {
        Tick(Time.deltaTime);
    }

    /// <summary>Updates the look for one frame (public for the editor's cutscene preview).</summary>
    public void Tick(float dt)
    {
        if (dt <= 0f || bike == null || leanPivot == null) return;

        float steer = bike.MaxSteerSpeed > 0f ? bike.SteerVelocity / bike.MaxSteerSpeed : 0f;
        float targetLean = -steer * maxLean;
        lean = Mathf.SmoothDamp(lean, targetLean, ref leanVel, leanSmoothing, Mathf.Infinity, dt);

        float speed = Mathf.Max(1f, bike.Speed);
        float yaw = Mathf.Atan2(bike.SteerVelocity, speed) * Mathf.Rad2Deg * headingYaw;

        float targetPitch = bike.Jump.Airborne ? Mathf.Clamp(-bike.Jump.VerticalSpeed * 1.4f, -airPitch, airPitch) : 0f;
        pitch = Mathf.SmoothDamp(pitch, targetPitch, ref pitchVel, 0.12f, Mathf.Infinity, dt);

        // Suspension: a damped spring pulled back to 0 (landing pushes it down).
        compressionVel += (-compression * suspensionStiffness * suspensionStiffness - compressionVel * 2f * suspensionStiffness * 0.55f) * dt;
        compression = Mathf.Clamp(compression + compressionVel * dt, -0.25f, 0.1f);

        wobble = Mathf.MoveTowards(wobble, 0f, dt * 1.3f);
        float wobbleRoll = Mathf.Sin(Time.time * 26f) * 9f * wobble * wobble;

        float roll = lean + wobbleRoll;
        if (bike.CurrentMode == BikeController.Mode.Crashed)
        {
            crashT = Mathf.MoveTowards(crashT, 1f, dt * 2.2f);
            roll = Mathf.Lerp(roll, 82f * Mathf.Sign(lean == 0f ? 1f : -lean), crashT * crashT);
        }

        leanPivot.localPosition = new Vector3(0f, compression, 0f);
        leanPivot.localRotation = Quaternion.Euler(-pitch, yaw, roll);
        if (CinematicPose.HasValue)
        {
            leanPivot.localRotation = Quaternion.Euler(CinematicPose.Value);
            lean = Mathf.Clamp(CinematicPose.Value.z, -maxLean, maxLean);
            leanVel = 0f;
        }

        wheelAngle += bike.Speed / Mathf.Max(0.05f, wheelRadius) * Mathf.Rad2Deg * dt;
        wheelAngle = WheelsLocked ? 0f : Mathf.Repeat(wheelAngle, 360f);
        // The model faces -Z inside the bike (imported that way), so rolling forward is a negative turn about its X.
        if (frontWheel != null) frontWheel.localRotation = Quaternion.Euler(-wheelAngle, 0f, 0f);
        if (rearWheel != null) rearWheel.localRotation = Quaternion.Euler(-wheelAngle, 0f, 0f);

        if (rider != null)
        {
            rider.Lean = maxLean > 0f ? Mathf.Clamp(lean / maxLean, -1f, 1f) : 0f;
            rider.Tuck = Mathf.MoveTowards(rider.Tuck, bike.Jump.Airborne ? 1f : 0f, dt * 5f);
        }

        // Invulnerable blink.
        bool visible = true;
        if (bike.Invulnerable && bike.CurrentMode == BikeController.Mode.Riding)
        {
            blinkTimer += dt;
            visible = Mathf.Repeat(blinkTimer * 12f, 1f) > 0.35f;
        }
        else blinkTimer = 0f;
        foreach (var r in blinkRenderers) if (r != null && r.enabled != visible) r.enabled = visible;
    }
}
