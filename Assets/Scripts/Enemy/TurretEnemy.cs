using System;
using UnityEngine;
using UnityEngine.Pool;

/// <summary>
/// Stationary cannon turret.
///
/// Vision is 360°: there is no view cone, it sees the player in any direction within <see cref="detectionRange"/>
/// as long as nothing solid is in between (line of sight from its head). While idle the head sweeps slowly round
/// and the status light is green. When it spots the player the light turns amber, the head swings round (it can
/// turn all the way, no yaw limits) and after a short lock-on it fires a burst of <see cref="shotsPerBurst"/> cannon
/// shells (light red), alternating barrels, then waits <see cref="burstDelay"/> seconds before the next burst.
/// It keeps tracking between bursts; if it loses sight of the player for <see cref="loseSightTime"/> or they leave
/// <see cref="loseRange"/>, it goes back to sweeping.
///
/// Shells come from an <see cref="ObjectPool{T}"/> (prewarmed, never instantiated during play) under a scene-root
/// "…_ShellPool" object, so they don't move with the turret and finish their flight even if it is destroyed.
/// Muzzle flashes and explosions are emitted by two shared particle systems in the same pool root (no spawning).
/// Shells always leave along the barrel, so a player who keeps moving during the burst can dodge it.
/// Uses the shared EnemyHealth / Hurtbox / health bar, and the encounter hooks (<see cref="IEncounterEnemy"/>).
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class TurretEnemy : MonoBehaviour, IEncounterEnemy
{
    public enum State { Idle, Tracking, Firing, Reloading, Dead }

    [Header("Vision (360°)")]
    [Tooltip("What to shoot. Empty = the PlayerHealth in the scene.")]
    [SerializeField] private Transform target;
    [Tooltip("Spots the player within this distance, in any direction (m).")]
    [SerializeField, Min(0f)] private float detectionRange = 12f;
    [Tooltip("Keeps shooting until the player is farther than this (m).")]
    [SerializeField, Min(0f)] private float loseRange = 16f;
    [Tooltip("Ignores the player when they are more than this far above or below it (m).")]
    [SerializeField, Min(0f)] private float detectionHeight = 8f;
    [Tooltip("Walls, crates and terrain block its view.")]
    [SerializeField] private bool requireLineOfSight = true;
    [Tooltip("Seconds without a clear view before it gives up and sweeps again.")]
    [SerializeField, Min(0f)] private float loseSightTime = 1.2f;
    [Tooltip("Height above the player's feet it looks and aims at (m).")]
    [SerializeField, Min(0f)] private float aimHeight = 0.9f;
    [SerializeField] private LayerMask visionMask = ~0;
    [Tooltip("Start powered down (light off, barrel lowered) until WakeUp() or a hit.")]
    [SerializeField] private bool startDormant = false;

    [Header("Head")]
    [Tooltip("Turns around world up (no limits: full 360°).")]
    [SerializeField] private Transform yawPivot;
    [Tooltip("Child of the yaw pivot that tilts the barrels (local X).")]
    [SerializeField] private Transform pitchPivot;
    [Tooltip("Barrel tips (+Z = firing direction). Shots alternate between them.")]
    [SerializeField] private Transform[] muzzles = Array.Empty<Transform>();
    [Tooltip("Turn speed while tracking the player (degrees per second).")]
    [SerializeField, Range(20f, 720f)] private float turnSpeed = 150f;
    [Tooltip("Fraction of the turn speed during a burst: lower = easier to dodge by moving.")]
    [SerializeField, Range(0f, 1f)] private float burstTracking = 0.35f;
    [Tooltip("Idle sweep speed (degrees per second).")]
    [SerializeField, Range(0f, 180f)] private float scanSpeed = 30f;
    [SerializeField, Range(-60f, 0f)] private float minPitch = -30f;
    [SerializeField, Range(0f, 80f)] private float maxPitch = 45f;
    [Tooltip("Starts a burst only when the barrels are within this many degrees of the player.")]
    [SerializeField, Range(1f, 45f)] private float aimTolerance = 8f;

    [Header("Burst")]
    [SerializeField, Range(1, 10)] private int shotsPerBurst = 3;
    [Tooltip("Seconds between the shells of one burst.")]
    [SerializeField, Range(0.05f, 1f)] private float timeBetweenShots = 0.25f;
    [Tooltip("Seconds after the last shell of a burst before the next burst can start.")]
    [SerializeField, Range(0f, 5f)] private float burstDelay = 1.5f;
    [Tooltip("Warning time between spotting the player and the first burst (light blinks amber).")]
    [SerializeField, Range(0f, 2f)] private float lockOnTime = 0.4f;

    [Header("Shells (pooled)")]
    [SerializeField] private CannonShell shellPrefab;
    [SerializeField, Range(2f, 60f)] private float shellSpeed = 16f;
    [SerializeField, Range(0f, 100f)] private float shellDamage = 10f;
    [Tooltip("Knockback speed (m/s) given to the player on a hit.")]
    [SerializeField, Range(0f, 20f)] private float shellKnockback = 7f;
    [Tooltip("Seconds before a shell that hit nothing fizzles out.")]
    [SerializeField, Range(0.5f, 10f)] private float shellLifetime = 2.5f;
    [Tooltip("Random cone added to each shell (degrees).")]
    [SerializeField, Range(0f, 10f)] private float spread = 1.5f;
    [Tooltip("Shells created up front.")]
    [SerializeField, Range(1, 32)] private int poolPrewarm = 6;
    [Tooltip("Most shells kept in the pool (extra ones are destroyed when returned).")]
    [SerializeField, Range(1, 64)] private int poolMax = 16;
    [SerializeField] private LayerMask shellHitMask = ~0;

    [Header("Effects")]
    [SerializeField] private Light statusLight;
    [Tooltip("Small glowing lamp on the head, tinted like the status light (URP Unlit, HDR colour). Optional.")]
    [SerializeField] private Renderer statusLamp;
    [SerializeField, Range(1f, 10f)] private float lampGlow = 3f;
    [SerializeField] private Color idleColor = new Color(0.25f, 1f, 0.35f);
    [SerializeField] private Color alertColor = new Color(1f, 0.6f, 0.1f);
    [SerializeField] private Color firingColor = new Color(1f, 0.12f, 0.08f);
    [Tooltip("Ground ring showing the vision range. Optional.")]
    [SerializeField] private LineRenderer rangeRing;
    [SerializeField] private Color ringIdleColor = new Color(0.3f, 1f, 0.4f, 0.55f);
    [SerializeField] private Color ringAlertColor = new Color(1f, 0.2f, 0.1f, 0.95f);
    [Tooltip("Short light flash at the muzzle on each shot. Optional.")]
    [SerializeField] private Light muzzleLight;
    [Tooltip("How far the barrels kick back on each shot (m).")]
    [SerializeField, Range(0f, 0.5f)] private float recoil = 0.12f;
    [Tooltip("Additive particle material (VFX_Particle), shared with the punch and blaster effects.")]
    [SerializeField] private Material particleMaterial;
    [SerializeField, Range(0f, 10f)] private float particleGlow = 3f;
    [SerializeField] private ImpactSettings muzzleFlash = new ImpactSettings();
    [SerializeField] private ImpactSettings explosionEffect = new ImpactSettings();

    [Header("Death")]
    [SerializeField] private ImpactSettings deathBurst = new ImpactSettings();
    [Tooltip("Seconds the wreck stays before it shrinks away.")]
    [SerializeField, Range(0f, 5f)] private float wreckDuration = 1.2f;
    [SerializeField, Range(0f, 3f)] private float shrinkDuration = 0.4f;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private State state = State.Idle;

    public State CurrentState => state;
    public bool IsDormant => dormant;
    public Transform Target { get => target; set { target = value; targetHealth = value != null ? value.GetComponentInParent<IDamageable>() : null; } }

    /// <summary>The player was spotted (start of tracking from idle).</summary>
    public event Action Spotted;
    /// <summary>A shell left barrel <c>muzzleIndex</c>; <c>shotIndex</c> counts 0..shotsPerBurst-1.</summary>
    public event Action<int, int> Fired;
    /// <summary>The last shell of a burst has left: the delay starts.</summary>
    public event Action BurstFinished;
    /// <summary>Lost the player and went back to sweeping.</summary>
    public event Action LostTarget;

    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private EnemyHealth health;
    private IDamageable targetHealth;
    private ObjectPool<CannonShell> shells;
    private Transform poolRoot;
    private ParticleSystem sparks, flashes;
    private MaterialPropertyBlock block, lampBlock;

    private bool dormant, alerted;
    private float provokedUntil;
    private float timer, unseenTime, shotTimer;
    private int shotIndex, nextMuzzle;
    private float yaw, pitch, restYaw;
    private float kick, muzzleLightLeft, flinch;
    private float deathTimer;
    private Vector3 spawnPosition, baseScale, pitchBasePosition;
    private Quaternion spawnRotation;

    // ============================================================================ lifecycle

    private void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (yawPivot == null) yawPivot = transform;
        if (target == null)
        {
            var player = FindAnyObjectByType<PlayerHealth>();
            if (player != null) target = player.transform;
        }
        if (target != null) targetHealth = target.GetComponentInParent<IDamageable>();

        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
        baseScale = transform.localScale;
        restYaw = yaw = yawPivot.localEulerAngles.y;
        if (pitchPivot != null) pitchBasePosition = pitchPivot.localPosition;
        dormant = startDormant;
        block = new MaterialPropertyBlock();
        lampBlock = new MaterialPropertyBlock();

        poolRoot = new GameObject($"{name}_ShellPool").transform;
        shells = new ObjectPool<CannonShell>(CreateShell,
            s => s.gameObject.SetActive(true),
            s => { s.ResetForPool(); s.gameObject.SetActive(false); },
            s => { if (s != null) Destroy(s.gameObject); },
            collectionCheck: false, defaultCapacity: poolPrewarm, maxSize: Mathf.Max(poolMax, poolPrewarm));
        Prewarm(poolPrewarm);

        if (particleMaterial != null)
        {
            sparks = PlayerAttackEffects.CreateImpactParticles("Turret_Sparks", poolRoot, particleMaterial, true, 256, particleGlow, 1.2f, block);
            flashes = PlayerAttackEffects.CreateImpactParticles("Turret_Flash", poolRoot, particleMaterial, false, 64, particleGlow, 0f, block);
        }
        if (muzzleLight != null) muzzleLight.enabled = false;
    }

    private void Start() => ApplyLook();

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

    private void OnDestroy()
    {
        shells?.Clear();
        if (poolRoot != null) Destroy(poolRoot.gameObject);
    }

    private CannonShell CreateShell()
    {
        var s = Instantiate(shellPrefab, poolRoot);
        s.gameObject.SetActive(false);
        return s;
    }

    private void Prewarm(int count)
    {
        if (shellPrefab == null) return;
        var tmp = new CannonShell[count];
        for (int i = 0; i < count; i++) tmp[i] = shells.Get();
        for (int i = 0; i < count; i++) shells.Release(tmp[i]);
    }

    /// <summary>Powers the turret up. <paramref name="alert"/>: it hunts the player at any range (line of sight still needed).</summary>
    public void WakeUp(bool alert = true)
    {
        if (state == State.Dead) return;
        if (alert) alerted = true;
        dormant = false;
    }

    /// <summary>Back to how the level started it: full health, idle sweep (or dormant), head at rest.</summary>
    public void ResetToSpawn()
    {
        dormant = startDormant;
        alerted = false;
        provokedUntil = 0f;
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        transform.localScale = baseScale;
        gameObject.SetActive(true);
        health.ResetHealth();
        yaw = restYaw;
        pitch = 0f;
        kick = flinch = 0f;
        Enter(State.Idle);
        ApplyLook();
    }

    // ============================================================================ damage

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        if (healthAfter <= 0f) return;
        if (dormant) WakeUp(alert: false);
        provokedUntil = Time.time + 5f; // shot from out of range: turn and look for the shooter
        flinch = 1f;
        if (state == State.Idle) Enter(State.Tracking);
    }

    private void OnDied()
    {
        Enter(State.Dead);
        deathTimer = 0f;
        if (sparks != null && yawPivot != null)
            PlayerAttackEffects.EmitImpact(sparks, flashes, deathBurst, yawPivot.position + Vector3.up * 0.2f, Vector3.up);
        ApplyLook();
    }

    // ============================================================================ update

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        kick = Mathf.MoveTowards(kick, 0f, dt * 6f);
        flinch = Mathf.MoveTowards(flinch, 0f, dt * 5f);
        if (muzzleLight != null && muzzleLightLeft > 0f)
        {
            muzzleLightLeft -= dt;
            if (muzzleLightLeft <= 0f) muzzleLight.enabled = false;
        }

        if (state == State.Dead)
        {
            TickDeath(dt);
            return;
        }
        timer += dt;

        bool sees = Sees(out Vector3 aimPoint);
        if (state != State.Idle) unseenTime = sees ? 0f : unseenTime + dt;

        switch (state)
        {
            case State.Idle:
                if (dormant) { pitch = Mathf.MoveTowards(pitch, minPitch * 0.6f, 40f * dt); break; }
                yaw += scanSpeed * dt; // slow 360° sweep
                pitch = Mathf.MoveTowards(pitch, 0f, 40f * dt);
                if (sees) { Enter(State.Tracking); Spotted?.Invoke(); }
                break;

            case State.Tracking:
                if (GaveUp()) break;
                AimAt(aimPoint, turnSpeed, dt);
                if (sees && timer >= lockOnTime && AimError(aimPoint) <= aimTolerance) StartBurst();
                break;

            case State.Firing:
                AimAt(aimPoint, turnSpeed * burstTracking, dt);
                shotTimer -= dt;
                if (shotTimer <= 0f)
                {
                    Fire();
                    shotIndex++;
                    shotTimer = timeBetweenShots;
                    if (shotIndex >= shotsPerBurst)
                    {
                        Enter(State.Reloading);
                        BurstFinished?.Invoke();
                    }
                }
                break;

            case State.Reloading:
                AimAt(aimPoint, turnSpeed, dt); // keeps following the player during the delay
                if (timer < burstDelay) break;
                if (GaveUp()) break;
                if (sees && AimError(aimPoint) <= aimTolerance) StartBurst();
                else if (sees) Enter(State.Tracking, keepTimer: true); // swing round first, no new lock-on wait
                break;
        }
        ApplyLook();
    }

    private bool GaveUp()
    {
        if (TargetValid() && unseenTime <= loseSightTime && InRange(loseRange)) return false;
        Enter(State.Idle);
        LostTarget?.Invoke();
        return true;
    }

    private void StartBurst()
    {
        Enter(State.Firing);
        shotIndex = 0;
        shotTimer = 0f; // first shell at once
    }

    private void Enter(State next, bool keepTimer = false)
    {
        state = next;
        if (!keepTimer) timer = 0f;
        if (next == State.Idle) unseenTime = 0f;
    }

    // ============================================================================ vision

    private bool TargetValid() =>
        !dormant && target != null && target.gameObject.activeInHierarchy && (targetHealth == null || !targetHealth.IsDead);

    private bool InRange(float range)
    {
        Vector3 offset = target.position - transform.position;
        if (Mathf.Abs(offset.y) > detectionHeight) return false;
        offset.y = 0f;
        return offset.sqrMagnitude <= range * range;
    }

    /// <summary>360° check: in range (any direction) and, if required, an unobstructed line from the head.</summary>
    private bool Sees(out Vector3 aimPoint)
    {
        aimPoint = target != null ? target.position + Vector3.up * aimHeight : transform.position;
        if (!TargetValid()) return false;
        float range = alerted ? Mathf.Infinity
                    : Time.time < provokedUntil ? loseRange * 1.5f
                    : state == State.Idle ? detectionRange : loseRange;
        if (!float.IsInfinity(range) && !InRange(range)) return false;
        return !requireLineOfSight || ClearLine(EyePosition, aimPoint);
    }

    private Vector3 EyePosition => (pitchPivot != null ? pitchPivot.position : yawPivot.position) + Vector3.up * 0.1f;

    private bool ClearLine(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        float distance = d.magnitude;
        if (distance < 1e-3f) return true;
        int count = Physics.RaycastNonAlloc(from, d / distance, Hits, distance, visionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var col = Hits[i].collider;
            if (col.transform.IsChildOf(transform)) continue;                 // itself
            if (target != null && col.transform.IsChildOf(target.root)) continue; // the player
            if (col.GetComponentInParent<EnemyHealth>() != null) continue;    // other enemies don't block its view
            return false;
        }
        return true;
    }

    // ============================================================================ aiming and firing

    private void AimAt(Vector3 point, float speed, float dt)
    {
        Vector3 local = transform.InverseTransformPoint(point) - transform.InverseTransformPoint(EyePosition);
        float wantYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        float flat = new Vector2(local.x, local.z).magnitude;
        float wantPitch = Mathf.Clamp(Mathf.Atan2(local.y, Mathf.Max(flat, 0.01f)) * Mathf.Rad2Deg, minPitch, maxPitch);
        yaw = Mathf.MoveTowardsAngle(yaw, wantYaw, speed * dt);
        pitch = Mathf.MoveTowards(pitch, wantPitch, speed * 0.6f * dt);
    }

    private float AimError(Vector3 point)
    {
        Transform m = muzzles.Length > 0 && muzzles[0] != null ? muzzles[0] : (pitchPivot != null ? pitchPivot : yawPivot);
        Vector3 to = point - m.position;
        Vector3 flatTo = new Vector3(to.x, 0f, to.z), flatFwd = new Vector3(m.forward.x, 0f, m.forward.z);
        return flatTo.sqrMagnitude < 1e-4f ? 0f : Vector3.Angle(flatFwd, flatTo);
    }

    private void Fire()
    {
        if (shellPrefab == null || muzzles.Length == 0) return;
        int index = nextMuzzle % muzzles.Length;
        nextMuzzle = index + 1;
        Transform m = muzzles[index];
        if (m == null) return;

        // Along the barrel, with a little spread: the shell goes where the turret is pointing, not where the player is.
        Vector3 dir = Quaternion.AngleAxis(UnityEngine.Random.Range(-spread, spread), m.up)
                    * Quaternion.AngleAxis(UnityEngine.Random.Range(-spread, spread), m.right) * m.forward;
        var shell = shells.Get();
        shell.Launch(m.position, dir, shellSpeed, shellLifetime, shellDamage, shellKnockback, gameObject, shellHitMask,
                     s => { if (s != null && s.gameObject.activeSelf) shells.Release(s); }, OnShellImpact);

        if (sparks != null) PlayerAttackEffects.EmitImpact(sparks, flashes, muzzleFlash, m.position, m.forward);
        if (muzzleLight != null)
        {
            muzzleLight.transform.position = m.position;
            muzzleLight.enabled = true;
            muzzleLightLeft = 0.06f;
        }
        kick = 1f;
        Fired?.Invoke(index, shotIndex);
    }

    private void OnShellImpact(Vector3 point, Vector3 normal, bool hitPlayer)
    {
        if (sparks != null) PlayerAttackEffects.EmitImpact(sparks, flashes, explosionEffect, point, normal);
    }

    // ============================================================================ look

    private void ApplyLook()
    {
        float jitter = flinch > 0f ? Mathf.Sin(Time.time * 70f) * 6f * flinch : 0f;
        if (yawPivot != null && yawPivot != transform) yawPivot.localRotation = Quaternion.Euler(0f, yaw + jitter, 0f);
        else if (yawPivot == transform) transform.rotation = spawnRotation * Quaternion.Euler(0f, yaw - restYaw, 0f);
        if (pitchPivot != null)
        {
            pitchPivot.localRotation = Quaternion.Euler(-pitch, 0f, 0f); // positive pitch = barrels up
            pitchPivot.localPosition = pitchBasePosition - Vector3.forward * (recoil * kick * kick);
        }

        Color light, ring;
        bool lit = state != State.Dead && !dormant;
        switch (state)
        {
            case State.Tracking:
                // Blinks amber while locking on, steady amber while swinging round after a burst.
                light = alertColor * (timer < lockOnTime && Mathf.Repeat(Time.time * 10f, 1f) < 0.5f ? 0.3f : 1f);
                ring = ringAlertColor;
                break;
            case State.Firing: light = firingColor; ring = ringAlertColor; break;
            case State.Reloading: light = firingColor * (0.5f + 0.5f * Mathf.Abs(Mathf.Sin(Time.time * 6f))); ring = ringAlertColor; break;
            default: light = idleColor; ring = ringIdleColor; break;
        }
        if (statusLight != null)
        {
            statusLight.enabled = lit;
            statusLight.color = light;
        }
        if (statusLamp != null && lampBlock != null)
        {
            lampBlock.SetColor(BaseColorId, lit ? light * lampGlow : new Color(0.05f, 0.05f, 0.05f));
            statusLamp.SetPropertyBlock(lampBlock);
        }
        if (rangeRing != null)
        {
            rangeRing.enabled = lit;
            rangeRing.startColor = rangeRing.endColor = ring;
        }
    }

    private void TickDeath(float dt)
    {
        deathTimer += dt;
        pitch = Mathf.MoveTowards(pitch, minPitch, 120f * dt); // barrels slump
        ApplyLook();
        if (deathTimer < wreckDuration) return;
        float t = shrinkDuration > 0f ? Mathf.Clamp01((deathTimer - wreckDuration) / shrinkDuration) : 1f;
        transform.localScale = baseScale * (1f - t * t);
        if (t >= 1f) gameObject.SetActive(false);
    }

    private void OnValidate()
    {
        if (loseRange < detectionRange) loseRange = detectionRange;
        if (poolMax < poolPrewarm) poolMax = poolPrewarm;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.1f, 0.7f);
        Vector3 c = transform.position;
        Vector3 last = c + new Vector3(detectionRange, 0f, 0f);
        for (int i = 1; i <= 48; i++)
        {
            float a = i / 48f * Mathf.PI * 2f;
            Vector3 p = c + new Vector3(Mathf.Cos(a) * detectionRange, 0f, Mathf.Sin(a) * detectionRange);
            Gizmos.DrawLine(last, p);
            last = p;
        }
        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.3f);
        Gizmos.DrawWireSphere(c, loseRange);
    }
}
