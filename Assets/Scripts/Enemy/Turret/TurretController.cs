using System;
using UnityEngine;

/// <summary>
/// Stationary turret brain (logic only; visuals and audio live in <see cref="TurretPresentation"/>).
/// Idle -> Tracking -> Telegraph -> Firing -> Cooldown -> (Tracking | Idle), any state -> Dead.
/// It turns its yaw pivot slowly toward the player, commits to a short telegraph, fires a burst through
/// <see cref="TurretWeapon"/> while barely re-aiming, then rests. Rotation is deliberately slower than a
/// sprinting player circling it, and aim is nearly locked during the attack, so every burst can be dodged.
/// The pivots must use +Z as forward (the Muzzle too).
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class TurretController : MonoBehaviour
{
    public enum State { Idle, Tracking, Telegraph, Firing, Cooldown, Dead }

    [Header("Detection")]
    [SerializeField] private EnemyTargetSensor sensor = new EnemyTargetSensor(14f, 18f, true);

    [Header("Pivots")]
    [Tooltip("Rotates around world up to aim. Empty = this object (not recommended: it turns the whole turret).")]
    [SerializeField] private Transform yawPivot;
    [Tooltip("Optional child of the yaw pivot that tilts up/down (local X). Empty = no visible pitch.")]
    [SerializeField] private Transform pitchPivot;
    [Tooltip("Weapon that spawns the projectiles. Empty = the TurretWeapon on this object.")]
    [SerializeField] private TurretWeapon weapon;

    [Header("Rotation")]
    [Tooltip("Yaw/pitch speed while tracking (degrees per second).")]
    [SerializeField, Range(10f, 360f)] private float rotationSpeed = 60f;
    [Tooltip("Fraction of the rotation speed while telegraphing and firing. Low = near-locked aim.")]
    [SerializeField, Range(0f, 1f)] private float attackTrackingMultiplier = 0.15f;
    [Tooltip("Fraction of the rotation speed during the cooldown.")]
    [SerializeField, Range(0f, 1f)] private float cooldownTrackingMultiplier = 0.5f;
    [Tooltip("Fraction of the rotation speed when returning to the rest direction while idle.")]
    [SerializeField, Range(0f, 1f)] private float idleReturnMultiplier = 0.5f;
    [Tooltip("Fire only when the barrel is within this many degrees (horizontal) of the target.")]
    [SerializeField, Range(1f, 45f)] private float aimTolerance = 8f;
    [Tooltip("Largest upward/downward pitch of the barrel (degrees).")]
    [SerializeField, Range(0f, 60f)] private float maxPitch = 30f;

    [Header("Attack")]
    [Tooltip("Only start an attack when the target is within this horizontal distance (m).")]
    [SerializeField, Range(2f, 40f)] private float maxFiringRange = 12f;
    [Tooltip("Seconds of warning before the burst. Cannot be cancelled by the target leaving range.")]
    [SerializeField, Range(0.1f, 2f)] private float telegraphDuration = 0.6f;
    [Tooltip("Shots per burst (the first fires as soon as the telegraph ends).")]
    [SerializeField, Range(1, 10)] private int burstShotCount = 3;
    [Tooltip("Seconds between shots in a burst.")]
    [SerializeField, Range(0.05f, 1f)] private float delayBetweenShots = 0.22f;

    [Header("Projectile")]
    [SerializeField, Range(2f, 40f)] private float projectileSpeed = 11f;
    [SerializeField, Range(1f, 100f)] private float projectileDamage = 10f;
    [Tooltip("Knockback speed (m/s) applied to the player on a hit.")]
    [SerializeField, Range(0f, 20f)] private float projectileKnockback = 6f;
    [Tooltip("Seconds before an unspent projectile disappears.")]
    [SerializeField, Range(0.5f, 10f)] private float projectileLifetime = 3f;
    [Tooltip("Random cone (degrees) added to every shot.")]
    [SerializeField, Range(0f, 15f)] private float projectileSpread = 3f;

    [Header("Recovery")]
    [Tooltip("Seconds of no firing after a burst: the player's window to approach and melee.")]
    [SerializeField, Range(0.3f, 6f)] private float burstCooldown = 2.2f;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private State state = State.Idle;

    /// <summary>(previous, next)</summary>
    public event Action<State, State> StateChanged;

    public State CurrentState => state;
    public Transform YawPivot => yawPivot;
    public Transform PitchPivot => pitchPivot;
    public Transform Muzzle => weapon != null ? weapon.Muzzle : (pitchPivot != null ? pitchPivot : yawPivot);
    public float TelegraphDuration => telegraphDuration;
    public float TelegraphProgress => state == State.Telegraph ? Mathf.Clamp01(stateTime / telegraphDuration) : 0f;
    public int ShotsFiredInBurst => shotsFired;

    private EnemyHealth health;
    private Quaternion restLocalRotation;
    private float pitch, lockedPitch, stateTime, shotTimer;
    private int shotsFired;

    private void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (weapon == null) TryGetComponent(out weapon);
        if (yawPivot == null) yawPivot = transform;
        restLocalRotation = yawPivot.localRotation;
        sensor.Init(this);
    }

    private void OnEnable() => health.Died += OnDied;
    private void OnDisable() => health.Died -= OnDied;

    private void OnDied() => ChangeState(State.Dead);

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || state == State.Dead) return;
        stateTime += dt;
        Vector3 position = transform.position;

        switch (state)
        {
            case State.Idle: TickIdle(position, dt); break;
            case State.Tracking: TickTracking(position, dt); break;
            case State.Telegraph: TickTelegraph(dt); break;
            case State.Firing: TickFiring(dt); break;
            case State.Cooldown: TickCooldown(position, dt); break;
        }
    }

    private void TickIdle(Vector3 position, float dt)
    {
        if (sensor.InDetection(position, false)) { ChangeState(State.Tracking); return; }
        ReturnToRest(dt);
    }

    private void TickTracking(Vector3 position, float dt)
    {
        if (!sensor.InDetection(position, true)) { ChangeState(State.Idle); return; }
        AimAtTarget(1f, dt, true);
        if (CanStartAttack(position)) ChangeState(State.Telegraph);
    }

    private void TickTelegraph(float dt)
    {
        if (!sensor.HasValidTarget) { ChangeState(State.Idle); return; } // target died: no shots at a corpse
        AimAtTarget(attackTrackingMultiplier, dt, false);
        if (stateTime < telegraphDuration) return;
        ChangeState(State.Firing);
        FireShot(); // shot 1 fires on entry
    }

    private void TickFiring(float dt)
    {
        if (!sensor.HasValidTarget) { ChangeState(State.Idle); return; }
        AimAtTarget(attackTrackingMultiplier, dt, false);
        shotTimer += dt;
        if (shotTimer >= delayBetweenShots) FireShot();
    }

    private void TickCooldown(Vector3 position, float dt)
    {
        if (sensor.HasValidTarget) AimAtTarget(cooldownTrackingMultiplier, dt, true);
        else ReturnToRest(dt);
        if (stateTime < burstCooldown) return;
        ChangeState(sensor.InDetection(position, true) ? State.Tracking : State.Idle);
    }

    private bool CanStartAttack(Vector3 position)
    {
        if (sensor.HorizontalDistance(position) > maxFiringRange) return false;
        if (HorizontalAimError() > aimTolerance) return false;
        return sensor.HasLineOfSight(Muzzle != null ? Muzzle.position : position);
    }

    private void FireShot()
    {
        shotTimer = 0f;
        shotsFired++;
        if (weapon != null)
            weapon.Fire(ShotDirection(), projectileSpeed, projectileDamage, projectileKnockback, projectileLifetime, projectileSpread);
        if (shotsFired >= burstShotCount) ChangeState(State.Cooldown);
    }

    /// <summary>Current barrel yaw (horizontal) pitched by the pitch locked at telegraph start.</summary>
    private Vector3 ShotDirection()
    {
        Vector3 forward = yawPivot.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        return Quaternion.AngleAxis(-lockedPitch, right) * forward; // negative = nose up
    }

    // ---- Rotation ----

    private void AimAtTarget(float speedScale, float dt, bool trackPitch)
    {
        float step = rotationSpeed * speedScale * dt;
        Vector3 flat = sensor.Target.position - yawPivot.position;
        flat.y = 0f;
        if (flat.sqrMagnitude > 1e-4f)
            yawPivot.rotation = Quaternion.RotateTowards(yawPivot.rotation, Quaternion.LookRotation(flat, Vector3.up), step);
        pitch = Mathf.MoveTowards(pitch, trackPitch ? PitchToAim() : lockedPitch, step);
        ApplyPitch();
    }

    private void ReturnToRest(float dt)
    {
        float step = rotationSpeed * idleReturnMultiplier * dt;
        Quaternion parent = yawPivot.parent != null ? yawPivot.parent.rotation : Quaternion.identity;
        yawPivot.rotation = Quaternion.RotateTowards(yawPivot.rotation, parent * restLocalRotation, step);
        pitch = Mathf.MoveTowards(pitch, 0f, step);
        ApplyPitch();
    }

    private void ApplyPitch()
    {
        if (pitchPivot != null) pitchPivot.localRotation = Quaternion.Euler(-pitch, 0f, 0f);
    }

    /// <summary>Pitch (degrees, up positive, clamped) from the barrel to the target's aim point.</summary>
    private float PitchToAim()
    {
        Transform from = Muzzle != null ? Muzzle : transform;
        Vector3 delta = sensor.AimPoint - from.position;
        float horizontal = new Vector2(delta.x, delta.z).magnitude;
        float angle = Mathf.Atan2(delta.y, Mathf.Max(horizontal, 0.01f)) * Mathf.Rad2Deg;
        return Mathf.Clamp(angle, -maxPitch, maxPitch);
    }

    private float HorizontalAimError()
    {
        Vector3 forward = yawPivot.forward;
        Vector3 toTarget = sensor.Target.position - yawPivot.position;
        forward.y = 0f;
        toTarget.y = 0f;
        return Vector3.Angle(forward, toTarget);
    }

    // ---- State ----

    private void ChangeState(State next)
    {
        if (state == next) return;
        State previous = state;
        state = next;
        stateTime = 0f;
        if (next == State.Telegraph) lockedPitch = PitchToAim();
        if (next == State.Firing) { shotsFired = 0; shotTimer = 0f; }
        StateChanged?.Invoke(previous, next);
    }

    private void OnValidate()
    {
        sensor.Validate();
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 origin = transform.position;
        Gizmos.color = new Color(1f, 0.8f, 0f, 0.6f);
        Gizmos.DrawWireSphere(origin, sensor.DetectionRadius);
        Gizmos.color = new Color(1f, 0.3f, 0f, 0.4f);
        Gizmos.DrawWireSphere(origin, sensor.LoseRadius);
        Gizmos.color = new Color(1f, 0f, 0f, 0.8f);
        Gizmos.DrawWireSphere(origin, maxFiringRange);

        // Aim cone: the barrel must be inside it (horizontally) before an attack starts.
        Transform pivot = yawPivot != null ? yawPivot : transform;
        Vector3 forward = pivot.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f) return;
        forward.Normalize();
        Vector3 from = pivot.position;
        Gizmos.color = new Color(0f, 1f, 1f, 0.8f);
        Gizmos.DrawLine(from, from + forward * maxFiringRange);
        Gizmos.DrawLine(from, from + Quaternion.AngleAxis(aimTolerance, Vector3.up) * forward * maxFiringRange);
        Gizmos.DrawLine(from, from + Quaternion.AngleAxis(-aimTolerance, Vector3.up) * forward * maxFiringRange);
    }
}
