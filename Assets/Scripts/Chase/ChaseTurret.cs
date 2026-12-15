using System;
using UnityEngine;

/// <summary>
/// A cannon turret beside the chase road (the level's turret model with this chase behaviour in place of its
/// platforming AI). It sleeps (green lamp) until the bike is within <see cref="range"/> ahead of it, locks on (amber,
/// lock tone), then fires bursts of shells (red) at where the bike will be, leading it a little, until the bike has
/// passed. The shells are <see cref="ChaseShell"/> hazards, so the rider dodges them by steering (or jumping). The
/// bike's blaster can destroy the turret (two bolts): it bursts, its lamp dies and it stops shooting.
/// Pooled and placed by the <see cref="ChaseDirector"/> (<see cref="Configure"/>).
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class ChaseTurret : MonoBehaviour
{
    private enum State { Idle, Lock, Firing, Reload, Dead }

    [Header("Model")]
    [SerializeField] private Transform yawPivot;
    [SerializeField] private Transform pitchPivot;
    [SerializeField] private Transform[] muzzles = Array.Empty<Transform>();
    [SerializeField] private Light statusLight;
    [SerializeField] private Renderer statusLamp;
    [SerializeField] private Light muzzleLight;
    [SerializeField] private Color idleColor = new Color(0.25f, 1f, 0.35f);
    [SerializeField] private Color alertColor = new Color(1f, 0.6f, 0.1f);
    [SerializeField] private Color firingColor = new Color(1f, 0.12f, 0.08f);
    [SerializeField, Range(1f, 10f)] private float lampGlow = 3f;

    [Header("Behaviour")]
    [Tooltip("Wakes when the bike is this far ahead of it or closer (m).")]
    [SerializeField, Range(10f, 120f)] private float range = 62f;
    [Tooltip("Stops once the bike is this close or past (m).")]
    [SerializeField, Range(0f, 20f)] private float minAhead = 5f;
    [SerializeField, Range(0f, 2f)] private float lockOnTime = 0.35f;
    [SerializeField, Range(1, 8)] private int shotsPerBurst = 3;
    [SerializeField, Range(0.05f, 1f)] private float timeBetweenShots = 0.3f;
    [SerializeField, Range(0f, 4f)] private float burstDelay = 1.0f;
    [SerializeField, Range(60f, 1080f)] private float turnSpeed = 300f;
    [Tooltip("Height above the road the shells are aimed at (m).")]
    [SerializeField, Range(0.2f, 2f)] private float aimHeight = 0.9f;
    [Tooltip("How much of the bike's motion a shell leads (1 = aims exactly where the bike will be).")]
    [SerializeField, Range(0f, 1.2f)] private float lead = 0.8f;
    [SerializeField, Range(5f, 80f)] private float shellSpeed = 30f;
    [SerializeField, Range(0.5f, 6f)] private float shellLifetime = 3f;
    [SerializeField] private GameObject shellPrefab;

    [Header("Effects and sound")]
    [SerializeField] private ImpactSettings muzzleFlash = new ImpactSettings();
    [SerializeField] private ImpactSettings deathBurst = new ImpactSettings();
    [SerializeField] private AudioClip[] lockClips = Array.Empty<AudioClip>();
    [SerializeField] private AudioClip[] fireClips = Array.Empty<AudioClip>();
    [SerializeField] private AudioClip[] hurtClips = Array.Empty<AudioClip>();
    [SerializeField] private AudioClip[] deathClips = Array.Empty<AudioClip>();
    [SerializeField, Range(0.2f, 3f)] private float wreckTime = 1.0f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    private EnemyHealth health;
    private ChaseTarget target;
    private BikeController bike;
    private ChaseDirector pools;
    private State state;
    private float timer;
    private int shot;
    private float deadTime;
    private Vector3 baseScale;
    private MaterialPropertyBlock block;
    private float lightLeft;

    private void Awake()
    {
        health = GetComponent<EnemyHealth>();
        target = GetComponent<ChaseTarget>();
        block = new MaterialPropertyBlock();
        baseScale = transform.localScale;
        if (muzzleLight != null) muzzleLight.enabled = false;
    }

    private void OnEnable() { health.Damaged += OnDamaged; health.Died += OnDied; }
    private void OnDisable() { health.Damaged -= OnDamaged; health.Died -= OnDied; }

    /// <summary>Places a fresh turret: full health, asleep, facing the oncoming road.</summary>
    public void Configure(BikeController targetBike, ChaseDirector pool, Vector3 position)
    {
        bike = targetBike;
        pools = pool;
        transform.SetPositionAndRotation(position, Quaternion.identity);
        transform.localScale = baseScale;
        health.ResetHealth();
        if (target != null) target.ResetTarget();
        state = State.Idle;
        timer = 0f;
        if (yawPivot != null) yawPivot.rotation = Quaternion.LookRotation(Vector3.back);
        SetLamp(idleColor);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        UpdateMuzzleLight(dt);
        if (state == State.Dead)
        {
            deadTime += dt;
            float k = Mathf.Clamp01((deadTime - wreckTime) / 0.5f);
            transform.localScale = baseScale * (1f - k);
            if (k >= 1f) gameObject.SetActive(false);
            return;
        }
        if (bike == null || bike.CurrentMode != BikeController.Mode.Riding) return;

        float ahead = transform.position.z - bike.transform.position.z;
        bool inRange = ahead <= range && ahead >= minAhead;
        if (!inRange)
        {
            if (state != State.Idle) { state = State.Idle; SetLamp(idleColor); }
            return;
        }
        Vector3 aim = Predict(muzzles.Length > 0 && muzzles[0] != null ? muzzles[0].position : transform.position + Vector3.up);
        Turn(aim, dt);

        timer += dt;
        switch (state)
        {
            case State.Idle:
                state = State.Lock; timer = 0f; SetLamp(alertColor);
                Play(lockClips, 0.8f);
                break;
            case State.Lock:
                if (timer >= lockOnTime) { state = State.Firing; timer = timeBetweenShots; shot = 0; SetLamp(firingColor); }
                break;
            case State.Firing:
                if (timer >= timeBetweenShots)
                {
                    timer = 0f;
                    FireShell(shot);
                    if (++shot >= shotsPerBurst) { state = State.Reload; SetLamp(alertColor); }
                }
                break;
            case State.Reload:
                if (timer >= burstDelay) { state = State.Firing; timer = timeBetweenShots; shot = 0; SetLamp(firingColor); }
                break;
        }
    }

    /// <summary>Where the bike will be when a shell from <paramref name="from"/> gets there (partly led).</summary>
    private Vector3 Predict(Vector3 from)
    {
        Vector3 b = bike.transform.position + Vector3.up * aimHeight;
        Vector3 v = new Vector3(bike.SteerVelocity, 0f, bike.Speed);
        // Closing speed: the shell flies towards the oncoming bike, so solve the meeting time in two passes.
        float t = Vector3.Distance(from, b) / Mathf.Max(1f, shellSpeed + bike.Speed);
        Vector3 p = b + v * (t * lead);
        t = Vector3.Distance(from, p) / Mathf.Max(1f, shellSpeed);
        return b + v * Mathf.Min(t * lead, 2.5f);
    }

    private void Turn(Vector3 aim, float dt)
    {
        if (yawPivot == null) return;
        Vector3 d = aim - yawPivot.position;
        Vector3 flat = new Vector3(d.x, 0f, d.z);
        if (flat.sqrMagnitude > 0.01f)
            yawPivot.rotation = Quaternion.RotateTowards(yawPivot.rotation, Quaternion.LookRotation(flat), turnSpeed * dt);
        if (pitchPivot != null)
        {
            float pitch = -Mathf.Atan2(d.y, flat.magnitude) * Mathf.Rad2Deg;
            pitchPivot.localRotation = Quaternion.RotateTowards(pitchPivot.localRotation, Quaternion.Euler(Mathf.Clamp(pitch, -30f, 30f), 0f, 0f), turnSpeed * dt);
        }
    }

    private void FireShell(int index)
    {
        if (pools == null || shellPrefab == null) return;
        Transform m = muzzles.Length > 0 ? muzzles[index % muzzles.Length] : null;
        Vector3 from = m != null ? m.position : transform.position + Vector3.up * 1.2f;
        Vector3 aim = Predict(from);
        var go = pools.Rent(shellPrefab);
        if (go == null || !go.TryGetComponent(out ChaseShell shell)) return;
        shell.Launch(from, (aim - from).normalized * shellSpeed, shellLifetime, s => { s.ResetForPool(); pools.Return(s.gameObject); });
        var fx = ChaseEffects.Instance;
        if (fx != null) fx.Burst(muzzleFlash, from, aim - from);
        Play(fireClips, 0.9f);
        if (muzzleLight != null) { muzzleLight.transform.position = from; muzzleLight.enabled = true; lightLeft = 0.06f; }
    }

    private void OnDamaged(DamageInfo info, float after)
    {
        if (!health.IsDead) Play(hurtClips, 0.8f);
    }

    private void OnDied()
    {
        state = State.Dead;
        deadTime = 0f;
        SetLamp(Color.black);
        var fx = ChaseEffects.Instance;
        if (fx != null) fx.Burst(deathBurst, transform.position + Vector3.up * 1f, Vector3.up);
        Play(deathClips, 1f);
    }

    private void Play(AudioClip[] clips, float volume)
    {
        var fx = ChaseEffects.Instance;
        if (fx != null) fx.Sound(clips, transform.position + Vector3.up, volume);
    }

    private void SetLamp(Color c)
    {
        if (statusLight != null) { statusLight.color = c; statusLight.enabled = c.maxColorComponent > 0.01f; }
        if (statusLamp == null) return;
        statusLamp.GetPropertyBlock(block);
        block.SetColor(BaseColorId, c * lampGlow);
        block.SetColor(EmissionId, c * lampGlow);
        statusLamp.SetPropertyBlock(block);
    }

    private void UpdateMuzzleLight(float dt)
    {
        if (muzzleLight == null || !muzzleLight.enabled) return;
        lightLeft -= dt;
        if (lightLeft <= 0f) muzzleLight.enabled = false;
    }
}
