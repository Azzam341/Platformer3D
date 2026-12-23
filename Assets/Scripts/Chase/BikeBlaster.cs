using System;
using UnityEngine;
using UnityEngine.Pool;

/// <summary>
/// The small blaster mounted on the motorcycle's handlebar (2026-12-15). Hold the Attack input (J / left mouse button
/// / gamepad X / the touch attack button, the same action as on foot) to fire pooled <see cref="LaserBolt"/>s down the
/// road. The rider aims by steering; a light aim assist picks the nearest live <see cref="ChaseTarget"/> in a narrow
/// corridor ahead of the bike (walkers, bats, roadside turrets) and leads moving ones, otherwise the bolt flies straight
/// down the road. Same limits as the on-foot blaster: every shot adds heat, at full heat it overheats (vent hiss,
/// sparks) and stays locked until cool; there are no energy cells on the bike. Downed enemies are counted
/// (<see cref="Kills"/>) and reported (<see cref="Downed"/>). Fires only while riding, never during the story comic.
/// </summary>
[DefaultExecutionOrder(110)] // after the bike has moved this frame
public class BikeBlaster : MonoBehaviour
{
    [Header("References (found automatically if empty)")]
    [SerializeField] private BikeController bike;
    [SerializeField] private PlayerInputHandler input;
    [Tooltip("Where bolts leave the gun (the barrel tip).")]
    [SerializeField] private Transform muzzle;

    [Header("Aim assist")]
    [Tooltip("Farthest a target can be picked (m ahead of the bike).")]
    [SerializeField, Range(20f, 150f)] private float range = 85f;
    [Tooltip("Nearest a target can be picked (m ahead): closer ones are being passed.")]
    [SerializeField, Range(0f, 10f)] private float minAhead = 3f;
    [Tooltip("Half width of the aiming corridor across the road at the bike (m); it widens a little with distance.")]
    [SerializeField, Range(0.5f, 6f)] private float corridor = 2.2f;
    [SerializeField, Range(0f, 0.1f)] private float corridorGrowth = 0.025f;
    [Tooltip("How much of a moving target's motion the shot leads (0 = none, 1 = full).")]
    [SerializeField, Range(0f, 1f)] private float lead = 0.9f;
    [Tooltip("Height above the road a free shot flies at (m).")]
    [SerializeField, Range(0.2f, 3f)] private float freeShotHeight = 1.0f;
    [Tooltip("What bolts can hit (the invisible boundary layer is left out).")]
    [SerializeField] private LayerMask hitMask = ~(1 << 2);

    [Header("Firing")]
    [SerializeField, Range(0.04f, 1f)] private float fireInterval = 0.13f;
    [SerializeField, Range(20f, 400f)] private float boltSpeed = 120f;
    [SerializeField, Range(0.2f, 4f)] private float boltLifetime = 1.0f;
    [SerializeField, Min(0f)] private float damage = 20f;
    [SerializeField, Min(0f)] private float knockback = 4f;
    [SerializeField] private LaserBolt boltPrefab;
    [SerializeField, Range(1, 64)] private int poolSize = 20;
    [SerializeField, Range(1, 128)] private int poolMax = 48;

    [Header("Heat (overheat)")]
    [Tooltip("Heat per shot (1 = overheated). 0.075 = about 13 shots in a row.")]
    [SerializeField, Range(0f, 0.5f)] private float heatPerShot = 0.075f;
    [SerializeField, Range(0f, 2f)] private float coolDelay = 0.3f;
    [SerializeField, Range(0.05f, 3f)] private float coolRate = 0.7f;
    [Tooltip("Cooling while overheated; locked until fully cool (1 / this = seconds).")]
    [SerializeField, Range(0.05f, 3f)] private float overheatCoolRate = 0.6f;
    [SerializeField] private Color hotColor = new Color(1f, 0.32f, 0.08f);

    [Header("Effects (the on-foot blaster's look, copied by the builder)")]
    [SerializeField] private ImpactSettings impact = new ImpactSettings();
    [SerializeField] private ImpactSettings muzzleBurst = new ImpactSettings();
    [SerializeField] private ImpactSettings overheatBurst = new ImpactSettings();
    [SerializeField] private Light muzzleLight;
    [SerializeField, Range(0.01f, 0.3f)] private float muzzleLightTime = 0.05f;
    [Tooltip("Glowing parts of the gun: flare on each shot, shift to hot orange with heat.")]
    [SerializeField] private Renderer[] energyRenderers = Array.Empty<Renderer>();
    [SerializeField, Range(1f, 6f)] private float energyFlare = 2.5f;
    [Tooltip("Camera shake when a bolt downs an enemy.")]
    [SerializeField, Range(0f, 0.5f)] private float killShake = 0.12f;

