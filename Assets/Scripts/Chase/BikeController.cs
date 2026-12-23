using System;
using UnityEngine;

/// <summary>
/// The motorcycle on the endless chase (root of the bike: kinematic Rigidbody + trigger capsule, <see cref="PlayerHealth"/>,
/// tag Player). Free steering, not lanes: the stick / A-D / arrow keys set a sideways speed that builds up quickly and
/// settles quickly when released (responsive, no floaty drift), the road's edges push back, and forward speed follows
/// <see cref="TargetSpeed"/> (set by the <see cref="ChaseDirector"/> as the chase speeds up). Jump is <see cref="BikeJump"/>.
///
/// Running into a <see cref="ChaseHazard"/> costs health, knocks the speed down for a moment (the pursuer gains) and
/// gives a short invulnerable blink. Missing a jump over a ravine costs more and drops the bike back on the far side.
/// When health runs out, or the pursuer catches up, the bike crashes and the level's Game Over follows.
/// Input comes from the shared <see cref="PlayerInputHandler"/> (Move and Jump as on foot, plus Boost, Brake, Wheelie).
///
/// 2026-12-24: holding Boost adds speed while the boost charge lasts (it drains, and recharges when released); holding
/// Brake slows the bike to a speed that still clears a ravine. The giant's gap follows both (<see cref="PursuerController"/>).
/// Holding Wheelie only sets <see cref="WheelieHeld"/>: <see cref="BikeVisual"/> lifts the front wheel, the ride is unchanged.
/// </summary>
[RequireComponent(typeof(BikeJump))]
public class BikeController : MonoBehaviour
{
    /// <summary>Seized: the giant has the bike (no control); the crash follows.</summary>
    public enum Mode { Parked, Riding, Crashed, Cinematic, Seized }

    [Header("References (found automatically if empty)")]
    [SerializeField] private PlayerInputHandler input;
    [SerializeField] private ChaseTrack track;
    [SerializeField] private PlayerHealth health;

    [Header("Speed")]
    [Tooltip("Forward acceleration / braking towards the target speed (m/s²).")]
    [SerializeField, Range(1f, 30f)] private float acceleration = 9f;
    [Tooltip("Seconds for the speed loss of a hit to wear off.")]
    [SerializeField, Range(0.2f, 5f)] private float hitRecovery = 1.6f;

    [Header("Boost (hold)")]
    [Tooltip("Extra speed while boosting (m/s).")]
    [SerializeField, Range(1f, 20f)] private float boostSpeed = 7f;
    [SerializeField, Range(1f, 40f)] private float boostAcceleration = 14f;
    [Tooltip("Seconds a full charge lasts.")]
    [SerializeField, Range(0.5f, 10f)] private float boostDuration = 2.5f;
    [Tooltip("Seconds from empty to full.")]
    [SerializeField, Range(1f, 30f)] private float boostRecharge = 8f;
    [Tooltip("An emptied boost can start again from this much charge.")]
    [SerializeField, Range(0f, 1f)] private float boostRestart = 0.2f;

    [Header("Brake (hold)")]
    [Tooltip("Speed while braking, as a share of the current riding speed...")]
    [SerializeField, Range(0.2f, 1f)] private float brakeShare = 0.6f;
    [Tooltip("...but never slower than this (m/s): it still clears a 7 m ravine.")]
    [SerializeField, Range(12f, 30f)] private float brakeFloor = 16f;
    [SerializeField, Range(1f, 40f)] private float brakeDeceleration = 12f;

    [Header("Steering")]
    [Tooltip("Sideways speed at full steer (m/s).")]
    [SerializeField, Range(2f, 20f)] private float maxSteerSpeed = 11f;
    [Tooltip("How fast the sideways speed builds up (m/s²).")]
    [SerializeField, Range(5f, 120f)] private float steerAcceleration = 50f;
    [Tooltip("How fast it settles when the stick is released or reversed (m/s²).")]
    [SerializeField, Range(5f, 150f)] private float steerDeceleration = 66f;
    [Tooltip("Steering authority in the air (0..1).")]
    [SerializeField, Range(0f, 1f)] private float airSteer = 0.6f;
    [Tooltip("Share of the sideways speed bounced back off the road edge.")]
    [SerializeField, Range(0f, 1f)] private float edgeBounce = 0.3f;

