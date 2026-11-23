using System;
using UnityEngine;

/// <summary>
/// Flying swooper brain (logic only; visuals and audio live in <see cref="SwooperPresentation"/>).
/// Idle -> Hovering -> Telegraph -> Swooping -> Landing -> Resting -> TakingOff -> Hovering ..., any -> Dead.
/// It hovers above the player, telegraphs, then dives along a straight line locked at swoop start (no
/// steering), lands, and is vulnerable while resting. Damage comes only from a child hitbox whose collider is
/// enabled during Swooping and disabled on every exit. Moves with a CharacterController and ignores the
/// player's colliders so a dive never "lands" on the player.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(EnemyHealth))]
public class SwooperController : MonoBehaviour
{
    public enum State { Idle, Hovering, Telegraph, Swooping, Landing, Resting, TakingOff, Dead }

    // Safety nets and constants from the design brief.
    private const float SwoopTimeoutPadding = 0.5f;   // s added to the expected swoop time before it is cut short
    private const float FallSafetyTime = 4f;          // s in Landing without touching ground before teleporting home
    private const float FallSafetyDepth = 30f;        // m below the home height that also triggers the teleport
    private const float TeleportLift = 0.05f;         // m above the home ground point used by the teleport
    private const float StickToGroundSpeed = -2f;     // downward speed that keeps the controller grounded on slopes
    private const float GroundProbeDistance = 200f;   // m searched below the home point for ground

    [Header("Detection")]
    [SerializeField] private EnemyTargetSensor sensor = new EnemyTargetSensor(16f, 24f, false);

    [Header("Hover")]
    [Tooltip("Hover height above the target's feet (m). Above the player's jump height so it cannot be hit casually.")]
    [SerializeField, Range(1.5f, 10f)] private float hoverHeight = 4f;
    [Tooltip("Top speed while repositioning (m/s). Keeps up with walking, sprinting escapes.")]
    [SerializeField, Range(0.5f, 15f)] private float hoverMoveSpeed = 4.5f;
    [Tooltip("Horizontal offset from the target (m); sets the dive angle.")]
    [SerializeField, Range(0f, 10f)] private float hoverDistance = 3.5f;
    [Tooltip("Smoothing time of hover movement (s). Higher = floatier.")]
    [SerializeField, Range(0.05f, 1f)] private float hoverSmoothTime = 0.3f;
    [Tooltip("Yaw turn speed toward the target (degrees per second).")]
    [SerializeField, Range(30f, 720f)] private float turnSpeed = 240f;

    [Header("Attack")]
    [Tooltip("Seconds from the previous touchdown until the next attack may start. The first attack after detection is ready at once.")]
    [SerializeField, Range(0.5f, 15f)] private float attackCooldown = 6f;
    [Tooltip("Minimum hover time after take-off (or after first detection) before an attack.")]
    [SerializeField, Range(0f, 5f)] private float recoveryDuration = 1.2f;
    [Tooltip("Warning time before the dive. It cannot be cancelled by the target leaving range.")]
    [SerializeField, Range(0.2f, 2f)] private float telegraphDuration = 0.75f;
    [Tooltip("Seconds to bring the swooper to a halt when the telegraph starts.")]
    [SerializeField, Range(0.02f, 1f)] private float telegraphBrakeTime = 0.15f;

    [Header("Swoop")]
    [SerializeField, Range(3f, 30f)] private float swoopSpeed = 12f;
    [SerializeField, Range(1f, 100f)] private float swoopDamage = 15f;
    [Tooltip("Knockback speed (m/s) applied to the player on a hit.")]
    [SerializeField, Range(0f, 20f)] private float swoopKnockback = 9f;
    [Tooltip("Radius of the hitbox SphereCollider (m).")]
    [SerializeField, Range(0.2f, 2f)] private float collisionRadius = 0.7f;
    [Tooltip("How far past the locked ground point the dive may continue before giving up (m).")]
    [SerializeField, Range(0f, 6f)] private float landingDistance = 2f;
    [Tooltip("Child SphereCollider whose enabled state is toggled (enabled only while swooping). Keep it disabled by default.")]
    [SerializeField] private SphereCollider hitboxCollider;
    [Tooltip("DamageSource on the hitbox (Contact mode, contact interval >= 1). Damage and knockback are set from the fields above.")]
    [SerializeField] private DamageSource hitboxDamage;