    [Header("Sound")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private SoundCue fireSound = new SoundCue();
    [SerializeField] private SoundCue overheatSound = new SoundCue();
    [SerializeField] private SoundCue cooledSound = new SoundCue();
    [SerializeField] private AudioClip[] impactClips = Array.Empty<AudioClip>();

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private ObjectPool<LaserBolt> bolts;
    private Transform poolRoot;
    private BikeCamera chaseCamera;
    private MaterialPropertyBlock block;
    private Color[] energyBase = Array.Empty<Color>();
    private float nextShot, lastShot = float.NegativeInfinity;
    private float heat;
    private bool overheated;
    private float lightLeft, lightIntensity, flareLeft;

    public float Heat01 => heat;
    public bool IsOverheated => overheated;
    /// <summary>Enemies downed by the blaster this run.</summary>
    public int Kills { get; private set; }
    /// <summary>The target the blaster would shoot at right now (null = a free shot).</summary>
    public ChaseTarget CurrentTarget { get; private set; }

    public event Action Fired;
    public event Action<bool> OverheatChanged;
    public event Action<ChaseTarget> Downed;

    private void Awake()
    {
        if (bike == null) bike = GetComponentInParent<BikeController>();
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
        chaseCamera = FindAnyObjectByType<BikeCamera>();
        block = new MaterialPropertyBlock();
        if (muzzleLight != null) { lightIntensity = muzzleLight.intensity; muzzleLight.enabled = false; }
        energyBase = new Color[energyRenderers.Length];
        for (int i = 0; i < energyRenderers.Length; i++)
            if (energyRenderers[i] != null && energyRenderers[i].sharedMaterial != null && energyRenderers[i].sharedMaterial.HasProperty(BaseColorId))
                energyBase[i] = energyRenderers[i].sharedMaterial.GetColor(BaseColorId);

        poolRoot = new GameObject("BikeBlaster_BoltPool").transform; // scene root (shifted with the world)
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(poolRoot.gameObject, gameObject.scene);
        bolts = new ObjectPool<LaserBolt>(CreateBolt, b => b.gameObject.SetActive(true),
                                         b => { b.ResetForPool(); b.gameObject.SetActive(false); },
                                         b => { if (b != null) Destroy(b.gameObject); }, true, poolSize, Mathf.Max(poolSize, poolMax));
        if (boltPrefab != null)
        {
            var tmp = new LaserBolt[poolSize];
            for (int i = 0; i < poolSize; i++) tmp[i] = bolts.Get();
            for (int i = 0; i < poolSize; i++) bolts.Release(tmp[i]);
        }
    }

    private void OnEnable() => ChaseTarget.Defeated += OnDefeated;
    private void OnDisable() => ChaseTarget.Defeated -= OnDefeated;

    private void OnDestroy()
    {
        bolts?.Clear();
        if (poolRoot != null) Destroy(poolRoot.gameObject);
    }

    private LaserBolt CreateBolt()
    {
        var b = Instantiate(boltPrefab, poolRoot);
        b.gameObject.SetActive(false);
        return b;
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        UpdateHeat(dt);
        UpdateGlow(dt);
        if (bike == null || muzzle == null || boltPrefab == null) return;

        CurrentTarget = PickTarget();
        bool riding = bike.CurrentMode == BikeController.Mode.Riding;
        bool wantsFire = riding && input != null && input.InputEnabled && !input.IsPaused && input.AttackHeld;
        if (wantsFire && !overheated && Time.time >= nextShot)
        {
            nextShot = Time.time + fireInterval;
            Fire();
        }
    }

    /// <summary>The nearest live target in the corridor ahead of the bike.</summary>
    private ChaseTarget PickTarget()
    {
        Vector3 b = bike.transform.position;
        ChaseTarget best = null;
        float bestAhead = float.MaxValue;
        var list = ChaseTarget.All;
        for (int i = 0; i < list.Count; i++)
        {
            var t = list[i];
            if (t == null || !t.Alive) continue;
            Vector3 p = t.AimPoint;
            float ahead = p.z - b.z;
            if (ahead < minAhead || ahead > range || ahead >= bestAhead) continue;
            if (Mathf.Abs(p.x - b.x) > corridor + ahead * corridorGrowth) continue;
            best = t;
            bestAhead = ahead;
        }
        return best;
    }

    private void Fire()
    {
        Vector3 origin = muzzle.position;
        Vector3 aim;
        if (CurrentTarget != null)
        {
            // Lead the target: where it will be when the bolt (which also carries the bike's own speed) arrives.
            Vector3 p = CurrentTarget.AimPoint;
            float time = Vector3.Distance(origin, p) / Mathf.Max(1f, boltSpeed + bike.Speed);
            aim = p + CurrentTarget.Velocity * (time * lead);
        }
        else
        {
            Vector3 b = bike.transform.position;
            aim = new Vector3(b.x + bike.SteerVelocity * 0.15f, b.y + freeShotHeight, b.z + range);
        }
        Vector3 dir = aim - origin;
        if (dir.z < 0.5f) dir = Vector3.forward;
        // The bolt inherits the bike's forward speed, so it always leaves the muzzle ahead of the rider.
        Vector3 velocity = dir.normalized * boltSpeed + Vector3.forward * bike.Speed;
        var bolt = bolts.Get();
        bolt.Launch(origin, velocity, velocity.magnitude, boltLifetime, damage, knockback, gameObject, hitMask,
                    x => { if (x != null && x.gameObject.activeSelf) bolts.Release(x); }, OnImpact);

        var fx = ChaseEffects.Instance;
        if (fx != null) fx.Burst(muzzleBurst, origin, velocity);
        if (muzzleLight != null) { muzzleLight.enabled = true; muzzleLight.intensity = lightIntensity; lightLeft = muzzleLightTime; }
        flareLeft = 0.12f;
        if (audioSource != null) fireSound.Play(audioSource);
        lastShot = Time.time;
        heat = Mathf.Min(1f, heat + heatPerShot);
        Fired?.Invoke();
        if (heat >= 1f) SetOverheated(true);
    }

    private void OnImpact(Vector3 point, Vector3 normal, bool damaged)
    {
        var fx = ChaseEffects.Instance;
        if (fx == null) return;
        fx.Burst(impact, point, normal);
        fx.Sound(impactClips, point, damaged ? 0.9f : 0.55f);
    }

    private void OnDefeated(ChaseTarget target, GameObject source)
    {
        if (source != gameObject) return; // rammed by the bike or killed some other way: not a shot
        Kills++;
        if (chaseCamera != null && killShake > 0f) chaseCamera.Shake(killShake, 0.15f);
        Downed?.Invoke(target);
    }

    /// <summary>A new run: cool, no kills.</summary>
    public void ResetBlaster()
    {
        heat = 0f;
        SetOverheated(false, true);
        Kills = 0;
    }

    private void SetOverheated(bool value, bool silent = false)
    {
        if (value == overheated) return;
        overheated = value;
        if (!silent && audioSource != null) (value ? overheatSound : cooledSound).Play(audioSource);
        if (value && muzzle != null && ChaseEffects.Instance != null) ChaseEffects.Instance.Burst(overheatBurst, muzzle.position, Vector3.up);
        OverheatChanged?.Invoke(value);
    }

    private void UpdateHeat(float dt)
    {
        if (overheated)
        {
            heat = Mathf.Max(0f, heat - overheatCoolRate * dt);
            if (heat <= 0f) SetOverheated(false);
        }
        else if (Time.time - lastShot >= coolDelay) heat = Mathf.Max(0f, heat - coolRate * dt);
    }

    private void UpdateGlow(float dt)
    {
        if (muzzleLight != null && muzzleLight.enabled)
        {
            lightLeft -= dt;
            if (lightLeft <= 0f) muzzleLight.enabled = false;
            else muzzleLight.intensity = lightIntensity * (lightLeft / muzzleLightTime);
        }
        if (energyRenderers.Length == 0) return;
        float k = flareLeft > 0f ? flareLeft / 0.12f : 0f;
        flareLeft = Mathf.Max(0f, flareLeft - dt);
        float hot = Mathf.SmoothStep(0f, 1f, heat) * 0.9f;
        float pulse = overheated ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 9f)) : 1f;
        for (int i = 0; i < energyRenderers.Length; i++)
        {
            var r = energyRenderers[i];
            if (r == null) continue;
            Color c = energyBase[i];
            float strength = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, Color.Lerp(c, hotColor * strength, hot) * (Mathf.Lerp(1f, energyFlare, k) * pulse));
            r.SetPropertyBlock(block);
        }
    }
}
