using System;
using UnityEngine;
using UnityEngine.Pool;

/// <summary>
/// The blaster (Gun mode of <see cref="PlayerWeaponMode"/>). Every frame, after the Animator:
///   1. Aim: a ray from the centre of the camera view finds the target point (the first enemy / wall hit beyond the
///      player, or a far point straight ahead).
///   2. Facing and upper body: in Gun mode the character turns to face where the camera looks (it moves in any
///      direction with the pistol walk / run / strafe animations); the spine then turns a little more (within limits)
///      so the muzzle points exactly at the target, also up and down.
///   3. Fire: while the attack input is held, at the fire rate: a muzzle burst (same particle look as the punch hits),
///      a light flash, the gun's energy coils flare, a sound, a small recoil, and a pooled <see cref="LaserBolt"/>
///      leaves the muzzle towards the target point. Hits burst like a punch hit and shake the camera slightly.
/// There is no firing clip, so the shot happens on the frame of the press; a firing clip's animation event can call
/// <see cref="FireFromAnimationEvent"/> instead.
///   4. Limits (2026-12-14): every shot adds heat; at full heat the blaster overheats (vent hiss, sparks, pulsing red
///      coils) and stays locked until it has fully cooled, so it can't be fired non-stop from a distance. Each shot
///      also uses one energy cell (<see cref="Ammo"/>); cells come from <see cref="AmmoPickup"/>s that defeated enemies
///      drop. With no cells the trigger only clicks: switch to fists. A checkpoint respawn refills to a minimum.
/// </summary>
[DefaultExecutionOrder(100)] // after the Animator, the camera and the other player LateUpdates
[RequireComponent(typeof(PlayerController), typeof(PlayerWeaponMode))]
public class PlayerGun : MonoBehaviour
{
    /// <summary>The blaster never holds more energy cells than this, whatever the scene or a pickup says.</summary>
    public const int AmmoCap = 25;

    [Header("References")]
    [Tooltip("Where bolts leave the gun (the barrel tip); its forward (+Z) is the barrel direction.")]
    [SerializeField] private Transform muzzle;
    [Tooltip("Found automatically (Camera.main) if empty.")]
    [SerializeField] private Camera aimCamera;
    [Tooltip("Found automatically if empty: shaken a little when a bolt hits something that takes damage.")]
    [SerializeField] private ThirdPersonCamera cameraRig;

    [Header("Aim")]
    [Tooltip("Longest aim ray (m); with no hit the bolt flies to a point this far along the view.")]
    [SerializeField, Range(10f, 500f)] private float maxAimDistance = 150f;
    [Tooltip("Scenery (a tree trunk, a wall) closer than this in front of the muzzle doesn't bend the aim: the gun keeps " +
             "pointing along the view, to a point this far ahead.")]
    [SerializeField, Range(0.5f, 10f)] private float minSceneryAim = 4f;
    [Tooltip("The same for enemies: much closer ones still count, but the gun never folds onto a point beside the muzzle.")]
    [SerializeField, Range(0.25f, 5f)] private float minTargetAim = 1f;
    [Tooltip("What the aim ray and the bolts can hit.")]
    [SerializeField] private LayerMask hitMask = ~0;
    [Tooltip("Spine bones turned to point the gun at the target, lowest first, with their share of the turn.")]
    [SerializeField] private Transform[] spineBones = Array.Empty<Transform>();
    [SerializeField] private float[] spineShares = { 0.3f, 0.3f, 0.4f };
    [Tooltip("Largest angle (degrees) the upper body turns away from the animation to aim.")]
    [SerializeField, Range(0f, 120f)] private float maxAimTurn = 70f;
    [Tooltip("Degrees per second the character turns to face the camera direction in Gun mode.")]
    [SerializeField, Range(0f, 1440f)] private float faceTurnSpeed = 720f;

    [Header("Firing")]
    [Tooltip("Seconds between shots while the fire input is held.")]
    [SerializeField, Range(0.03f, 2f)] private float fireInterval = 0.28f;
    [Tooltip("Shots only fire once the gun is at least this far drawn (stops shots during the switch).")]
    [SerializeField, Range(0f, 1f)] private float minReadyWeight = 0.6f;