    [Header("Hits and falls")]
    [SerializeField, Range(0f, 4f)] private float invulnerableTime = 1.4f;
    [Tooltip("Damage for falling into a ravine (the bike is put back on the far side).")]
    [SerializeField, Min(0f)] private float fallDamage = 30f;
    [Tooltip("Height below the road at which a fall into a ravine is caught.")]
    [SerializeField, Range(-20f, -0.5f)] private float fallLimit = -2.5f;
    // Coming back over the road from lower than this (m) means the bike hit the ravine's far wall; less is a landing.
    private const float LandingTolerance = 0.35f;

    public Mode CurrentMode { get; private set; } = Mode.Parked;
    /// <summary>Forward speed the bike settles at (set by the director).</summary>
    public float TargetSpeed { get; set; } = 14f;
    public float Speed { get; private set; }
    public float SteerVelocity { get; private set; }
    public float MaxSteerSpeed => maxSteerSpeed;
    /// <summary>Steering input this frame (-1..1).</summary>
    public float SteerInput { get; private set; }
    public bool SteeringEnabled { get; set; } = true;
    public bool JumpEnabled { get; set; } = true;
    public bool Invulnerable => invulnerableLeft > 0f;
    /// <summary>Boost charge, 0..1.</summary>
    public float BoostCharge { get; private set; } = 1f;
    public bool Boosting { get; private set; }
    public bool Braking { get; private set; }
    /// <summary>The boost ran empty and waits for a little charge (and for the button to be let go).</summary>
    public bool BoostLocked { get; private set; }
    /// <summary>The rider holds the wheelie (the look follows it; the ride does not change).</summary>
    public bool WheelieHeld { get; private set; }
    /// <summary>How far the brake has slowed the bike, 0..1 (1 = the full braking speed). The giant gains by this.</summary>
    public float BrakeAmount { get; private set; }
    /// <summary>Raised when a boost starts.</summary>
    public event Action BoostStarted;
    /// <summary>
    /// The bike's jump. Found on first use, so other components can subscribe to its events in their own OnEnable even
    /// when that runs before this component's Awake (2026-12-15: BikeAudio threw a NullReferenceException there).
    /// </summary>
    public BikeJump Jump => jump != null ? jump : (jump = GetComponent<BikeJump>());
    private BikeJump jump;
    public PlayerHealth Health => health;

    /// <summary>Raised when a hazard hits the bike.</summary>
    public event Action<ChaseHazard> HitHazard;
    /// <summary>Raised when the bike fell into a ravine (and was put back on the far side).</summary>
    public event Action FellIntoGap;
    /// <summary>Raised when the bike scrapes a road edge.</summary>
    public event Action EdgeScrape;
    /// <summary>Raised when the bike crashes for good (health gone or caught).</summary>
    public event Action Crashed;

    private float slowFactor = 1f;
    private float invulnerableLeft;
    private float edgeCooldown;

    private void Awake()
    {
        jump = GetComponent<BikeJump>();
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
        if (track == null) track = FindAnyObjectByType<ChaseTrack>();
        if (health == null) health = GetComponent<PlayerHealth>();
    }

    private void OnEnable() { if (health != null) health.Died += OnDied; }
    private void OnDisable() { if (health != null) health.Died -= OnDied; }

    /// <summary>Starts riding at <paramref name="speed"/> (the story has handed over).</summary>
    public void StartRiding(float speed)
    {
        CurrentMode = Mode.Riding;
        Speed = speed;
        TargetSpeed = speed;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || CurrentMode == Mode.Parked || CurrentMode == Mode.Cinematic) return;

