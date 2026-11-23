using UnityEngine;

/// <summary>
/// Swooper visuals and audio only. Subscribes to <see cref="SwooperController.StateChanged"/> and
/// <see cref="SwooperController.Touchdown"/>.
/// - Animator: a serialized state name per controller state, crossfaded with CrossFadeInFixedTime. A name is
///   used only if the Animator has that state (HasState); an empty name keeps the current state. No
///   parameters or transitions are needed.
/// - Procedural fallback (applied in LateUpdate): optional wing transforms flap around local Z; the body bobs
///   while airborne, rises and shakes during the telegraph, and pitches toward the dive direction. Wings are
///   only animated procedurally when the Animator has none of the named states.
/// - Dust on touchdown, optional dive trail, sounds through <see cref="EnemySfx"/>, warning pulse through
///   <see cref="EnemyTelegraph"/>. Every reference is optional.
/// Assumes the body transform uses +Z forward and +X right (like the root).
/// </summary>
public class SwooperPresentation : MonoBehaviour
{
    [Header("References (auto-found when empty)")]
    [SerializeField] private SwooperController controller;
    [Tooltip("Animator on the model. Empty = the first Animator in children; none = procedural only.")]
    [SerializeField] private Animator animator;
    [SerializeField] private EnemyTelegraph telegraph;
    [SerializeField] private EnemySfx sfx;

    [Header("Animator states (name per controller state; empty = keep current)")]
    [Tooltip("Seconds to crossfade between animator states.")]
    [SerializeField, Range(0f, 0.5f)] private float crossfadeTime = 0.1f;
    [SerializeField] private string idleState = "Idle";
    [SerializeField] private string hoverState = "Hover";
    [SerializeField] private string telegraphState = "Telegraph";
    [SerializeField] private string swoopState = "Swoop";
    [SerializeField] private string landState = "Land";
    [SerializeField] private string restState = "Rest";
    [SerializeField] private string takeOffState = "TakeOff";
    [SerializeField] private string deadState = "Death";

    [Header("Procedural body")]
    [Tooltip("Transform that bobs, rises, shakes and pitches (the visual model, not the root). Empty = no body motion.")]
    [SerializeField] private Transform body;
    [Tooltip("Vertical bob while airborne (m).")]
    [SerializeField, Range(0f, 0.5f)] private float bobAmplitude = 0.1f;
    [SerializeField, Range(0f, 5f)] private float bobFrequency = 1.2f;
    [Tooltip("How far the body rises over the telegraph (m).")]
    [SerializeField, Range(0f, 1f)] private float telegraphRise = 0.3f;
    [Tooltip("Telegraph shake amplitude (m).")]
    [SerializeField, Range(0f, 0.3f)] private float telegraphShake = 0.05f;
    [SerializeField, Range(1f, 80f)] private float shakeFrequency = 35f;
    [Tooltip("Largest nose-down pitch when diving (degrees).")]
    [SerializeField, Range(0f, 90f)] private float maxDivePitch = 55f;
    [Tooltip("How fast pose changes (pitch, rise, bob, flap strength) blend; higher = snappier.")]
    [SerializeField, Range(1f, 30f)] private float poseBlendSpeed = 12f;

    [Header("Procedural wings (optional)")]
    [SerializeField] private Transform leftWing;
    [SerializeField] private Transform rightWing;
    [Tooltip("Flaps per second at flap scale 1.")]
    [SerializeField, Range(0f, 15f)] private float flapFrequency = 5f;
    [Tooltip("Peak wing swing around local Z (degrees).")]
    [SerializeField, Range(0f, 80f)] private float flapAngle = 35f;
    [Tooltip("Wing angle when not flapping: diving, landed or dead (degrees).")]
    [SerializeField, Range(0f, 90f)] private float restWingAngle = 15f;
    [Tooltip("Flap speed multiplier while idle.")]
    [SerializeField, Range(0f, 3f)] private float idleFlapScale = 0.6f;
    [Tooltip("Flap speed multiplier while hovering and telegraphing.")]
    [SerializeField, Range(0f, 3f)] private float hoverFlapScale = 1f;
    [Tooltip("Flap speed multiplier while taking off (a burst).")]
    [SerializeField, Range(0f, 3f)] private float takeOffFlapScale = 1.6f;