    [Header("Landing & Rest")]
    [Tooltip("Seconds after touchdown before the state becomes Resting (dust and thud time).")]
    [SerializeField, Range(0f, 1f)] private float landingImpactTime = 0.3f;
    [Tooltip("Vulnerable time counted from touchdown, including the impact time. Hits never shorten or extend it.")]
    [SerializeField, Range(0.5f, 8f)] private float restDuration = 2.8f;
    [SerializeField, Range(-80f, -5f)] private float gravity = -25f;
    [Tooltip("Knockback when hit while landed (Landing/Resting only).")]
    [SerializeField] private KnockbackMotion knockback = new KnockbackMotion();

    [Header("Take-off")]
    [SerializeField, Range(0.5f, 15f)] private float takeOffSpeed = 4f;
    [Tooltip("Rise this far above the resting ground point before hovering again (m).")]
    [SerializeField, Range(0.5f, 10f)] private float takeOffHeight = 4f;

    [Header("World")]
    [Tooltip("Layers counted as ground when finding the home ground point.")]
    [SerializeField] private LayerMask groundMask = ~0;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private State state = State.Idle;

    /// <summary>(previous, next)</summary>
    public event Action<State, State> StateChanged;
    /// <summary>Raised once when the swooper first touches ground after a dive (dust and thud cue).</summary>
    public event Action Touchdown;

    public State CurrentState => state;
    /// <summary>Measured velocity of the last frame (m/s).</summary>
    public Vector3 Velocity => velocity;
    public Vector3 SwoopDirection => swoopDirection;
    public Vector3 LockedSwoopTarget => swoopTarget;
    public Vector3 HomePosition => homePosition;
    public bool IsGrounded => cc != null && cc.isGrounded;
    public float TelegraphDuration => telegraphDuration;
    public float TelegraphProgress => state == State.Telegraph ? Mathf.Clamp01(stateTime / telegraphDuration) : 0f;

    private CharacterController cc;
    private EnemyHealth health;
    private Vector3 homePosition, homeGround;
    private Vector3 velocity, flightVelocity, brakeRef;
    private Vector3 swoopDirection = Vector3.down, swoopTarget;
    private float verticalVelocity, stateTime;
    private float cooldownReadyAt, recoveryReadyAt, touchdownTime, restGroundY;
    private float swoopDistance, swoopTravelled, swoopTimeout;
    private bool touchedDown;

    private void Awake()
    {
        cc = GetComponent<CharacterController>();
        health = GetComponent<EnemyHealth>();
        sensor.Init(this);
        homePosition = transform.position;
        homeGround = Physics.Raycast(homePosition + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit,
                                     GroundProbeDistance, groundMask, QueryTriggerInteraction.Ignore)
            ? hit.point : homePosition;
        ConfigureHitbox();
        SetHitboxActive(false);
    }

    private void Start()
    {
        // Resolved once: never collide with (or land on) any collider under the player root.
        Transform target = sensor.Target;
        if (target == null) return;
        foreach (Collider col in target.root.GetComponentsInChildren<Collider>(true))
            if (col != null && col.gameObject.activeInHierarchy) Physics.IgnoreCollision(cc, col, true);
    }

    private void OnEnable()
    {
        health.Damaged += OnDamaged;
        health.Died += OnDied;
    }

