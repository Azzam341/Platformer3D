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
/// </summary>
[DefaultExecutionOrder(100)] // after the Animator, the camera and the other player LateUpdates
[RequireComponent(typeof(PlayerController), typeof(PlayerWeaponMode))]
public class PlayerGun : MonoBehaviour
{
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
    [SerializeField, Range(0.03f, 2f)] private float fireInterval = 0.16f;
    [Tooltip("Shots only fire once the gun is at least this far drawn (stops shots during the switch).")]
    [SerializeField, Range(0f, 1f)] private float minReadyWeight = 0.6f;

    [Header("Projectile")]
    [SerializeField] private LaserBolt boltPrefab;
    [SerializeField, Range(5f, 300f)] private float boltSpeed = 70f;
    [Tooltip("Seconds before a bolt that hit nothing returns to the pool.")]
    [SerializeField, Range(0.1f, 10f)] private float boltLifetime = 1.6f;
    [SerializeField, Min(0f)] private float damage = 12f;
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

    /// <summary>World point the gun aims at this frame.</summary>
    public Vector3 AimPoint { get; private set; }
    /// <summary>True when the aim ray is on something that can take damage.</summary>
    public bool AimOnTarget { get; private set; }
    /// <summary>Raised on every shot.</summary>
    public event Action Fired;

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
        UpdateFlashes(dt);

        float weight = weaponMode.GunWeight;
        if (weight <= 0f || muzzle == null) { recoil = 0f; return; }

        if (player.IsDead) return;
        FaceCamera(dt);
        UpdateAimPoint();
        AimUpperBody(weight);
        ApplyRecoil(dt);

        var input = player.Input;
        bool wantsFire = (input != null && input.AttackHeld && weaponMode.IsGunMode) || fireRequestedByEvent;
        fireRequestedByEvent = false;
        if (wantsFire && weight >= minReadyWeight && Time.time >= nextShotTime)
        {
            nextShotTime = Time.time + fireInterval;
            Fire();
        }
    }

    /// <summary>Camera-centre ray: nearest valid hit beyond the player, or a far point straight ahead.</summary>
    private void UpdateAimPoint()
    {
        var camT = aimCamera.transform;
        Vector3 origin = camT.position, forward = camT.forward;
        // Ignore anything between the camera and the player (the camera can be pulled in by walls).
        float minDistance = Mathf.Max(0.5f, Vector3.Dot(transform.position + Vector3.up * 1.2f - origin, forward));
        Transform self = transform; // the player and its children

        int count = Physics.RaycastNonAlloc(origin, forward, aimHits, maxAimDistance, hitMask, QueryTriggerInteraction.Collide);
        float nearest = float.MaxValue;
        Vector3 point = origin + forward * maxAimDistance;
        bool onTarget = false;
        for (int i = 0; i < count; i++)
        {
            var h = aimHits[i];
            if (h.distance < minDistance || h.distance >= nearest) continue;
            if (h.collider.transform.IsChildOf(self)) continue;
            if (h.collider.isTrigger && h.collider.GetComponent<Hurtbox>() == null) continue;
            nearest = h.distance;
            point = h.point;
            onTarget = h.collider.GetComponentInParent<IDamageable>() != null;
        }
        // A target behind the muzzle (very close to the camera line) would make the bolt fly backwards.
        if (Vector3.Dot(point - muzzle.position, forward) < 0.25f) { point = origin + forward * maxAimDistance; onTarget = false; }
        AimPoint = point;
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
        Fired?.Invoke();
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
        for (int i = 0; i < energyRenderers.Length; i++)
        {
            var r = energyRenderers[i];
            if (r == null) continue;
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, energyBase[i] * Mathf.Lerp(1f, energyFlare, k));
            r.SetPropertyBlock(block);
        }
    }

    /// <summary>For a firing animation's event: fires on the next aim update (respecting the fire rate).</summary>
    public void FireFromAnimationEvent() => fireRequestedByEvent = true;
}
