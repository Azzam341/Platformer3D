using UnityEngine;

/// <summary>
/// Ground enemy that tracks the player's position: once the player is within
/// <see cref="detectionRange"/> it turns toward them and walks at them until it is in contact range,
/// gives up beyond <see cref="loseRange"/>, and stops when the player dies. Contact damage itself is
/// dealt by a <see cref="DamageSource"/> hitbox on a child.
///
/// Reacts to its own <see cref="EnemyHealth"/>: knockback + stun on hits, and a short shrink-out on death.
/// Uses a CharacterController so it follows terrain and slopes without a baked NavMesh.
///
/// Crowd (2026-12-14): chasing robots keep <see cref="separationDistance"/> apart and go round a robot ahead of them,
/// stop <see cref="stopDistance"/> short of the target, and slide off if they end up standing on another robot or
/// the player, so a group never stacks up or climbs onto itself.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(EnemyHealth))]
public class EnemyChaser : MonoBehaviour, IEncounterEnemy
{
    public enum State { Idle, Chasing, Stunned, Dead }

    [Header("Target")]
    [Tooltip("What to chase. Empty = the PlayerHealth in the scene.")]
    [SerializeField] private Transform target;
    [Tooltip("Start chasing when the target is closer than this (m).")]
    [SerializeField, Min(0f)] private float detectionRange = 15f;
    [Tooltip("Stop chasing when the target is farther than this (m). Keep ≥ detection range.")]
    [SerializeField, Min(0f)] private float loseRange = 22f;
    [Tooltip("Stop advancing when this close (m, horizontal centre-to-centre). Keeps a small gap between the robot and " +
             "the target; its contact hitbox reaches a little further forward, so it still hurts at this distance.")]
    [SerializeField, Min(0f)] private float stopDistance = 1.2f;

    [Header("Crowd")]
    [Tooltip("Chasing robots keep at least this far apart (m, centre to centre): they spread out around the target " +
             "instead of queuing into each other's backs or climbing on top of each other.")]
    [SerializeField, Range(0f, 5f)] private float separationDistance = 2.0f;
    [Tooltip("Sideways speed (m/s) at which two robots that are too close move apart.")]
    [SerializeField, Range(0f, 8f)] private float separationSpeed = 2.5f;
    [Tooltip("A robot that ends up on top of another robot (or the player) is pushed off at this speed (m/s).")]
    [SerializeField, Range(0f, 10f)] private float slideOffSpeed = 4.5f;

    [Header("Movement")]
    [SerializeField, Range(0.5f, 10f)] private float moveSpeed = 2.8f;
    [Tooltip("Seconds to reach full speed / stop.")]
    [SerializeField, Range(0f, 1f)] private float accelerationTime = 0.25f;
    [Tooltip("Turn speed toward the target (degrees per second).")]
    [SerializeField, Range(30f, 1080f)] private float turnSpeed = 240f;
    [Tooltip("While the target is horizontally closer than this (e.g. jumping over or standing on the " +
             "enemy) it keeps its current heading instead of spinning around underneath them.")]
    [SerializeField, Range(0f, 3f)] private float holdHeadingRadius = 1.2f;
    [Tooltip("The target counts as overhead when its feet are this far above the enemy's feet.")]
    [SerializeField, Range(0f, 3f)] private float overheadHeight = 0.4f;
    [SerializeField, Range(-80f, -5f)] private float gravity = -25f;

    [Header("Ledges")]
    [Tooltip("Stop at drops (river banks, cliff and island edges) instead of walking off them while chasing. " +
             "Knockback can still push it over. Off by default (open arenas keep the original behaviour).")]
    [SerializeField] private bool avoidLedges = false;
    [Tooltip("How far ahead of its body it checks for ground (m).")]
    [SerializeField, Range(0.1f, 2f)] private float ledgeProbeDistance = 0.6f;
    [Tooltip("A drop deeper than this counts as a ledge (m). Keep it below the height of nearby rafts and steps " +
             "it must not walk down onto.")]
    [SerializeField, Range(0.1f, 3f)] private float maxStepDown = 0.45f;

    [Header("Encounter")]
    [Tooltip("Start powered down: stands still, ignores the player and deals no contact damage until WakeUp() " +
             "is called (by an EncounterController) or it is hit.")]
    [SerializeField] private bool startDormant = false;

    [Header("Knockback (when this enemy is hit)")]
    [SerializeField] private KnockbackMotion knockback = new KnockbackMotion();

    [Header("Animation")]
    [SerializeField] private Animator animator;
    [Tooltip("Ground speed (m/s) at which the walk clip plays at normal speed.")]
    [SerializeField, Min(0.1f)] private float walkAnimationSpeed = 2.8f;