    [Header("Heat (overheat)")]
    [Tooltip("Heat added per shot (1 = overheated). 0.12 = 9 shots in a row.")]
    [SerializeField, Range(0f, 0.5f)] private float heatPerShot = 0.12f;
    [Tooltip("Seconds after the last shot before the blaster starts to cool.")]
    [SerializeField, Range(0f, 2f)] private float coolDelay = 0.35f;
    [Tooltip("Heat lost per second while cooling normally.")]
    [SerializeField, Range(0.05f, 3f)] private float coolRate = 0.55f;
    [Tooltip("Heat lost per second while overheated. The blaster stays locked until it is fully cool (1 / this = seconds).")]
    [SerializeField, Range(0.05f, 3f)] private float overheatCoolRate = 0.5f;
    [Tooltip("Colour the energy coils shift towards as the heat builds (they pulse it while overheated).")]
    [SerializeField] private Color hotColor = new Color(1f, 0.32f, 0.08f);
    [SerializeField] private ImpactSettings overheatBurst = new ImpactSettings
    {
        color = new Color(1f, 0.45f, 0.12f), sparkCount = 18, sparkSpeed = new Vector2(1.5f, 3.5f), upwardBias = 1.5f, forwardBias = 0.2f, flashSize = 0.35f,
    };

    [Header("Energy cells (ammo)")]
    [Tooltip("Off: unlimited shots (only the heat limits firing).")]
    [SerializeField] private bool useAmmo = true;
    [SerializeField, Range(1, AmmoCap)] private int maxAmmo = AmmoCap;
    [SerializeField, Range(0, AmmoCap)] private int startAmmo = 15;
    [Tooltip("After a checkpoint respawn the blaster has at least this many cells, so a death never leaves it empty.")]
    [SerializeField, Range(0, AmmoCap)] private int respawnAmmo = 12;
    [Tooltip("An almost empty blaster slowly makes its own cells, up to this many (0 = off), so a turret that fists " +
             "can't reach can always be beaten.")]
    [SerializeField, Range(0, 10)] private int reserveCells = 3;
    [Tooltip("Seconds per cell of that emergency recharge.")]
    [SerializeField, Range(0.5f, 30f)] private float reserveSeconds = 4f;

    [Header("Projectile")]
    [SerializeField] private LaserBolt boltPrefab;
    [SerializeField, Range(5f, 300f)] private float boltSpeed = 70f;
    [Tooltip("Seconds before a bolt that hit nothing returns to the pool.")]
    [SerializeField, Range(0.1f, 10f)] private float boltLifetime = 1.6f;
    [SerializeField, Min(0f)] private float damage = 30f;
    [Tooltip("Knockback speed given to what the bolt hits (m/s).")]
    [SerializeField, Min(0f)] private float knockback = 2.5f;
    [Tooltip("Bolts created up front.")]
    [SerializeField, Range(1, 128)] private int poolSize = 24;
    [Tooltip("Most bolts kept in the pool (extra ones are destroyed when they come back).")]
    [SerializeField, Range(1, 256)] private int poolMax = 64;

    [Header("Effects (same particle look as the punch hits)")]
    [Tooltip("Additive VFX particle material (VFX_Particle), shared with PlayerAttackEffects.")]
    [SerializeField] private Material particleMaterial;
    [SerializeField, Range(0f, 10f)] private float particleGlow = 3f;
    [SerializeField, Range(0f, 3f)] private float sparkGravity = 0.8f;
    [SerializeField] private ImpactSettings impact = new ImpactSettings();
    [SerializeField] private ImpactSettings muzzleBurst = new ImpactSettings();
    [Tooltip("Camera shake when a bolt damages something (metres / seconds). 0 = off.")]
    [SerializeField, Range(0f, 0.5f)] private float hitShake = 0.04f;
    [SerializeField, Range(0f, 0.5f)] private float hitShakeTime = 0.1f;
    [SerializeField] private Light muzzleLight;
    [SerializeField, Range(0.01f, 0.3f)] private float muzzleLightTime = 0.05f;
    [Tooltip("Glowing parts of the gun that flare on each shot (their _BaseColor is brightened briefly).")]
    [SerializeField] private Renderer[] energyRenderers = Array.Empty<Renderer>();
    [SerializeField, Range(1f, 6f)] private float energyFlare = 2.5f;
    [SerializeField, Range(0.02f, 0.5f)] private float energyFlareTime = 0.12f;
    [Tooltip("Impact sound objects (pooled).")]
    [SerializeField] private PooledEffect impactSoundPrefab;
    [SerializeField, Range(1, 32)] private int impactSoundPoolSize = 8;
    [Tooltip("Degrees the forearm kicks up per shot (procedural recoil).")]
    [SerializeField, Range(0f, 20f)] private float recoilKick = 5f;
    [SerializeField, Range(1f, 40f)] private float recoilReturn = 14f;
    [SerializeField] private Transform recoilBone;