    private void OnDisable()
    {
        health.Damaged -= OnDamaged;
        health.Died -= OnDied;
    }

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        if (state != State.Landing && state != State.Resting) return; // knockback only while landed
        float up = knockback.Apply(info, transform);
        if (up > 0f) verticalVelocity = Mathf.Max(verticalVelocity, up);
    }

    private void OnDied() => ChangeState(State.Dead);

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        stateTime += dt;
        Vector3 before = transform.position;

        switch (state)
        {
            case State.Idle: TickIdle(dt); break;
            case State.Hovering: TickHovering(dt); break;
            case State.Telegraph: TickTelegraph(dt); break;
            case State.Swooping: TickSwooping(dt); break;
            case State.Landing: TickLanding(dt); break;
            case State.Resting: TickResting(dt); break;
            case State.TakingOff: TickTakingOff(dt); break;
            case State.Dead: TickDead(dt); break;
        }
        velocity = (transform.position - before) / dt;
    }

    // ---- Air states ----

    private void TickIdle(float dt)
    {
        if (sensor.InDetection(transform.position, false)) { ChangeState(State.Hovering); return; }
        FlyToward(homeGround + Vector3.up * hoverHeight, dt);
    }

    private void TickHovering(float dt)
    {
        if (!sensor.InDetection(transform.position, true)) { ChangeState(State.Idle); return; } // flies home from there
        FlyToward(HoverPoint(), dt);
        FaceFlat(sensor.Target.position, dt);
        if (Time.time >= cooldownReadyAt && Time.time >= recoveryReadyAt) ChangeState(State.Telegraph);
    }

    private void TickTelegraph(float dt)
    {
        if (!sensor.HasValidTarget) { ChangeState(State.Hovering); return; } // target died: stand down
        flightVelocity = Vector3.SmoothDamp(flightVelocity, Vector3.zero, ref brakeRef, telegraphBrakeTime, Mathf.Infinity, dt);
        Move(flightVelocity * dt);
        FaceFlat(sensor.Target.position, dt);
        if (stateTime >= telegraphDuration) ChangeState(State.Swooping); // commits: range is not rechecked
    }

    private void TickSwooping(float dt)
    {
        Vector3 before = transform.position;
        CollisionFlags flags = Move(swoopDirection * (swoopSpeed * dt));
        swoopTravelled += (transform.position - before).magnitude;
        FaceFlat(transform.position + swoopDirection, dt);

        const CollisionFlags blocked = CollisionFlags.Below | CollisionFlags.Sides | CollisionFlags.Above;
        bool end = (flags & blocked) != 0 || cc.isGrounded
                   || swoopTravelled >= swoopDistance + landingDistance
                   || stateTime >= swoopTimeout;
        if (end) ChangeState(State.Landing);
    }

    private void TickTakingOff(float dt)
    {
        if (sensor.HasValidTarget) FaceFlat(sensor.Target.position, dt);
        CollisionFlags flags = Move(Vector3.up * (takeOffSpeed * dt));
        if (transform.position.y - restGroundY >= takeOffHeight || (flags & CollisionFlags.Above) != 0)
            ChangeState(State.Hovering);
    }

    // ---- Ground states ----

    private void TickLanding(float dt)
    {
        if (!touchedDown && (stateTime >= FallSafetyTime || transform.position.y < homePosition.y - FallSafetyDepth))
            TeleportHome(); // stuck over a pit: normal touchdown follows from the home ground point
        TickGrounded(dt);
        if (!touchedDown && cc.isGrounded)
        {
            touchedDown = true;
            touchdownTime = Time.time;
            cooldownReadyAt = touchdownTime + attackCooldown;
            Touchdown?.Invoke();
        }
        if (touchedDown && Time.time - touchdownTime >= landingImpactTime) ChangeState(State.Resting);
    }

    private void TickResting(float dt)
    {
        TickGrounded(dt);
        if (Time.time - touchdownTime >= restDuration) ChangeState(State.TakingOff); // hits never change this
    }

    private void TickDead(float dt)
    {
        if (transform.position.y < homePosition.y - FallSafetyDepth) { cc.enabled = false; return; } // lost in a pit
        TickGrounded(dt);
    }

    /// <summary>Gravity plus knockback slide; used while landing, resting and dead.</summary>
    private void TickGrounded(float dt)
    {
        if (cc.isGrounded && verticalVelocity < 0f) verticalVelocity = StickToGroundSpeed;
        else verticalVelocity += gravity * dt;
        Move((knockback.Tick(dt) + Vector3.up * verticalVelocity) * dt);
    }

    private void TeleportHome()
    {
        cc.enabled = false;
        transform.position = homeGround + Vector3.up * TeleportLift;
        cc.enabled = true;
        verticalVelocity = 0f;
        stateTime = 0f;
    }

    // ---- Movement helpers ----

    private CollisionFlags Move(Vector3 delta) => cc.enabled ? cc.Move(delta) : CollisionFlags.None;

    /// <summary>SmoothDamp-style flight toward a point, capped at the hover speed.</summary>
    private void FlyToward(Vector3 point, float dt)
    {
        Vector3 position = transform.position;
        Vector3 next = Vector3.SmoothDamp(position, point, ref flightVelocity, hoverSmoothTime, hoverMoveSpeed, dt);
        Move(next - position);
    }

    /// <summary>Hover point: above the target, offset horizontally toward the side the swooper is already on.</summary>
    private Vector3 HoverPoint()
    {
        Vector3 targetPosition = sensor.Target.position;
        Vector3 side = transform.position - targetPosition;
        side.y = 0f;
        if (side.sqrMagnitude < 1e-4f)
        {
            side = -transform.forward;
            side.y = 0f;
        }
        return targetPosition + Vector3.up * hoverHeight + side.normalized * hoverDistance;
    }

    private void FaceFlat(Vector3 worldPoint, float dt)
    {
        Vector3 flat = worldPoint - transform.position;
        flat.y = 0f;
        if (flat.sqrMagnitude < 1e-4f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat, Vector3.up), turnSpeed * dt);
    }

    // ---- State ----

    private void ChangeState(State next)
    {
        if (state == next) return;
        State previous = state;
        state = next;
        stateTime = 0f;
        SetHitboxActive(next == State.Swooping); // off on every exit, including Dead

        switch (next)
        {
            case State.Hovering:
                if (previous == State.Idle) cooldownReadyAt = Time.time; // first attack after detection: ready at once
                if (previous == State.Idle || previous == State.TakingOff) recoveryReadyAt = Time.time + recoveryDuration;
                if (previous == State.TakingOff) flightVelocity = Vector3.zero;
                break;
            case State.Telegraph:
                brakeRef = Vector3.zero;
                break;
            case State.Swooping:
                BeginSwoop();
                break;
            case State.Landing:
                verticalVelocity = 0f;
                touchedDown = false;
                break;
            case State.TakingOff:
                restGroundY = transform.position.y;
                knockback.Clear();
                verticalVelocity = 0f;
                break;
            case State.Dead:
                verticalVelocity = 0f;
                break;
        }
        StateChanged?.Invoke(previous, next);
    }

    /// <summary>Locks the dive: straight line toward the target's feet at this moment, never re-aimed.</summary>
    private void BeginSwoop()
    {
        Transform target = sensor.Target;
        swoopTarget = target != null ? target.position : transform.position + transform.forward;
        Vector3 delta = swoopTarget - transform.position;
        swoopDistance = delta.magnitude;
        swoopDirection = swoopDistance > 1e-3f ? delta / swoopDistance : Vector3.down;
        swoopTravelled = 0f;
        swoopTimeout = (swoopDistance + landingDistance) / swoopSpeed + SwoopTimeoutPadding;
    }

    // ---- Hitbox ----

    private void ConfigureHitbox()
    {
        if (hitboxCollider != null) hitboxCollider.radius = collisionRadius;
        if (hitboxDamage != null)
        {
            hitboxDamage.Damage = swoopDamage;
            hitboxDamage.Knockback = swoopKnockback;
        }
    }

    /// <summary>Gated through the collider: trigger messages still reach disabled MonoBehaviours.</summary>
    private void SetHitboxActive(bool active)
    {
        if (hitboxCollider != null) hitboxCollider.enabled = active;
    }

    private void OnValidate()
    {
        sensor.Validate();
        ConfigureHitbox();
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 position = transform.position;
        Gizmos.color = new Color(1f, 0.8f, 0f, 0.6f);
        Gizmos.DrawWireSphere(position, sensor.DetectionRadius);
        Gizmos.color = new Color(1f, 0.3f, 0f, 0.4f);
        Gizmos.DrawWireSphere(position, sensor.LoseRadius);

        Vector3 home = Application.isPlaying ? homeGround : position;
        Gizmos.color = new Color(0f, 1f, 1f, 0.8f);
        Gizmos.DrawWireSphere(home + Vector3.up * hoverHeight, 0.3f); // idle hover point

        Gizmos.color = new Color(1f, 0f, 0f, 0.8f);
        Gizmos.DrawWireSphere(position + Vector3.up * collisionRadius, collisionRadius);
        if (Application.isPlaying && state == State.Swooping)
        {
            Gizmos.DrawLine(position, swoopTarget);
            Gizmos.DrawWireSphere(swoopTarget, collisionRadius); // locked dive target
        }
    }
}