    [Header("Death")]
    [Tooltip("Transform flipped onto its back on death (the visual model, not the root).")]
    [SerializeField] private Transform model;
    [Tooltip("Height above the feet the model rolls around when flipping over.")]
    [SerializeField, Range(0f, 2f)] private float flipPivotHeight = 0.3f;
    [Tooltip("Seconds to roll onto its back.")]
    [SerializeField, Range(0.05f, 2f)] private float flipDuration = 0.35f;
    [Tooltip("Seconds lying on its back before vanishing.")]
    [SerializeField, Range(0f, 5f)] private float lieDuration = 1.2f;
    [Tooltip("Seconds to shrink away at the end, then the object is deactivated.")]
    [SerializeField, Range(0f, 3f)] private float deathDuration = 0.5f;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private State state = State.Idle;

    public State CurrentState => state;
    public Transform Target { get => target; set => target = value; }
    /// <summary>True while powered down (see <see cref="startDormant"/>).</summary>
    public bool IsDormant => dormant;
    /// <summary>Current walking speed on the ground plane (m/s), e.g. for footstep sounds.</summary>
    public float GroundSpeed => new Vector3(planarVelocity.x, 0f, planarVelocity.z).magnitude;
    public bool IsGrounded => controller != null && controller.isGrounded;

    private bool dormant;
    private bool alerted;

    private CharacterController controller;
    private EnemyHealth health;
    private IDamageable targetHealth;
    private Vector3 planarVelocity, planarVelocityRef;
    private float verticalVelocity;
    private float deathTimer;
    private Vector3 baseScale;
    private Vector3 modelBasePosition;
    private Quaternion modelBaseRotation;
    private Vector3 spawnPosition;
    private Quaternion spawnRotation;

    /// <summary>Every enabled chaser, for crowd spacing (no allocation per frame).</summary>
    private static readonly System.Collections.Generic.List<EnemyChaser> Active = new System.Collections.Generic.List<EnemyChaser>();
    // Set by OnControllerColliderHit during Move: standing on another character (robot or player).
    private bool onCharacter;
    private Vector3 offCharacterDirection;
    /// <summary>+1 or -1: which way this robot steps when it has to choose a side (stops pairs mirroring each other).</summary>
    private float sideBias = 1f;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        health = GetComponent<EnemyHealth>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        baseScale = transform.localScale;
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
        if (model == null && animator != null) model = animator.transform;
        if (model != null)
        {
            modelBasePosition = model.localPosition;
            modelBaseRotation = model.localRotation;
        }
        if (target == null)
        {
            var player = FindAnyObjectByType<PlayerHealth>();
            if (player != null) target = player.transform;
        }
        if (target != null) targetHealth = target.GetComponentInParent<IDamageable>();

