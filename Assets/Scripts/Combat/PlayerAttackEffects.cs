using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Look of a bone-following motion trail. Shared by attack trails and the hover trails.</summary>
[Serializable]
public class TrailStyle
{
    public bool enabled = true;
    [Tooltip("Animated bone the trail follows (e.g. mixamorig:LeftHand).")]
    public Transform bone;
    [Tooltip("Offset from the bone in metres, in the bone's orientation.")]
    public Vector3 offset;
    [Tooltip("How long each trail segment lingers, in seconds.")]
    [Range(0.02f, 1f)] public float duration = 0.18f;
    [Tooltip("Trail width at the limb, in metres.")]
    [Range(0.005f, 1f)] public float width = 0.12f;
    [Tooltip("Width along the trail (0 = at the limb, 1 = tail).")]
    public AnimationCurve widthOverLength = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
    [Tooltip("Colour along the trail (0 = at the limb, 1 = tail). Alpha fades it out.")]
    public Gradient color = PlayerAttackEffects.FadeGradient(Color.white, new Color(0.4f, 0.85f, 1f));
    [Tooltip("Brightness multiplier (HDR; values > 1 bloom).")]
    [Range(0f, 10f)] public float glow = 3f;

    /// <summary>World position the trail head should be at this frame.</summary>
    public Vector3 HeadPosition => bone.position + bone.rotation * offset;
}

/// <summary>Motion trail that follows an animated bone during part of an attack.</summary>
[Serializable]
public class AttackTrailSettings : TrailStyle
{
    [Tooltip("Normalized attack time when the trail starts emitting.")]
    [Range(0f, 1f)] public float emitStart = 0.3f;
    [Tooltip("Normalized attack time when the trail stops emitting (it then fades out over Duration).")]
    [Range(0f, 1f)] public float emitEnd = 0.6f;
}

/// <summary>Game-feel response when an attack connects: a brief freeze and a camera shake.</summary>
[Serializable]
public class HitFeelSettings
{
    [Tooltip("Real-time seconds the game freezes when the hit lands (hitstop). 0 = off.")]
    [Range(0f, 0.3f)] public float hitStop = 0.06f;
    [Tooltip("Time scale during the hitstop (0 = full freeze, small values = heavy slow-mo).")]
    [Range(0f, 1f)] public float hitStopTimeScale = 0f;
    [Tooltip("Camera shake strength in metres. 0 = off.")]
    [Range(0f, 1f)] public float shakeAmplitude = 0.12f;
    [Tooltip("Camera shake length in seconds (unscaled, so it plays through the hitstop).")]
    [Range(0f, 1f)] public float shakeDuration = 0.18f;
}

/// <summary>Particle burst played where an attack connects.</summary>
[Serializable]
public class ImpactSettings
{
    public bool enabled = true;
    public Color color = new Color(0.5f, 0.9f, 1f);
    [Tooltip("Scales spark/ring counts and flash size.")]
    [Range(0f, 3f)] public float intensity = 1f;

    [Header("Sparks")]
    [Range(0, 64)] public int sparkCount = 8;
    [Tooltip("Spark speed range (m/s).")]
    public Vector2 sparkSpeed = new Vector2(2f, 4f);
    public Vector2 sparkSize = new Vector2(0.03f, 0.06f);
    public Vector2 sparkLifetime = new Vector2(0.15f, 0.3f);
    [Tooltip("0 = sparks fly in every direction, 1 = all along the attack direction.")]
    [Range(0f, 1f)] public float forwardBias = 0.5f;
    [Tooltip("Extra upward speed added to every spark (m/s).")]
    [Range(0f, 15f)] public float upwardBias = 0f;

    [Header("Ring (horizontal shock)")]
    [Range(0, 48)] public int ringCount = 0;
    [Range(0f, 15f)] public float ringSpeed = 4f;

    [Header("Flash")]
    [Range(0f, 3f)] public float flashSize = 0.5f;
    [Range(0.02f, 0.5f)] public float flashLifetime = 0.08f;
}

/// <summary>
/// Visual feedback for <see cref="PlayerMeleeCombo"/>: bone-following motion trails and impact bursts.
/// Purely cosmetic — it only reads the combo's state and listens to <see cref="PlayerMeleeCombo.HitLanded"/>;
/// damage detection never depends on it. Hit volumes are tuned on <see cref="PlayerMeleeCombo"/> and shown
/// as Scene-view gizmos when the Player is selected. Element i of <see cref="attacks"/> styles combo attack i.
/// </summary>
[DisallowMultipleComponent]
public class PlayerAttackEffects : MonoBehaviour
{
    [Serializable]
    public class AttackVfx
    {
        public string name = "Attack";
        public AttackTrailSettings trail = new AttackTrailSettings();
        public ImpactSettings impact = new ImpactSettings();
        public HitFeelSettings feel = new HitFeelSettings();
    }

