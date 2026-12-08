using System;
using UnityEngine;

/// <summary>
/// Flying bat enemy.
///
/// It starts either hanging upside down at its placed position (<see cref="StartMode.Perched"/>, e.g. under a
/// branch) or flying a loop around it (<see cref="StartMode.Patrolling"/>). When the player comes within
/// <see cref="detectionRange"/> it drops off its perch (or breaks its loop), screeches for a moment with glowing
/// eyes, then swoops: a quarter-ellipse arc that falls from its height and sweeps low along the ground through the
/// spot where the player stood, ending on the ground just past it. Contact damage is dealt only during the swoop.
///
/// When the arc is complete it stays on the ground, dazed, for <see cref="groundedDuration"/>: the player's
/// window to punch it. If it survives the window it takes off, circles above the player and swoops again after
/// <see cref="swoopCooldown"/>. If the player gets farther than <see cref="leashRange"/> from its home, it flies
/// home and perches or patrols again.
///
/// Moved kinematically (no NavMesh, no CharacterController): a ray keeps it above the ground, a sphere cast
/// steers it around walls, and each arc is checked for walls and trees before it commits to it.
/// Uses the shared <see cref="EnemyHealth"/>, <see cref="DamageSource"/> and <see cref="Hurtbox"/> like the walker,
/// and the same encounter hooks (<see cref="WakeUp"/>, <see cref="ResetToSpawn"/>).
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class EnemyBat : MonoBehaviour, IEncounterEnemy
{
    public enum StartMode { Perched, Patrolling }
    public enum State { Perched, Patrolling, Dropping, Circling, Screeching, Swooping, Grounded, TakingOff, Returning, Dead }

    [Header("Start")]
    [Tooltip("Perched: hangs upside down at its placed position (place it just under a branch or ledge). " +
             "Patrolling: flies a loop around its placed position.")]
    [SerializeField] private StartMode startMode = StartMode.Perched;
    [Tooltip("Start powered down: ignores the player and deals no damage until WakeUp() is called (by an " +
             "EncounterController) or it is hit.")]
    [SerializeField] private bool startDormant = false;

    [Header("Target")]
    [Tooltip("What to attack. Empty = the PlayerHealth in the scene.")]
    [SerializeField] private Transform target;
    [Tooltip("Notices the player when horizontally closer than this (m).")]
    [SerializeField, Min(0f)] private float detectionRange = 9f;
    [Tooltip("...and no farther above or below it than this (m).")]
    [SerializeField, Min(0f)] private float detectionHeight = 8f;
    [Tooltip("Gives up and flies home when the player is farther than this from its home (m). " +
             "Ignored once an encounter has alerted it.")]
    [SerializeField, Min(0f)] private float leashRange = 22f;

    [Header("Patrol (Patrolling start)")]
    [SerializeField, Min(0.5f)] private float patrolRadius = 4f;
    [SerializeField, Min(0.1f)] private float patrolSpeed = 3.5f;

    [Header("Circling the player")]
    [SerializeField, Min(1f)] private float circleRadius = 6f;
    [Tooltip("Height above the ground under the player (m).")]
    [SerializeField, Min(1.5f)] private float circleHeight = 4.5f;
    [SerializeField, Min(0.5f)] private float circleSpeed = 5.5f;
    [Tooltip("Seconds of circling between swoops.")]
    [SerializeField, Min(0f)] private float swoopCooldown = 2.5f;

    [Header("Swoop")]
    [Tooltip("Seconds it hangs in the air screeching (eyes glowing) before it dives. 0 = dive at once.")]
    [SerializeField, Min(0f)] private float screechDuration = 0.5f;
    [Tooltip("Average speed along the arc (m/s).")]
    [SerializeField, Min(1f)] private float swoopSpeed = 11f;
    [Tooltip("The arc ends this far past the player's position, so it sweeps through them (m).")]
    [SerializeField, Min(0f)] private float overshoot = 1.5f;
    [Tooltip("Minimum horizontal length of the arc (m), so it still sweeps in from the side when it is overhead.")]
    [SerializeField, Min(0f)] private float minSwoopRun = 3f;
    [Tooltip("Height of the body centre above the ground once landed (m).")]
    [SerializeField, Min(0f)] private float restHeight = 0.3f;
    [Tooltip("Radius used to check that the arc is clear of walls and trees (m).")]
    [SerializeField, Min(0.05f)] private float clearanceRadius = 0.3f;

    [Header("Grounded window")]
    [Tooltip("Seconds it stays on the ground after a swoop: the player's window to punch it.")]
    [SerializeField, Min(0f)] private float groundedDuration = 2.2f;
    [Tooltip("Seconds to climb back up to circling height.")]
    [SerializeField, Min(0.1f)] private float takeOffDuration = 0.9f;
    [Tooltip("Can be hurt while flying (blaster bolts). Off = only while it sits on the ground after a swoop.")]
    [SerializeField] private bool airVulnerable = true;

    [Header("Flight")]
    [Tooltip("Speed when flying home (m/s).")]
    [SerializeField, Min(0.5f)] private float cruiseSpeed = 6f;
    [SerializeField, Min(1f)] private float acceleration = 16f;
    [SerializeField, Range(30f, 1080f)] private float turnSpeed = 360f;
    [Tooltip("Stays at least this far above the ground while flying (m).")]
    [SerializeField, Min(0.3f)] private float minAltitude = 1.8f;
    [SerializeField, Min(0f)] private float bobAmplitude = 0.15f;
    [Tooltip("Ground, walls and trees: used for height rays, wall avoidance and the arc check.")]
    [SerializeField] private LayerMask environmentMask = ~0;

    [Header("Knockback (when this enemy is hit)")]
    [SerializeField] private KnockbackMotion knockback = new KnockbackMotion();

    [Header("Death")]
    [SerializeField, Range(-60f, -1f)] private float fallGravity = -20f;
    [Tooltip("Seconds lying on the ground before vanishing.")]
    [SerializeField, Range(0f, 5f)] private float lieDuration = 1f;
    [Tooltip("Seconds to shrink away at the end, then the object is deactivated.")]
    [SerializeField, Range(0f, 3f)] private float deathDuration = 0.4f;

    [Header("Parts")]
    [SerializeField] private BatVisual visual;
    [Tooltip("Contact damage. Only enabled during the swoop.")]
    [SerializeField] private DamageSource hitbox;
    [Tooltip("Hurtbox trigger (melee, bolts, crosshair).")]
    [SerializeField] private Collider hurtbox;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private State state = State.Perched;

    public State CurrentState => state;
    public StartMode Mode => startMode;
    public Transform Target { get => target; set { target = value; targetHealth = value != null ? value.GetComponentInParent<IDamageable>() : null; } }
    public bool IsDormant => dormant;
    /// <summary>True while it sits on the ground after a swoop (the punch window).</summary>
    public bool IsGrounded => state == State.Grounded;
    /// <summary>Seconds left on the ground before it takes off (0 when not grounded).</summary>
    public float GroundedTimeLeft => state == State.Grounded ? Mathf.Max(0f, groundedDuration - timer) : 0f;
    public BatVisual Visual => visual;
    public DamageSource Hitbox => hitbox;

    /// <summary>(previous, current) on every state change. Used by <see cref="BatAudio"/>.</summary>
    public event Action<State, State> StateChanged;

    private static readonly RaycastHit[] Hits = new RaycastHit[16];

    private EnemyHealth health;
    private Collider hitboxCollider;
    private IDamageable targetHealth;
    private bool dormant, alerted, provoked;
    private Vector3 home, baseScale;
    private Quaternion homeRotation;
    private float homeAltitude;
    private Vector3 velocity;
    private float timer;
    private float orbitAngle, orbitDirection = 1f, orbitFlipCooldown, bobPhase;
    private float swoopCooldownLeft;
    private Vector3 arcStart, arcEnd;
    private float arcDuration;
    private Vector3 dropFrom, takeOffFrom;
    private Vector3 deathVelocity;
    private bool deathLanded;
    private float deathTimer;

    // ============================================================================ lifecycle

    private void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (visual == null) visual = GetComponentInChildren<BatVisual>(true);
        if (hitbox == null) hitbox = GetComponentInChildren<DamageSource>(true);
        if (target == null)
        {
            var player = FindAnyObjectByType<PlayerHealth>();
            if (player != null) target = player.transform;
        }
        if (target != null) targetHealth = target.GetComponentInParent<IDamageable>();

        home = transform.position;
        homeRotation = transform.rotation;
        baseScale = transform.localScale;
        // Spread bats that share a spot over different phases of their loop.
        orbitAngle = Mathf.Repeat(home.x * 1.7f + home.z * 2.3f, Mathf.PI * 2f);
        bobPhase = orbitAngle;
        dormant = startDormant;
        state = startMode == StartMode.Perched ? State.Perched : State.Patrolling;
        SetHitbox(false);
    }

    private void Start()
    {
        homeAltitude = GroundHeightAt(home, 0.2f, 40f, out float g) ? home.y - g : minAltitude;
        UpdateParts();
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

    /// <summary>
    /// Powers the bat up (encounter start). <paramref name="alert"/>: it knows where the player is and attacks at
    /// any distance instead of waiting for them to come close, and never gives up.
    /// </summary>
    public void WakeUp(bool alert = true)
    {
        if (state == State.Dead) return;
        if (alert) alerted = true;
        dormant = false;
    }

    /// <summary>Puts the bat back exactly as the level started it: home position, full health, start mode.</summary>
    public void ResetToSpawn()
    {
        dormant = startDormant;
        alerted = provoked = false;
        velocity = deathVelocity = Vector3.zero;
        knockback.Clear();
        timer = deathTimer = 0f;
        deathLanded = false;
        transform.SetPositionAndRotation(home, homeRotation);
        transform.localScale = baseScale;
        gameObject.SetActive(true);
        health.ResetHealth();
        if (visual != null) visual.ResetPose();
        Enter(startMode == StartMode.Perched ? State.Perched : State.Patrolling);
        UpdateParts();
    }

    /// <summary>Same as <see cref="ResetToSpawn"/> (name kept in line with the walker).</summary>
    public void ResetEnemy() => ResetToSpawn();

    // ============================================================================ damage

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        if (healthAfter <= 0f) return; // OnDied takes over
        if (dormant) WakeUp(alert: false);
        provoked = true; // a hit from any range makes it come for the player
        knockback.Apply(info, transform);
        if (visual != null) visual.Flinch();

        switch (state)
        {
            case State.Perched: Enter(State.Dropping); break;
            case State.Patrolling:
            case State.Returning: EnterCircling(1f); break;
            case State.Screeching: EnterCircling(1.2f); break; // a hit while it screeches cancels the dive
            // Swooping: committed. Grounded / TakingOff / Dropping / Circling: carry on.
        }
    }

    private void OnDied()
    {
        deathVelocity = velocity * 0.3f;
        if (state == State.Grounded) deathVelocity = Vector3.zero;
        deathLanded = state == State.Grounded;
        deathTimer = 0f;
        Enter(State.Dead);
        UpdateParts();
    }

    // ============================================================================ update

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (orbitFlipCooldown > 0f) orbitFlipCooldown -= dt;
        bobPhase += dt * 2.6f;

        if (state == State.Dead)
        {
            TickDeath(dt);
            return;
        }

        timer += dt;
        Vector3 push = knockback.Tick(dt);
        push.y = 0f;

        switch (state)
        {
            case State.Perched: TickPerched(); break;
            case State.Dropping: TickDropping(); break;
            case State.Patrolling: TickPatrolling(dt, push); break;
            case State.Screeching: TickScreeching(dt, push); break;
            case State.Swooping: TickSwooping(); break;
            case State.Grounded: TickGrounded(dt, push); break;
            case State.TakingOff: TickTakingOff(dt, push); break;
            case State.Circling: TickCircling(dt, push); break;
            case State.Returning: TickReturning(dt, push); break;
        }
        UpdateParts();
    }

    private void TickPerched()
    {
        transform.position = home;
        if (Notices()) Enter(State.Dropping);
    }

    private void TickDropping()
    {
        // Let go of the perch: fall a little while turning upright, then screech and dive.
        const float dropTime = 0.35f, dropDistance = 0.6f;
        float t = Mathf.Clamp01(timer / dropTime);
        transform.position = dropFrom + Vector3.down * (dropDistance * t * t);
        FaceTarget(Time.deltaTime);
        if (t < 1f) return;
        if (TargetValid()) Enter(State.Screeching);
        else Enter(State.Returning);
    }

    private void TickPatrolling(float dt, Vector3 push)
    {
        orbitAngle += patrolSpeed / patrolRadius * dt * orbitDirection;
        Vector3 point = home + Ring(orbitAngle) * patrolRadius + Vector3.up * Bob();
        Steer(point, patrolSpeed * 1.3f, dt, push, Mathf.Min(minAltitude, homeAltitude));
        if (Notices()) Enter(State.Screeching);
    }

    private void TickScreeching(float dt, Vector3 push)
    {
        // Hang in the air facing the player, then lock their position and commit to the arc.
        velocity = Vector3.MoveTowards(velocity, Vector3.zero, acceleration * dt);
        transform.position += (velocity + push) * dt;
        FaceTarget(dt);
        if (visual != null) visual.SetPitch(-15f); // rears back before the dive
        if (timer < screechDuration) return;
        if (!TargetValid()) { Enter(State.Returning); return; }
        if (PlanSwoop()) Enter(State.Swooping);
        else EnterCircling(0.6f); // no clear arc from here: reposition and try again
    }

    private void TickSwooping()
    {
        float t = arcDuration > 0f ? Mathf.Clamp01(timer / arcDuration) : 1f;
        float theta = Mathf.PI * 0.5f * (t * t * (3f - 2f * t)); // eases out of the hover and into the landing
        transform.position = ArcPoint(arcStart, arcEnd, theta);

        Vector3 flat = arcStart - arcEnd;
        flat.y = 0f;
        if (flat.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(-flat.normalized, Vector3.up);
        if (visual != null)
        {
            Vector3 tangent = ArcTangent(arcStart, arcEnd, theta);
            float horizontal = new Vector3(tangent.x, 0f, tangent.z).magnitude;
            visual.SetPitch(Mathf.Clamp(Mathf.Atan2(-tangent.y, horizontal) * Mathf.Rad2Deg, -10f, 70f));
        }
        if (t >= 1f) Enter(State.Grounded);
    }

    private void TickGrounded(float dt, Vector3 push)
    {
        // Sits dazed; punches slide it along the ground but never off a ledge.
        if (push.sqrMagnitude > 1e-4f)
        {
            Vector3 next = transform.position + push * dt;
            if (GroundHeightAt(next, 0.8f, 1.5f, out float g) && Mathf.Abs(g + restHeight - transform.position.y) < 0.6f)
            {
                next.y = g + restHeight;
                transform.position = next;
            }
        }
        if (timer >= groundedDuration) Enter(State.TakingOff);
    }

    private void TickTakingOff(float dt, Vector3 push)
    {
        float ground = GroundHeightAt(takeOffFrom, 0.5f, 3f, out float g) ? g : takeOffFrom.y - restHeight;
        Vector3 point = new Vector3(takeOffFrom.x, ground + circleHeight, takeOffFrom.z);
        Steer(point, cruiseSpeed, dt, push, 0f);
        if (timer < takeOffDuration && transform.position.y < point.y - 0.3f) return;
        if (TargetValid() && !Leashed()) EnterCircling(swoopCooldown);
        else Enter(State.Returning);
    }

    private void TickCircling(float dt, Vector3 push)
    {
        if (!TargetValid() || Leashed()) { Enter(State.Returning); return; }

        Vector3 centre = target.position;
        if (GroundHeightAt(centre, 0.3f, 20f, out float g)) centre.y = g;
        orbitAngle += circleSpeed / circleRadius * dt * orbitDirection;
        Vector3 point = centre + Ring(orbitAngle) * circleRadius + Vector3.up * (circleHeight + Bob());
        Steer(point, circleSpeed * 1.4f, dt, push, minAltitude);

        swoopCooldownLeft -= dt;
        if (swoopCooldownLeft > 0f) return;
        Vector3 offset = target.position - transform.position;
        offset.y = 0f;
        if (offset.magnitude <= circleRadius + 4f) Enter(State.Screeching);
    }

    private void TickReturning(float dt, Vector3 push)
    {
        if (Notices() && !Leashed()) { EnterCircling(0.8f); return; }

        Vector3 goal = home;
        if (startMode == StartMode.Patrolling)
        {
            Vector3 off = transform.position - home;
            off.y = 0f;
            goal = home + (off.sqrMagnitude > 1e-4f ? off.normalized : Vector3.forward) * patrolRadius;
        }
        Steer(goal, cruiseSpeed, dt, push, Mathf.Min(minAltitude, homeAltitude));
        if ((transform.position - goal).sqrMagnitude > (startMode == StartMode.Perched ? 0.35f * 0.35f : 0.8f * 0.8f)) return;

        if (startMode == StartMode.Perched)
        {
            transform.position = home;
            Enter(State.Perched);
        }
        else Enter(State.Patrolling);
    }

    private void TickDeath(float dt)
    {
        if (!deathLanded)
        {
            deathVelocity.y += fallGravity * dt;
            Vector3 push = knockback.Tick(dt);
            push.y = 0f;
            Vector3 next = transform.position + (deathVelocity + push) * dt;
            float probe = 0.5f + Mathf.Abs(deathVelocity.y) * dt;
            if (GroundHeightAt(next, probe, 60f, out float g) && next.y <= g + 0.15f)
            {
                next.y = g + 0.15f;
                deathLanded = true;
                if (visual != null) visual.Land();
            }
            transform.position = next;
            deathTimer += dt;
            if (deathTimer > 6f) gameObject.SetActive(false); // fell into a bottomless pit
            if (!deathLanded) return;
            deathTimer = 0f;
        }

        deathTimer += dt;
        if (deathTimer < lieDuration) return;
        float t = deathDuration > 0f ? Mathf.Clamp01((deathTimer - lieDuration) / deathDuration) : 1f;
        transform.localScale = baseScale * (1f - t * t);
        if (t >= 1f) gameObject.SetActive(false);
    }

    // ============================================================================ states

    private void Enter(State next)
    {
        State previous = state;
        state = next;
        timer = 0f;

        switch (next)
        {
            case State.Perched:
                velocity = Vector3.zero;
                break;
            case State.Dropping:
                dropFrom = transform.position;
                velocity = Vector3.zero;
                break;
            case State.Patrolling:
                orbitAngle = AngleAround(home, orbitAngle);
                break;
            case State.Swooping:
                velocity = Vector3.zero;
                knockback.Clear();
                break;
            case State.Grounded:
                transform.position = arcEnd;
                velocity = Vector3.zero;
                knockback.Clear();
                if (visual != null) { visual.SetPitch(0f); visual.Land(); }
                break;
            case State.TakingOff:
                takeOffFrom = transform.position;
                velocity = Vector3.up * 2f;
                break;
        }
        SetHitbox(next == State.Swooping && !dormant);
        if (previous != next) StateChanged?.Invoke(previous, next);
    }

    private void EnterCircling(float cooldown)
    {
        Vector3 centre = target != null ? target.position : home;
        orbitAngle = AngleAround(centre, orbitAngle);
        swoopCooldownLeft = cooldown;
        Enter(State.Circling);
    }

    private bool TargetValid() =>
        !dormant && target != null && target.gameObject.activeInHierarchy && (targetHealth == null || !targetHealth.IsDead);

    /// <summary>The player is close enough to attack (or an encounter or a hit has made it hunt them).</summary>
    private bool Notices()
    {
        if (!TargetValid()) return false;
        if (alerted || provoked) return true;
        Vector3 offset = target.position - transform.position;
        float dy = Mathf.Abs(offset.y);
        offset.y = 0f;
        return offset.sqrMagnitude <= detectionRange * detectionRange && dy <= detectionHeight;
    }

    /// <summary>The player has run too far from home: give up (never once an encounter alerted it).</summary>
    private bool Leashed()
    {
        if (alerted || target == null) return false;
        Vector3 offset = target.position - home;
        offset.y = 0f;
        if (offset.sqrMagnitude <= leashRange * leashRange) return false;
        provoked = false;
        return true;
    }

    // ============================================================================ swoop arc

    /// <summary>
    /// Point on the swoop arc at <paramref name="theta"/> (0 = start, π/2 = end): a quarter ellipse whose centre
    /// is level with the start and straight above the end. It leaves the start heading straight down, then
    /// flattens out and arrives at the end moving horizontally, low over the ground.
    /// </summary>
    public static Vector3 ArcPoint(Vector3 start, Vector3 end, float theta)
    {
        Vector3 centre = new Vector3(end.x, start.y, end.z);
        Vector3 horizontal = new Vector3(start.x - end.x, 0f, start.z - end.z);
        float height = start.y - end.y;
        return centre + horizontal * Mathf.Cos(theta) - Vector3.up * (height * Mathf.Sin(theta));
    }

    /// <summary>Direction of travel along the arc at <paramref name="theta"/> (not normalised).</summary>
    public static Vector3 ArcTangent(Vector3 start, Vector3 end, float theta)
    {
        Vector3 horizontal = new Vector3(start.x - end.x, 0f, start.z - end.z);
        float height = start.y - end.y;
        return -horizontal * Mathf.Sin(theta) - Vector3.up * (height * Mathf.Cos(theta));
    }

    /// <summary>Approximate length of the arc (Ramanujan's ellipse perimeter / 4).</summary>
    public static float ArcLength(Vector3 start, Vector3 end)
    {
        float a = new Vector2(start.x - end.x, start.z - end.z).magnitude;
        float b = Mathf.Abs(start.y - end.y);
        return Mathf.PI * (3f * (a + b) - Mathf.Sqrt((3f * a + b) * (a + 3f * b))) * 0.25f;
    }

    /// <summary>
    /// Picks the landing point (the ground just past the player, along the line from the bat) and checks the arc.
    /// Returns false if the player isn't over ground, the bat is too low, or the arc would hit a wall or tree.
    /// </summary>
    private bool PlanSwoop()
    {
        Vector3 start = transform.position;
        Vector3 feet = target.position;
        if (!GroundHeightAt(feet, 0.3f, 20f, out float targetGround)) return false;
        Vector3 spot = new Vector3(feet.x, targetGround, feet.z);

        Vector3 dir = spot - start;
        dir.y = 0f;
        float run = dir.magnitude;
        dir = run > 0.05f ? dir / run : Flat(transform.forward);

        Vector3 end = spot + dir * Mathf.Max(overshoot, minSwoopRun - run);
        if (!GroundHeightAt(end, 1.5f, 6f, out float endGround) || Mathf.Abs(endGround - targetGround) > 0.75f)
        {
            end = spot; // past the player is a ledge, a pit or a wall: land where they stand instead
            endGround = targetGround;
        }
        end.y = endGround + restHeight;
        if (start.y - end.y < 1f) return false;
        if (!ArcClear(start, end)) return false;

        arcStart = start;
        arcEnd = end;
        arcDuration = Mathf.Max(0.35f, ArcLength(start, end) / swoopSpeed);
        return true;
    }

    private bool ArcClear(Vector3 start, Vector3 end)
    {
        const int segments = 12;
        Vector3 previous = start;
        for (int i = 1; i <= segments; i++)
        {
            Vector3 point = ArcPoint(start, end, Mathf.PI * 0.5f * i / segments);
            Vector3 step = point - previous;
            float length = step.magnitude;
            if (length > 1e-3f)
            {
                int count = Physics.SphereCastNonAlloc(previous, clearanceRadius, step / length, Hits, length,
                                                       environmentMask, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < count; h++)
                {
                    var hit = Hits[h];
                    if (hit.distance <= 0f || Ignored(hit.collider)) continue; // initial overlaps, characters, itself
                    if (hit.normal.y < 0.6f) return false; // a wall, trunk or rock face (the floor itself is fine)
                }
            }
            previous = point;
        }
        return true;
    }

    // ============================================================================ flight helpers

    private void Steer(Vector3 point, float maxSpeed, float dt, Vector3 push, float floor)
    {
        Vector3 to = point - transform.position;
        float distance = to.magnitude;
        Vector3 desired = distance > 1e-3f ? to / distance * Mathf.Min(maxSpeed, distance * 2f) : Vector3.zero;

        // Wall ahead: climb and slide along it; when orbiting, also reverse the loop.
        float speed = desired.magnitude;
        if (speed > 0.1f)
        {
            float probe = 0.6f + speed * 0.35f;
            int count = Physics.SphereCastNonAlloc(transform.position, 0.35f, desired / speed, Hits, probe,
                                                   environmentMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = Hits[i];
                if (hit.distance <= 0f || Ignored(hit.collider) || hit.normal.y >= 0.6f) continue;
                Vector3 away = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
                desired = (Vector3.up * 0.8f + away * 0.6f).normalized * maxSpeed;
                if (orbitFlipCooldown <= 0f) { orbitDirection = -orbitDirection; orbitFlipCooldown = 1.5f; }
                break;
            }
        }

        velocity = Vector3.MoveTowards(velocity, desired, acceleration * dt);
        Vector3 next = transform.position + (velocity + push) * dt;
        if (floor > 0f && GroundHeightAt(next, 1f, 40f, out float ground) && next.y < ground + floor)
        {
            next.y = Mathf.MoveTowards(next.y, ground + floor, Mathf.Max(maxSpeed, 4f) * dt);
            if (velocity.y < 0f) velocity.y = 0f;
        }
        transform.position = next;

        Vector3 flat = Flat(velocity);
        if (flat.sqrMagnitude > 0.25f) Turn(flat, dt);
        else FaceTarget(dt);
        if (visual != null)
        {
            float horizontal = flat.magnitude;
            visual.SetPitch(Mathf.Clamp(Mathf.Atan2(-velocity.y, Mathf.Max(horizontal, 0.5f)) * Mathf.Rad2Deg, -30f, 30f));
        }
    }

    private void FaceTarget(float dt)
    {
        if (target == null) return;
        Vector3 flat = Flat(target.position - transform.position);
        if (flat.sqrMagnitude > 1e-4f) Turn(flat, dt);
    }

    private void Turn(Vector3 direction, float dt)
    {
        Quaternion look = Quaternion.LookRotation(direction.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * dt);
    }

    /// <summary>Highest walkable surface under <paramref name="point"/>, ignoring characters, triggers and itself.</summary>
    private bool GroundHeightAt(Vector3 point, float above, float below, out float height)
    {
        Vector3 origin = point + Vector3.up * above;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, Hits, above + below, environmentMask, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity;
        height = 0f;
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            if (hit.distance >= best || Ignored(hit.collider)) continue;
            best = hit.distance;
            height = hit.point.y;
        }
        return best < float.PositiveInfinity;
    }

    /// <summary>Colliders the bat never treats as ground or obstacle: its own, and anything with health (player, enemies).</summary>
    private bool Ignored(Collider c) =>
        c.isTrigger || c.transform.IsChildOf(transform) || c.GetComponentInParent<Health>() != null;

    private float AngleAround(Vector3 centre, float fallback)
    {
        Vector3 offset = transform.position - centre;
        offset.y = 0f;
        return offset.sqrMagnitude > 1e-4f ? Mathf.Atan2(offset.z, offset.x) : fallback;
    }

    private float Bob() => Mathf.Sin(bobPhase) * bobAmplitude;
    private static Vector3 Ring(float angle) => new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    // ============================================================================ parts

    private void SetHitbox(bool on)
    {
        if (hitbox == null) return;
        hitbox.enabled = on;
        // Trigger messages still reach disabled scripts, so switch the collider off too: no contact bookkeeping
        // (and no hit cooldown) builds up while the bat merely circles past the player.
        if (hitboxCollider == null) hitboxCollider = hitbox.GetComponent<Collider>();
        if (hitboxCollider != null) hitboxCollider.enabled = on;
    }

    private void UpdateParts()
    {
        if (hurtbox != null) hurtbox.enabled = state != State.Dead && (airVulnerable || state == State.Grounded);
        if (visual == null) return;
        visual.SetMode(state switch
        {
            State.Perched => BatVisual.Mode.Perched,
            State.Screeching => BatVisual.Mode.Screech,
            State.Swooping => BatVisual.Mode.Swoop,
            State.Grounded => BatVisual.Mode.Grounded,
            State.Dead => BatVisual.Mode.Dead,
            _ => BatVisual.Mode.Flying,
        });
        visual.SetGroundedTimeLeft(groundedDuration > 0f ? GroundedTimeLeft / groundedDuration : 0f);
    }

    private void OnValidate()
    {
        if (leashRange < detectionRange) leashRange = detectionRange;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 centre = Application.isPlaying ? home : transform.position;
        Gizmos.color = new Color(1f, 0.45f, 0.1f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);
        Gizmos.color = new Color(1f, 0.2f, 0f, 0.3f);
        Gizmos.DrawWireSphere(centre, leashRange);
        if (startMode == StartMode.Patrolling)
        {
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.8f);
            Vector3 last = centre + Ring(0f) * patrolRadius;
            for (int i = 1; i <= 32; i++)
            {
                Vector3 p = centre + Ring(i / 32f * Mathf.PI * 2f) * patrolRadius;
                Gizmos.DrawLine(last, p);
                last = p;
            }
        }
        if (Application.isPlaying && state == State.Swooping)
        {
            Gizmos.color = Color.red;
            Vector3 last = arcStart;
            for (int i = 1; i <= 16; i++)
            {
                Vector3 p = ArcPoint(arcStart, arcEnd, Mathf.PI * 0.5f * i / 16f);
                Gizmos.DrawLine(last, p);
                last = p;
            }
        }
    }
}