        dormant = startDormant;
        if (dormant) SetDamageSourcesEnabled(false); // a powered-down robot doesn't hurt on contact
        sideBias = Random.value < 0.5f ? -1f : 1f;
    }

    /// <summary>
    /// Powers the enemy up (encounter start). <paramref name="alert"/>: it knows where the target is and chases
    /// it at any distance instead of waiting for it to come within detection range.
    /// </summary>
    public void WakeUp(bool alert = true)
    {
        if (state == State.Dead) return;
        if (alert) alerted = true;
        if (!dormant) return;
        dormant = false;
        SetDamageSourcesEnabled(true);
    }

    private void OnEnable()
    {
        health.Damaged += OnDamaged;
        health.Died += OnDied;
        if (!Active.Contains(this)) Active.Add(this);
    }

    private void OnDisable()
    {
        health.Damaged -= OnDamaged;
        health.Died -= OnDied;
        Active.Remove(this);
    }

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        if (dormant && healthAfter > 0f) WakeUp(); // hitting a powered-down robot wakes it
        float up = knockback.Apply(info, transform);
        if (up > 0f) verticalVelocity = Mathf.Max(verticalVelocity, up);
        if (knockback.IsStunned && state != State.Dead) state = State.Stunned;
    }

    private void OnDied()
    {
        state = State.Dead;
        deathTimer = 0f;
        SetDamageSourcesEnabled(false); // a dying enemy no longer hurts on contact
    }

    private void SetDamageSourcesEnabled(bool value)
    {
        foreach (var source in GetComponentsInChildren<DamageSource>(true)) source.enabled = value;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (state == State.Dead)
        {
            TickDeath(dt);
            return;
        }

        Vector3 desired = Vector3.zero;
        UpdateState();

        if (state == State.Chasing)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            // Target overhead (jumping over / standing on it): hold heading and wait, so it doesn't spin.
            bool overhead = distance < holdHeadingRadius
                            && target.position.y - transform.position.y > overheadHeight;
            if (!overhead && distance > 1e-3f)
            {
                Vector3 dir = toTarget / distance;
                Quaternion look = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * dt);

                // Walk forward (not straight at the target) so it arcs naturally while turning,
                // and slow down while facing away.
                float facing = Mathf.Clamp01(Vector3.Dot(transform.forward, dir));
                // Crowd: wait behind a robot that is already ahead on the same line, and step apart sideways, so a
                // group spreads around the target instead of pushing into (and riding up onto) each other.
                Vector3 separation = Separation(dir, out float blocked);
                if (distance > stopDistance * transform.lossyScale.x) desired = transform.forward * (moveSpeed * facing * (1f - blocked));
                desired += separation * separationSpeed;
            }
        }

        if (avoidLedges && controller.isGrounded)
        {
            // Wait at the edge (still facing the target) rather than walking off it; also kill any leftover
            // speed heading over the edge, so the smoothing below can't carry it off.
            if (desired.sqrMagnitude > 1e-4f && LedgeAhead(desired.normalized)) desired = Vector3.zero;
            Vector3 flat = new Vector3(planarVelocity.x, 0f, planarVelocity.z);
            if (flat.sqrMagnitude > 1e-4f && LedgeAhead(flat.normalized)) planarVelocity = planarVelocityRef = Vector3.zero;
        }

        planarVelocity = accelerationTime <= 0f
            ? desired
            : Vector3.SmoothDamp(planarVelocity, desired, ref planarVelocityRef, accelerationTime, Mathf.Infinity, dt);

        Vector3 push = knockback.Tick(dt);
        // Never ride on another robot or the player: slide straight off (set by last frame's contacts).
        Vector3 slide = onCharacter ? offCharacterDirection * slideOffSpeed : Vector3.zero;
        onCharacter = false; // Move() reports this frame's contacts again
        Move(planarVelocity + push + slide, dt);
        UpdateAnimation();
    }

    /// <summary>
    /// Spacing from the other chasing robots: a push away from every robot closer than <see cref="separationDistance"/>
    /// (stronger the closer it is, at most 1), turned sideways when the other robot is ahead on the way to the target
    /// so the group fans out. <paramref name="blocked"/> (0..1) is how much a robot ahead blocks the way forward.
    /// </summary>
    private Vector3 Separation(Vector3 toTargetDir, out float blocked)
    {
        blocked = 0f;
        float scale = transform.lossyScale.x;
        float range = separationDistance * scale;
        if (range <= 0f) return Vector3.zero;
        Vector3 me = transform.position;
        Vector3 side = new Vector3(toTargetDir.z, 0f, -toTargetDir.x); // right of the chase line
        Vector3 push = Vector3.zero;
        for (int i = 0; i < Active.Count; i++)
        {
            var other = Active[i];
            if (other == this || other == null || other.state == State.Dead) continue;
            Vector3 offset = me - other.transform.position;
            if (Mathf.Abs(offset.y) > 1.5f * scale) continue; // on another level (a ledge, a raft below)
            offset.y = 0f;
            float d = offset.magnitude;
            if (d >= range) continue;
            Vector3 away = d > 1e-3f ? offset / d : side * sideBias;
            float weight = 1f - d / range;
            float ahead = Vector3.Dot(-away, toTargetDir); // 1 = the other robot is straight ahead
            if (ahead > 0.3f)
            {
                blocked = Mathf.Max(blocked, Mathf.Clamp01(weight * 1.6f) * ahead);
                // Go round it on the side we are already on.
                float which = Vector3.Dot(offset, side);
                away = (away * 0.4f + side * (Mathf.Abs(which) > 0.05f ? Mathf.Sign(which) : sideBias)).normalized;
            }
            push += away * weight;
        }
        return push.sqrMagnitude > 1f ? push.normalized : push;
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        // Standing on another character (a robot or the player): only contacts under this robot, not side bumps.
        if (!(hit.collider is CharacterController) || hit.collider.transform.IsChildOf(transform)) return;
        if (hit.normal.y < 0.35f) return;
        Vector3 away = transform.position - hit.collider.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 1e-4f) away = transform.right * sideBias;
        onCharacter = true;
        offCharacterDirection = away.normalized;
    }

    private void UpdateState()
    {
        // Stay stunned while the knockback timer runs, and until a launched enemy lands again.
        if (knockback.IsStunned || (state == State.Stunned && !controller.isGrounded)) { state = State.Stunned; return; }

        bool targetValid = !dormant && target != null && target.gameObject.activeInHierarchy
                           && (targetHealth == null || !targetHealth.IsDead);
        if (!targetValid) { state = State.Idle; return; }
        if (alerted) { state = State.Chasing; return; } // woken by an encounter: hunts at any range

        Vector3 offset = target.position - transform.position;
        offset.y = 0f;
        float sqr = offset.sqrMagnitude;
        bool chasing = state == State.Chasing || state == State.Stunned;
        float range = chasing ? Mathf.Max(loseRange, detectionRange) : detectionRange;
        state = sqr <= range * range ? State.Chasing : State.Idle;
    }

    private static readonly RaycastHit[] LedgeHits = new RaycastHit[8];

    /// <summary>True when there is no ground within <see cref="maxStepDown"/> just ahead in <paramref name="direction"/>.</summary>
    private bool LedgeAhead(Vector3 direction)
    {
        float scale = transform.lossyScale.x;
        float reach = controller.radius * scale + ledgeProbeDistance;
        Vector3 feet = transform.position + transform.rotation * (controller.center * scale) + Vector3.down * (controller.height * 0.5f * scale);
        Vector3 origin = feet + direction * reach + Vector3.up * 0.5f;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, LedgeHits, 0.5f + maxStepDown, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var col = LedgeHits[i].collider;
            if (col.transform.IsChildOf(transform)) continue;
            if (col is CharacterController) continue; // another robot or the player is not ground
            return false;
        }
        return true;
    }

    private void Move(Vector3 horizontal, float dt)
    {
        if (!controller.enabled) return;
        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f; // stick to slopes
        else verticalVelocity += gravity * dt;
        controller.Move((horizontal + Vector3.up * verticalVelocity) * dt);
    }

    private void UpdateAnimation()
    {
        if (animator == null) return;
        // One looping walk clip: its playback speed follows ground speed (0 = frozen pose when idle).
        float speed = new Vector3(planarVelocity.x, 0f, planarVelocity.z).magnitude;
        animator.speed = speed / walkAnimationSpeed;
    }

    private void TickDeath(float dt)
    {
        // Slide out the knockback, roll onto its back, lie there, then shrink away.
        Move(knockback.Tick(dt), dt);
        if (animator != null) animator.speed = 0f;
        deathTimer += dt;

        float flip = Mathf.Clamp01(deathTimer / flipDuration);
        SetFlip(Mathf.SmoothStep(0f, 180f, flip));

        float shrinkStart = flipDuration + lieDuration;
        if (deathTimer < shrinkStart) return;
        float t = deathDuration > 0f ? Mathf.Clamp01((deathTimer - shrinkStart) / deathDuration) : 1f;
        transform.localScale = baseScale * (1f - t * t);
        if (t >= 1f) gameObject.SetActive(false);
    }

    /// <summary>Rolls the model around its forward axis about a point <see cref="flipPivotHeight"/> above the feet.</summary>
    private void SetFlip(float degrees)
    {
        if (model == null) return;
        Quaternion roll = Quaternion.AngleAxis(degrees, Vector3.forward);
        Vector3 pivot = new Vector3(0f, flipPivotHeight, modelBasePosition.z);
        model.localPosition = pivot + roll * (modelBasePosition - pivot);
        model.localRotation = roll * modelBaseRotation;
    }

    /// <summary>Hook for a spawner/respawn: restores health, scale and AI.</summary>
    public void ResetEnemy()
    {
        health.ResetHealth();
        knockback.Clear();
        planarVelocity = planarVelocityRef = Vector3.zero;
        verticalVelocity = 0f;
        onCharacter = false;
        transform.localScale = baseScale;
        SetFlip(0f);
        state = State.Idle;
        SetDamageSourcesEnabled(!dormant);
        gameObject.SetActive(true);
    }

    /// <summary>
    /// Puts the enemy back exactly as the level started it: spawn position and facing, full health, powered down
    /// again if it started dormant, not alerted (an encounter reset after the player respawns).
    /// </summary>
    public void ResetToSpawn()
    {
        dormant = startDormant;
        alerted = false;
        bool ccWasEnabled = controller.enabled;
        controller.enabled = false; // a CharacterController overrides transform writes while enabled
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        // Full size again before the controller comes back: a robot reused after its death shrink would otherwise
        // re-enable it at almost zero scale ("Step Offset must be less or equal to...") and stay inactive.
        transform.localScale = baseScale;
        controller.enabled = ccWasEnabled;
        ResetEnemy();
    }

    /// <summary>Moves the robot to a new spawn point and resets it there (pooled reuse, e.g. on the motorcycle chase).</summary>
    public void Respawn(Vector3 position, Quaternion rotation)
    {
        spawnPosition = position;
        spawnRotation = rotation;
        ResetToSpawn();
    }

    private void OnValidate()
    {
        if (loseRange < detectionRange) loseRange = detectionRange;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);
        Gizmos.color = new Color(1f, 0.3f, 0f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, loseRange);
    }
}