        bool control = CurrentMode == Mode.Riding && input != null && input.InputEnabled && !input.IsPaused;
        SteerInput = control && SteeringEnabled ? Mathf.Clamp(input.SteerInput, -1f, 1f) : 0f;
        WheelieHeld = control && input.WheelieHeld;
        Braking = control && input.BrakeHeld;
        TickBoost(control && input.BoostHeld && !Braking, dt);
        bool jumpPressed = control && JumpEnabled && input.JumpPressed;

        // ---- Forward speed
        slowFactor = Mathf.MoveTowards(slowFactor, 1f, dt / Mathf.Max(0.05f, hitRecovery));
        bool stopping = CurrentMode == Mode.Crashed || CurrentMode == Mode.Seized;
        float cruise = TargetSpeed * slowFactor;
        float braked = Mathf.Min(cruise, Mathf.Max(brakeFloor, TargetSpeed * brakeShare));
        float target = stopping ? 0f : Braking ? braked : Boosting ? cruise + boostSpeed : cruise;
        float rate01 = stopping ? 14f : Braking && Speed > target ? brakeDeceleration : Boosting && Speed < target ? boostAcceleration : acceleration;
        Speed = Mathf.MoveTowards(Speed, target, rate01 * dt);
        BrakeAmount = Braking ? Mathf.Clamp01(1f - (Speed - braked) / Mathf.Max(1f, TargetSpeed - braked)) : 0f;

        // ---- Steering: quick build-up, quicker settle, so evasive moves are crisp
        float authority = Jump.Airborne ? airSteer : 1f;
        float want = SteerInput * maxSteerSpeed;
        bool building = Mathf.Abs(want) > Mathf.Abs(SteerVelocity) && Mathf.Sign(want) == Mathf.Sign(SteerVelocity) || Mathf.Approximately(SteerVelocity, 0f);
        float rate = (building ? steerAcceleration : steerDeceleration) * authority;
        SteerVelocity = Mathf.MoveTowards(SteerVelocity, want, rate * dt);

        Vector3 p = transform.position;
        p.x += SteerVelocity * dt;
        p.z += Speed * dt;
        float limit = track != null ? track.RideHalfWidth : 5f;
        if (Mathf.Abs(p.x) > limit)
        {
            p.x = Mathf.Sign(p.x) * limit;
            SteerVelocity = -SteerVelocity * edgeBounce;
            if (edgeCooldown <= 0f) { EdgeScrape?.Invoke(); edgeCooldown = 0.4f; }
        }
        edgeCooldown -= dt;

        // ---- Vertical
        float groundY = 0f;
        bool hasGround = track == null || track.GroundAt(p.x, p.z, out groundY);
        if (CurrentMode == Mode.Seized) { hasGround = true; groundY = 0f; } // the giant holds it: never into a ravine
        // At speed a ravine is crossed before the bike drops to the fall limit, so the far wall counts too. The height is
        // last frame's (still over the ravine): a fast landing from above that ends below the road in one step is no fall.
        bool hitFarWall = hasGround && Jump.Airborne && Jump.VerticalSpeed <= 0f && Jump.Height < groundY - LandingTolerance;
        if (hitFarWall && CurrentMode == Mode.Riding) p = RecoverFromFall(p);
        else
        {
            p.y = Jump.Tick(jumpPressed, hasGround, groundY, dt);
            if (p.y < fallLimit && CurrentMode == Mode.Riding) p = RecoverFromFall(p);
        }
        transform.position = p;