    [Header("Sound")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private SoundCue fireSound = new SoundCue();
    [Tooltip("Vent hiss when the blaster overheats.")]
    [SerializeField] private SoundCue overheatSound = new SoundCue();
    [Tooltip("Soft ready tone when an overheated blaster has cooled down.")]
    [SerializeField] private SoundCue cooledSound = new SoundCue();
    [Tooltip("Dry click when the trigger is pulled with no energy cells left.")]
    [SerializeField] private SoundCue drySound = new SoundCue { cooldown = 0.35f };

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private PlayerController player;
    private PlayerWeaponMode weaponMode;
    private ObjectPool<LaserBolt> bolts;
    private ObjectPool<PooledEffect> impactSounds;
    private Transform poolRoot;
    private ParticleSystem sparks, flashes;
    private MaterialPropertyBlock block;
    private Color[] energyBase = Array.Empty<Color>();
    private float energyTimeLeft;
    private float nextShotTime;
    private float recoil;
    private float lightTimeLeft;
    private float muzzleLightIntensity;
    private readonly RaycastHit[] aimHits = new RaycastHit[24];
    private bool fireRequestedByEvent;
    private float heat;
    private bool overheated;
    private float lastShotTime = float.NegativeInfinity;
    private int ammo;
    private float reserveClock;
    private float firePressedUntil = float.NegativeInfinity;
    private float aimNearness; // 1 / distance along the view, eased so passing trees never make the arm flick
    private CheckpointManager checkpoints;

    /// <summary>World point the gun aims at this frame.</summary>
    public Vector3 AimPoint { get; private set; }
    /// <summary>True when the aim ray is on something that can take damage.</summary>
    public bool AimOnTarget { get; private set; }
    /// <summary>Raised on every shot.</summary>
    public event Action Fired;

    /// <summary>0 = cold, 1 = overheated.</summary>
    public float Heat01 => heat;
    /// <summary>True while the blaster is locked after overheating (until it has fully cooled).</summary>
    public bool IsOverheated => overheated;
    public bool UsesAmmo => useAmmo;
    public int Ammo => ammo;
    public int MaxAmmo => maxAmmo;
    /// <summary>True when there is room for more energy cells.</summary>
    public bool CanTakeAmmo => useAmmo && ammo < maxAmmo;
    /// <summary>Raised when the blaster overheats (true) and when it has cooled again (false).</summary>
    public event Action<bool> OverheatChanged;
    /// <summary>Raised with the new cell count whenever it changes.</summary>
    public event Action<int> AmmoChanged;
    /// <summary>Raised when the trigger is pulled with no cells left.</summary>
    public event Action DryFired;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        weaponMode = GetComponent<PlayerWeaponMode>();
        if (aimCamera == null) aimCamera = Camera.main;
        if (cameraRig == null) cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        block = new MaterialPropertyBlock();
        if (muzzleLight != null) { muzzleLightIntensity = muzzleLight.intensity; muzzleLight.enabled = false; }
        energyBase = new Color[energyRenderers.Length];
        for (int i = 0; i < energyRenderers.Length; i++)
            if (energyRenderers[i] != null) energyBase[i] = energyRenderers[i].sharedMaterial.GetColor(BaseColorId);

        // Bolts, impact sounds and the shared impact particles live under one scene-root object (world space).
        poolRoot = new GameObject($"{name}_WeaponPool").transform;
        bolts = new ObjectPool<LaserBolt>(CreateBolt, b => b.gameObject.SetActive(true),
                                         b => { b.ResetForPool(); b.gameObject.SetActive(false); },
                                         b => { if (b != null) Destroy(b.gameObject); }, true, poolSize, Mathf.Max(poolSize, poolMax));
        if (impactSoundPrefab != null)
            impactSounds = new ObjectPool<PooledEffect>(CreateImpactSound, e => e.gameObject.SetActive(true),
                                                        e => { e.ResetForPool(); e.gameObject.SetActive(false); },
                                                        e => { if (e != null) Destroy(e.gameObject); }, true, impactSoundPoolSize, impactSoundPoolSize * 3);
        Prewarm(bolts, poolSize);
        if (impactSounds != null) Prewarm(impactSounds, impactSoundPoolSize);
        if (particleMaterial != null)
        {
            sparks = PlayerAttackEffects.CreateImpactParticles("Gun_Sparks", poolRoot, particleMaterial, true, 192, particleGlow, sparkGravity, block);
            flashes = PlayerAttackEffects.CreateImpactParticles("Gun_Flash", poolRoot, particleMaterial, false, 64, particleGlow, 0f, block);
        }
        maxAmmo = Mathf.Clamp(maxAmmo, 1, AmmoCap);
        ammo = Mathf.Clamp(startAmmo, 0, maxAmmo);
        checkpoints = FindAnyObjectByType<CheckpointManager>();
    }