    [Header("Landing dust (optional)")]
    [Tooltip("Scene particle system played on touchdown.")]
    [SerializeField] private ParticleSystem landingDust;
    [Tooltip("Prefab spawned at the swooper's feet on touchdown.")]
    [SerializeField] private GameObject landingDustPrefab;
    [Tooltip("Seconds until the spawned dust prefab is destroyed.")]
    [SerializeField, Range(0.5f, 10f)] private float dustPrefabLifetime = 3f;

    [Header("Trail (optional)")]
    [Tooltip("Emits only while swooping.")]
    [SerializeField] private TrailRenderer swoopTrail;

    [Header("Audio (optional)")]
    [Tooltip("Screech when the player is first detected.")]
    [SerializeField] private AudioClip detectClip;
    [Tooltip("Whoosh when the dive starts. (The telegraph screech is the warning clip on EnemyTelegraph.)")]
    [SerializeField] private AudioClip swoopClip;
    [SerializeField] private AudioClip landClip;
    [SerializeField] private AudioClip takeOffClip;
    [SerializeField] private AudioClip deathClip;

    private SwooperController.State state = SwooperController.State.Idle;
    private Vector3 bodyRestPosition;
    private Quaternion bodyRestRotation, leftRestRotation, rightRestRotation;
    private float pitch, rise, bobWeight, flapWeight, flapPhase;
    private bool animatorDrivesPose;

    private void Awake()
    {
        if (controller == null) TryGetComponent(out controller);
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (telegraph == null) TryGetComponent(out telegraph);
        if (sfx == null) TryGetComponent(out sfx);
        if (body != null)
        {
            bodyRestPosition = body.localPosition;
            bodyRestRotation = body.localRotation;
        }
        if (leftWing != null) leftRestRotation = leftWing.localRotation;
        if (rightWing != null) rightRestRotation = rightWing.localRotation;
    }

    private void OnEnable()
    {
        if (controller == null) return;
        controller.StateChanged += OnStateChanged;
        controller.Touchdown += OnTouchdown;
    }

    private void OnDisable()
    {
        if (controller == null) return;
        controller.StateChanged -= OnStateChanged;
        controller.Touchdown -= OnTouchdown;
    }

    private void Start()
    {
        animatorDrivesPose = AnyAnimatorStateAvailable();
        if (swoopTrail != null) swoopTrail.emitting = false;
        if (controller == null) return;
        state = controller.CurrentState;
        PlayAnimatorState(state, true);
    }

    private void OnStateChanged(SwooperController.State previous, SwooperController.State next)
    {
        state = next;
        PlayAnimatorState(next, false);

        if (next == SwooperController.State.Telegraph)
        {
            if (telegraph != null) telegraph.Begin(controller.TelegraphDuration);
        }
        else if (previous == SwooperController.State.Telegraph && telegraph != null)
        {
            telegraph.End();
        }

        if (swoopTrail != null)
        {
            if (next == SwooperController.State.Swooping) swoopTrail.Clear();
            swoopTrail.emitting = next == SwooperController.State.Swooping;
        }

        switch (next)
        {
            case SwooperController.State.Hovering when previous == SwooperController.State.Idle: PlaySfx(detectClip); break;
            case SwooperController.State.Swooping: PlaySfx(swoopClip); break;
            case SwooperController.State.TakingOff: PlaySfx(takeOffClip); break;
            case SwooperController.State.Dead: PlaySfx(deathClip); break;
        }
    }

    private void OnTouchdown()
    {
        if (landingDust != null) landingDust.Play();
        if (landingDustPrefab != null)
        {
            GameObject dust = Instantiate(landingDustPrefab, controller.transform.position, Quaternion.identity);
            Destroy(dust, dustPrefabLifetime);
        }
        PlaySfx(landClip);
    }

    // ---- Animator ----