        invulnerableLeft = Mathf.Max(0f, invulnerableLeft - dt);
    }

    private void TickBoost(bool held, float dt)
    {
        if (BoostLocked && !held && BoostCharge >= boostRestart) BoostLocked = false;
        bool was = Boosting;
        Boosting = held && !BoostLocked && BoostCharge > 0f;
        if (Boosting)
        {
            BoostCharge = Mathf.Max(0f, BoostCharge - dt / boostDuration);
            if (BoostCharge <= 0f) BoostLocked = true;
            if (!was) BoostStarted?.Invoke();
        }
        else BoostCharge = Mathf.Min(1f, BoostCharge + dt / boostRecharge);
    }

    /// <summary>Fills the boost (the giant's surge always leaves the rider an answer).</summary>
    public void RefillBoost() { BoostCharge = 1f; BoostLocked = false; }

    private void ClearRiderInputs()
    {
        Boosting = Braking = WheelieHeld = false;
        BrakeAmount = 0f;
        SteerInput = 0f;
    }

    /// <summary>The giant has hold of the bike: the rider loses control, and <see cref="Caught"/> ends it a moment later.</summary>
    public void Seize()
    {
        if (CurrentMode != Mode.Riding) return;
        CurrentMode = Mode.Seized;
        invulnerableLeft = 0f;
        SteerVelocity = 0f;
        ClearRiderInputs();
    }

    private Vector3 RecoverFromFall(Vector3 p)
    {
        // Put the bike back on the road just past the ravine, hurt, slowed, briefly untouchable.
        var seg = track != null ? track.SegmentAt(ChaseWorld.Absolute(p.z)) : null;
        float resume = seg != null && seg.HasGap ? ChaseWorld.Local(seg.GapEnd) + 2.5f : p.z + 8f;
        p = new Vector3(Mathf.Clamp(p.x, -2f, 2f), 0f, resume);
        Jump.ResetToGround(0f);
        SteerVelocity = 0f;
        slowFactor = 0.45f;
        invulnerableLeft = invulnerableTime;
        if (health != null) health.TakeDamage(DamageInfo.FromEnvironment(fallDamage, gameObject, p));
        FellIntoGap?.Invoke();
        return p;
    }

    private void OnTriggerEnter(Collider other)
    {
        var hazard = other.GetComponentInParent<ChaseHazard>();
        if (hazard != null) TryHit(hazard);
    }

    private void OnTriggerStay(Collider other)
    {
        // A hazard still overlapping when the blink ends counts too.
        if (invulnerableLeft > 0f) return;
        var hazard = other.GetComponentInParent<ChaseHazard>();
        if (hazard != null) TryHit(hazard);
    }

    private void TryHit(ChaseHazard hazard)
    {
        if (CurrentMode != Mode.Riding || invulnerableLeft > 0f || !hazard.Active) return;
        hazard.OnBikeHit(this);
        slowFactor = Mathf.Min(slowFactor, hazard.Slowdown);
        invulnerableLeft = invulnerableTime;
        if (health != null) health.TakeDamage(new DamageInfo(hazard.Damage, hazard.gameObject, transform.position));
        HitHazard?.Invoke(hazard);
    }

    /// <summary>The pursuer has caught the bike: game over.</summary>
    public void Caught(GameObject by)
    {
        if (CurrentMode != Mode.Riding && CurrentMode != Mode.Seized) return;
        if (health != null && !health.IsDead) health.Kill(by);
        else Crash();
    }

    /// <summary>The ending takes the bike over: no input, no hits; <see cref="ChaseFinale"/> moves it from now on.</summary>
    public void BeginCinematic()
    {
        CurrentMode = Mode.Cinematic;
        SteerVelocity = 0f;
        ClearRiderInputs();
        invulnerableLeft = 0f;
    }

    /// <summary>Places the bike for this frame of a cinematic; the speed drives the wheels and the engine sound.</summary>
    public void SetCinematicMotion(Vector3 position, float speed)
    {
        if (CurrentMode != Mode.Cinematic) return;
        transform.position = position;
        Speed = speed;
    }

    private void OnDied() => Crash();

    private void Crash()
    {
        if (CurrentMode == Mode.Crashed) return;
        CurrentMode = Mode.Crashed;
        SteerVelocity = 0f;
        ClearRiderInputs();
        Crashed?.Invoke();
    }

    private void OnValidate()
    {
        if (steerDeceleration < steerAcceleration) steerDeceleration = steerAcceleration;
    }
}