    private void OnEnable()
    {
        if (checkpoints != null) checkpoints.Respawned += OnRespawned;
    }

    private void OnDisable()
    {
        if (checkpoints != null) checkpoints.Respawned -= OnRespawned;
    }

    /// <summary>Checkpoint respawn: a cool blaster with at least <see cref="respawnAmmo"/> cells.</summary>
    private void OnRespawned()
    {
        SetOverheated(false, silent: true);
        heat = 0f;
        if (useAmmo && ammo < respawnAmmo) SetAmmo(Mathf.Min(respawnAmmo, maxAmmo));
    }

    /// <summary>Adds energy cells up to the maximum. Returns how many were actually added (0 when full or unused).</summary>
    public int AddAmmo(int amount)
    {
        if (!useAmmo || amount <= 0) return 0;
        int before = ammo;
        SetAmmo(Mathf.Min(maxAmmo, ammo + amount));
        return ammo - before;
    }

    /// <summary>Emergency recharge: an almost empty blaster slowly gets back to a few cells.</summary>
    private void UpdateReserve(float dt)
    {
        if (!useAmmo || !weaponMode.GunAvailable || ammo >= Mathf.Min(reserveCells, maxAmmo)) { reserveClock = 0f; return; }
        if (Time.time - lastShotTime < 1f) return;
        reserveClock += dt;
        if (reserveClock < reserveSeconds) return;
        reserveClock = 0f;
        SetAmmo(ammo + 1);
    }

    private void SetAmmo(int value)
    {
        value = Mathf.Clamp(value, 0, maxAmmo);
        if (value == ammo) return;
        ammo = value;
        AmmoChanged?.Invoke(ammo);
    }

    private void SetOverheated(bool value, bool silent = false)
    {
        if (value == overheated) return;
        overheated = value;
        if (!silent && audioSource != null) (value ? overheatSound : cooledSound).Play(audioSource);
        if (value && muzzle != null) PlayerAttackEffects.EmitImpact(sparks, flashes, overheatBurst, muzzle.position, Vector3.up);
        OverheatChanged?.Invoke(value);
    }

    /// <summary>Cooling: normal cooling a moment after the last shot; while overheated, locked until fully cool.</summary>
    private void UpdateHeat(float dt)
    {
        if (overheated)
        {
            heat = Mathf.Max(0f, heat - overheatCoolRate * dt);
            if (heat <= 0f) SetOverheated(false);
        }
        else if (Time.time - lastShotTime >= coolDelay)
        {
            heat = Mathf.Max(0f, heat - coolRate * dt);
        }
    }

    private void OnDestroy()
    {
        bolts?.Clear();
        impactSounds?.Clear();
        if (poolRoot != null) Destroy(poolRoot.gameObject);
    }

    private static void Prewarm<T>(ObjectPool<T> pool, int count) where T : class
    {
        var tmp = new T[count];
        for (int i = 0; i < count; i++) tmp[i] = pool.Get();
        for (int i = 0; i < count; i++) pool.Release(tmp[i]);
    }