    private string NameFor(SwooperController.State s)
    {
        switch (s)
        {
            case SwooperController.State.Idle: return idleState;
            case SwooperController.State.Hovering: return hoverState;
            case SwooperController.State.Telegraph: return telegraphState;
            case SwooperController.State.Swooping: return swoopState;
            case SwooperController.State.Landing: return landState;
            case SwooperController.State.Resting: return restState;
            case SwooperController.State.TakingOff: return takeOffState;
            default: return deadState;
        }
    }

    private void PlayAnimatorState(SwooperController.State s, bool instant)
    {
        if (animator == null) return;
        string stateName = NameFor(s);
        if (string.IsNullOrEmpty(stateName)) return; // keep the current animation
        int hash = Animator.StringToHash(stateName);
        if (!animator.HasState(0, hash)) return;
        animator.CrossFadeInFixedTime(hash, instant ? 0f : crossfadeTime);
    }

    private bool AnyAnimatorStateAvailable()
    {
        if (animator == null) return false;
        foreach (SwooperController.State s in System.Enum.GetValues(typeof(SwooperController.State)))
        {
            string stateName = NameFor(s);
            if (!string.IsNullOrEmpty(stateName) && animator.HasState(0, Animator.StringToHash(stateName))) return true;
        }
        return false;
    }

    // ---- Procedural pose (LateUpdate so it wins over an animated body transform) ----

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        float blend = 1f - Mathf.Exp(-poseBlendSpeed * dt);
        UpdateBody(dt, blend);
        if (!animatorDrivesPose) UpdateWings(dt);
    }

    private void UpdateBody(float dt, float blend)
    {
        if (body == null || controller == null) return;
        bool airborne = state == SwooperController.State.Idle || state == SwooperController.State.Hovering
                        || state == SwooperController.State.Telegraph || state == SwooperController.State.TakingOff;
        bool telegraphing = state == SwooperController.State.Telegraph;
        float progress = controller.TelegraphProgress;

        bobWeight = Mathf.Lerp(bobWeight, airborne ? 1f : 0f, blend);
        float bob = Mathf.Sin(Time.time * Mathf.PI * 2f * bobFrequency) * bobAmplitude * bobWeight;
        rise = Mathf.Lerp(rise, telegraphing ? telegraphRise * progress : 0f, blend);

        Vector3 shake = Vector3.zero;
        if (telegraphing)
        {
            float t = Time.time * shakeFrequency;
            shake = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, 0f, Mathf.PerlinNoise(0.7f, t) - 0.5f) * (2f * telegraphShake * progress);
        }
        body.localPosition = bodyRestPosition + Vector3.up * (bob + rise) + shake;

        float targetPitch = 0f;
        if (state == SwooperController.State.Swooping)
            targetPitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(controller.SwoopDirection.y, -1f, 1f)) * Mathf.Rad2Deg, 0f, maxDivePitch);
        pitch = Mathf.Lerp(pitch, targetPitch, blend);
        body.localRotation = bodyRestRotation * Quaternion.Euler(pitch, 0f, 0f);
    }

    private void UpdateWings(float dt)
    {
        if (leftWing == null && rightWing == null) return;
        float scale;
        switch (state)
        {
            case SwooperController.State.Idle: scale = idleFlapScale; break;
            case SwooperController.State.Hovering:
            case SwooperController.State.Telegraph: scale = hoverFlapScale; break;
            case SwooperController.State.TakingOff: scale = takeOffFlapScale; break;
            default: scale = 0f; break; // diving, landed, dead: wings at rest
        }
        flapWeight = Mathf.MoveTowards(flapWeight, scale > 0f ? 1f : 0f, poseBlendSpeed * dt);
        flapPhase += Mathf.PI * 2f * flapFrequency * scale * dt;
        float angle = Mathf.Lerp(restWingAngle, Mathf.Sin(flapPhase) * flapAngle, flapWeight);
        if (leftWing != null) leftWing.localRotation = leftRestRotation * Quaternion.Euler(0f, 0f, angle);
        if (rightWing != null) rightWing.localRotation = rightRestRotation * Quaternion.Euler(0f, 0f, -angle);
    }

    private void PlaySfx(AudioClip clip)
    {
        if (sfx != null) sfx.Play(clip);
    }
}