    [SerializeField] private PlayerMeleeCombo combo;
    [Tooltip("Camera shaken when a hit lands. Found automatically if empty.")]
    [SerializeField] private ThirdPersonCamera cameraRig;
    [Tooltip("One entry per combo attack, in combo order.")]
    [SerializeField] private AttackVfx[] attacks = Array.Empty<AttackVfx>();

    [Header("Materials (Platformer/VFX Additive)")]
    [SerializeField] private Material trailMaterial;
    [SerializeField] private Material particleMaterial;

    [Header("Impact Particles")]
    [Tooltip("Brightness multiplier for impact particles (HDR; values > 1 bloom).")]
    [SerializeField, Range(0f, 10f)] private float particleGlow = 3f;
    [SerializeField, Range(0f, 3f)] private float sparkGravity = 0.8f;
    [SerializeField, Range(16, 512)] private int maxParticles = 128;

    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private Transform vfxRoot;
    private TrailRenderer[] trails = Array.Empty<TrailRenderer>();
    private float[] trailLastEmit = Array.Empty<float>();
    private ParticleSystem sparks;
    private ParticleSystem flashes;
    private MaterialPropertyBlock block;

    public static Gradient FadeGradient(Color head, Color tail)
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(head, 0f), new GradientColorKey(tail, 0.35f), new GradientColorKey(tail, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    private void Awake()
    {
        if (combo == null) combo = GetComponent<PlayerMeleeCombo>();
        if (cameraRig == null) cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        block = new MaterialPropertyBlock();

        // Effects live in their own unscaled root so bone scale (the rig is scaled ×28) never affects them.
        vfxRoot = new GameObject($"{name}_AttackVFX").transform;

        trails = new TrailRenderer[attacks.Length];
        trailLastEmit = new float[attacks.Length];
        for (int i = 0; i < attacks.Length; i++)
        {
            AttackTrailSettings t = attacks[i].trail;
            trails[i] = t.enabled && t.bone != null
                ? CreateTrail($"Trail_{attacks[i].name}", vfxRoot, trailMaterial, t, block)
                : null;
        }

        sparks = CreateParticles("Sparks", stretched: true);
        flashes = CreateParticles("Flash", stretched: false);
    }

    private void OnEnable()
    {
        if (combo != null) combo.HitLanded += OnHitLanded;
    }

    private void OnDisable()
    {
        if (combo != null) combo.HitLanded -= OnHitLanded;
        foreach (var t in trails)
        {
            if (t == null) continue;
            t.emitting = false;
            t.Clear();
        }
        if (sparks != null) sparks.Clear();
        if (flashes != null) flashes.Clear();
    }

    private void OnDestroy()
    {
        if (vfxRoot != null) Destroy(vfxRoot.gameObject);
    }

    // LateUpdate: after the Animator has posed the bones and after the combo ticked in Update.
    private void LateUpdate()
    {
        if (combo == null) return;
        int current = combo.IsAttacking ? combo.CurrentAttackIndex : -1;
        UpdateTrails(current, combo.AttackNormalizedTime);
    }

    private void UpdateTrails(int current, float n)
    {
        for (int i = 0; i < trails.Length; i++)
        {
            TrailRenderer trail = trails[i];
            if (trail == null) continue;
            AttackTrailSettings s = attacks[i].trail;

            trail.transform.position = s.HeadPosition;

            bool emit = s.enabled && i == current && n >= s.emitStart && n <= s.emitEnd;
            if (emit && !trail.emitting)
            {
                ApplyTrailStyle(trail, s, block); // picks up Inspector tweaks made in Play mode
                trail.Clear();                // a new swing never connects to the previous one
            }
            trail.emitting = emit;

            // Trails only expire points while they are rendered; clear explicitly once the fade time
            // has passed so nothing can linger (e.g. when the view wasn't drawn).
            if (emit) trailLastEmit[i] = Time.time;
            else if (trail.positionCount > 0 && Time.time > trailLastEmit[i] + s.duration + 0.05f) trail.Clear();
        }
    }

    private void OnHitLanded(int index, IDamageable target, DamageInfo info)
    {
        if (index < 0 || index >= attacks.Length) return;

        HitFeelSettings feel = attacks[index].feel;
        if (feel != null)
        {
            if (feel.hitStop > 0f) HitStop.Play(feel.hitStop, feel.hitStopTimeScale);
            if (cameraRig != null && feel.shakeAmplitude > 0f)
                cameraRig.Shake(feel.shakeAmplitude, feel.shakeDuration);
        }

        EmitImpact(sparks, flashes, attacks[index].impact, info.Point, combo.transform.forward);
    }

    /// <summary>
    /// Emits one impact burst (sparks, optional horizontal ring, flash) into the given particle systems. Shared by the
    /// melee hits and the blaster (<see cref="PlayerGun"/>), so both have the same look.
    /// </summary>
    public static void EmitImpact(ParticleSystem sparks, ParticleSystem flashes, ImpactSettings s, Vector3 p, Vector3 forward)
    {
        if (s == null || !s.enabled || sparks == null) return;
        int sparkCount = Mathf.RoundToInt(s.sparkCount * s.intensity);
        for (int k = 0; k < sparkCount; k++)
        {
            Vector3 dir = Vector3.Slerp(UnityEngine.Random.onUnitSphere, forward, s.forwardBias).normalized;
            Emit(sparks, p,
                dir * UnityEngine.Random.Range(s.sparkSpeed.x, s.sparkSpeed.y) + Vector3.up * s.upwardBias,
                UnityEngine.Random.Range(s.sparkSize.x, s.sparkSize.y),
                UnityEngine.Random.Range(s.sparkLifetime.x, s.sparkLifetime.y), s.color);
        }

        int ringCount = Mathf.RoundToInt(s.ringCount * s.intensity);
        float offset = UnityEngine.Random.value * Mathf.PI * 2f;
        for (int k = 0; k < ringCount; k++)
        {
            float a = offset + k * Mathf.PI * 2f / ringCount;
            Emit(sparks, p, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * s.ringSpeed,
                s.sparkSize.y, s.sparkLifetime.y, s.color);
        }

        if (s.flashSize > 0f && flashes != null)
            Emit(flashes, p, Vector3.zero, s.flashSize * s.intensity, s.flashLifetime, s.color);
    }

    private static void Emit(ParticleSystem ps, Vector3 position, Vector3 velocity, float size, float lifetime, Color color)
    {
        var ep = new ParticleSystem.EmitParams
        {
            position = position,
            velocity = velocity,
            startSize = size,
            startLifetime = lifetime,
            startColor = color,
        };
        ps.Emit(ep, 1);
    }

    // ---- construction --------------------------------------------------------------------------

    /// <summary>Creates a non-emitting, View-aligned trail styled by <paramref name="style"/>.</summary>
    public static TrailRenderer CreateTrail(string label, Transform parent, Material material, TrailStyle style,
                                            MaterialPropertyBlock block)
    {
        var go = new GameObject(label);
        go.transform.SetParent(parent, false);
        if (style.bone != null) go.transform.position = style.HeadPosition;

        var trail = go.AddComponent<TrailRenderer>();
        trail.emitting = false;
        trail.autodestruct = false;
        trail.minVertexDistance = 0.02f;
        trail.numCapVertices = 2;
        trail.numCornerVertices = 2;
        trail.alignment = LineAlignment.View;
        trail.textureMode = LineTextureMode.Stretch;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.lightProbeUsage = LightProbeUsage.Off;
        trail.sharedMaterial = material;
        ApplyTrailStyle(trail, style, block);
        return trail;
    }

    /// <summary>Applies width, colour, lifetime and glow from <paramref name="style"/> to <paramref name="trail"/>.</summary>
    public static void ApplyTrailStyle(TrailRenderer trail, TrailStyle style, MaterialPropertyBlock block)
    {
        trail.time = style.duration;
        trail.widthMultiplier = style.width;
        trail.widthCurve = style.widthOverLength;
        trail.colorGradient = style.color;
        trail.GetPropertyBlock(block);
        block.SetColor(ColorId, new Color(style.glow, style.glow, style.glow, 1f));
        trail.SetPropertyBlock(block);
    }

    private ParticleSystem CreateParticles(string label, bool stretched) =>
        CreateImpactParticles($"Impact_{label}", vfxRoot, particleMaterial, stretched, maxParticles, particleGlow, sparkGravity, block);

    /// <summary>
    /// A world-space particle system that only shows particles given to it through <see cref="EmitImpact"/>
    /// (stretched sparks or billboard flashes), with the additive VFX material at the given glow.
    /// </summary>
    public static ParticleSystem CreateImpactParticles(string label, Transform parent, Material material, bool stretched,
                                                       int maxParticles, float glow, float sparkGravity, MaterialPropertyBlock block)
    {
        var go = new GameObject(label);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = maxParticles;
        main.startSpeed = 0f;
        main.gravityModifier = stretched ? sparkGravity : 0f;

        var emission = ps.emission;
        emission.enabled = false; // particles are only spawned through Emit() on a hit
        var shape = ps.shape;
        shape.enabled = false;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, stretched
            ? AnimationCurve.Linear(0f, 1f, 1f, 0f)
            : new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 1.3f)));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(stretched ? 0.8f : 0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = fade;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        if (stretched)
        {
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            r.lengthScale = 2f;
        }
        else r.renderMode = ParticleSystemRenderMode.Billboard;

        r.GetPropertyBlock(block);
        block.SetColor(ColorId, new Color(glow, glow, glow, 1f));
        r.SetPropertyBlock(block);

        ps.Play(); // keeps simulating Emit()ted particles; emits nothing on its own
        return ps;
    }

    private void OnValidate()
    {
        if (attacks == null) return;
        foreach (var a in attacks)
            if (a != null && a.trail != null && a.trail.emitEnd < a.trail.emitStart) a.trail.emitEnd = a.trail.emitStart;
    }
}