    private LaserBolt CreateBolt()
    {
        var b = Instantiate(boltPrefab, poolRoot);
        b.gameObject.SetActive(false);
        return b;
    }

    private PooledEffect CreateImpactSound()
    {
        var e = Instantiate(impactSoundPrefab, poolRoot);
        e.gameObject.SetActive(false);
        return e;
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || aimCamera == null) return;
        UpdateHeat(dt); // the blaster cools in either combat mode
        UpdateReserve(dt);
        UpdateFlashes(dt);

        float weight = weaponMode.GunWeight;
        if (weight <= 0f || muzzle == null) { recoil = 0f; return; }

        if (player.IsDead) return;
        FaceCamera(dt);
        UpdateAimPoint(dt);
        AimUpperBody(weight);
        ApplyRecoil(dt);

        var input = player.Input;
        // A quick tap between two shots is remembered until the blaster may fire again.
        if (input != null && input.AttackPressed) firePressedUntil = Time.time + fireInterval;
        bool wantsFire = (input != null && weaponMode.IsGunMode && (input.AttackHeld || Time.time <= firePressedUntil)) || fireRequestedByEvent;
        fireRequestedByEvent = false;
        if (wantsFire && weight >= minReadyWeight && Time.time >= nextShotTime && !overheated)
        {
            nextShotTime = Time.time + fireInterval;
            firePressedUntil = float.NegativeInfinity;
            if (useAmmo && ammo <= 0)
            {
                if (audioSource != null) drySound.Play(audioSource);
                DryFired?.Invoke();
            }
            else Fire();
        }
    }

    /// <summary>Camera-centre ray: nearest valid hit beyond the player, or a far point straight ahead.</summary>
    private void UpdateAimPoint(float dt)
    {
        var camT = aimCamera.transform;
        Vector3 origin = camT.position, forward = camT.forward;
        // Ignore anything between the camera and the player (the camera can be pulled in by walls).
        float minDistance = Mathf.Max(0.5f, Vector3.Dot(transform.position + Vector3.up * 1.2f - origin, forward));
        Transform self = transform; // the player and its children

        int count = Physics.RaycastNonAlloc(origin, forward, aimHits, maxAimDistance, hitMask, QueryTriggerInteraction.Collide);
        float nearest = float.MaxValue;
        float distance = maxAimDistance;
        bool onTarget = false;
        for (int i = 0; i < count; i++)
        {
            var h = aimHits[i];
            if (h.distance < minDistance || h.distance >= nearest) continue;
            if (h.collider.transform.IsChildOf(self)) continue;
            if (h.collider.isTrigger && h.collider.GetComponent<Hurtbox>() == null) continue;
            nearest = h.distance;
            distance = h.distance;
            onTarget = h.collider.GetComponentInParent<IDamageable>() != null;
        }
        // The camera looks past the shoulder, so its ray and the muzzle are over half a metre apart. A trunk or branch
        // right in front would be a point beside or above the muzzle, and the arm would fold up towards it. Such near
        // points move out along the view ray instead: the gun keeps pointing where the player looks, and the bolt still
        // hits the trunk if it is in the way.
        float muzzleDepth = Vector3.Dot(muzzle.position - origin, forward);
        distance = Mathf.Max(distance, muzzleDepth + (onTarget ? minTargetAim : minSceneryAim));
        float nearness = 1f / distance;
        aimNearness = onTarget || aimNearness <= 0f ? nearness : Mathf.Lerp(aimNearness, nearness, 1f - Mathf.Exp(-18f * dt));
        AimPoint = origin + forward * (1f / aimNearness);
        AimOnTarget = onTarget;
    }

    /// <summary>In Gun mode the character always faces where the camera looks (strafe-style movement).</summary>
    private void FaceCamera(float dt)
    {
        if (!weaponMode.IsGunMode) return;
        if (player.Combo != null && player.Combo.IsAttacking) return;
        var target = Quaternion.Euler(0f, aimCamera.transform.eulerAngles.y, 0f);
        transform.rotation = Quaternion.RotateTowards(Quaternion.Euler(0f, transform.eulerAngles.y, 0f), target, faceTurnSpeed * dt);
    }

    /// <summary>Turns the spine so the muzzle points at the aim point (on top of the animated pose).</summary>
    private void AimUpperBody(float weight)
    {
        if (spineBones.Length == 0) return;
        Vector3 desired = AimPoint - muzzle.position;
        if (desired.sqrMagnitude < 0.01f) return;
        Quaternion delta = Quaternion.FromToRotation(muzzle.forward, desired.normalized);
        delta.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        angle = Mathf.Clamp(angle, -maxAimTurn, maxAimTurn) * weight;
        if (Mathf.Abs(angle) < 0.01f || float.IsNaN(axis.x)) return;
        for (int i = 0; i < spineBones.Length; i++)
        {
            if (spineBones[i] == null) continue;
            float share = i < spineShares.Length ? spineShares[i] : 1f / spineBones.Length;
            spineBones[i].rotation = Quaternion.AngleAxis(angle * share, axis) * spineBones[i].rotation;
        }
    }

    private void ApplyRecoil(float dt)
    {
        if (recoilBone == null || recoil <= 0f) return;
        recoilBone.rotation = Quaternion.AngleAxis(-recoil, transform.right) * recoilBone.rotation;
        recoil = Mathf.MoveTowards(recoil, 0f, recoilReturn * recoilKick * dt);
    }

    private void Fire()
    {
        Vector3 origin = muzzle.position;
        Vector3 direction = AimPoint - origin;
        var bolt = bolts.Get();
        bolt.Launch(origin, direction, boltSpeed, boltLifetime, damage, knockback, gameObject, hitMask,
                    b => { if (b != null && b.gameObject.activeSelf) bolts.Release(b); }, OnImpact);

        PlayerAttackEffects.EmitImpact(sparks, flashes, muzzleBurst, origin, direction.normalized);
        if (muzzleLight != null) { muzzleLight.enabled = true; muzzleLight.intensity = muzzleLightIntensity; lightTimeLeft = muzzleLightTime; }
        energyTimeLeft = energyFlareTime;
        if (audioSource != null) fireSound.Play(audioSource);
        recoil = Mathf.Min(recoil + recoilKick, recoilKick * 2f);
        if (useAmmo) SetAmmo(ammo - 1);
        lastShotTime = Time.time;
        heat = Mathf.Min(1f, heat + heatPerShot);
        Fired?.Invoke();
        if (heat >= 1f) SetOverheated(true);
    }

    private void OnImpact(Vector3 point, Vector3 normal, bool damaged)
    {
        PlayerAttackEffects.EmitImpact(sparks, flashes, impact, point, normal);
        if (damaged && cameraRig != null && hitShake > 0f) cameraRig.Shake(hitShake, hitShakeTime);
        if (impactSounds == null) return;
        var e = impactSounds.Get();
        e.Play(point, normal, fx => { if (fx != null && fx.gameObject.activeSelf) impactSounds.Release(fx); });
    }

    private void UpdateFlashes(float dt)
    {
        if (muzzleLight != null && muzzleLight.enabled)
        {
            lightTimeLeft -= dt;
            if (lightTimeLeft <= 0f) muzzleLight.enabled = false;
            else muzzleLight.intensity = muzzleLightIntensity * (lightTimeLeft / muzzleLightTime);
        }
        if (energyRenderers.Length == 0) return;
        float k = energyTimeLeft > 0f ? energyTimeLeft / energyFlareTime : 0f;
        energyTimeLeft = Mathf.Max(0f, energyTimeLeft - dt);
        // Heat: the coils shift from their own colour towards hot orange, and pulse while overheated.
        float hot = Mathf.SmoothStep(0f, 1f, heat) * 0.9f;
        float pulse = overheated ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 9f)) : 1f;
        for (int i = 0; i < energyRenderers.Length; i++)
        {
            var r = energyRenderers[i];
            if (r == null) continue;
            Color baseColor = energyBase[i];
            float strength = Mathf.Max(baseColor.r, Mathf.Max(baseColor.g, baseColor.b));
            Color heated = Color.Lerp(baseColor, hotColor * strength, hot);
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, heated * (Mathf.Lerp(1f, energyFlare, k) * pulse));
            r.SetPropertyBlock(block);
        }
    }

    /// <summary>For a firing animation's event: fires on the next aim update (respecting the fire rate).</summary>
    public void FireFromAnimationEvent() => fireRequestedByEvent = true;
}
