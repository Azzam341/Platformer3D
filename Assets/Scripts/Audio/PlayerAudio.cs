using UnityEngine;

/// <summary>
/// Player sound effects, driven only by events and state the player already exposes (no input polling):
/// jump (state change), landing (soft or hard by impact speed), hover loop (fades in and out with the Hovering
/// state), combo swings (AttackStarted) and impacts (HitLanded, heavier per combo step), damage and death.
/// One-shots share <see cref="sfxSource"/>; the hover loop has its own <see cref="loopSource"/>.
/// Pause needs nothing here: AudioListener.pause (set by GameStateManager) pauses every AudioSource.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerAudio : MonoBehaviour
{
    [Header("Sources")]
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioSource loopSource;

    [Header("Movement")]
    [SerializeField] private SoundCue jump = new SoundCue();
    [SerializeField] private SoundCue landSoft = new SoundCue();
    [SerializeField] private SoundCue landHard = new SoundCue();
    [Tooltip("Downward speed (m/s) at touchdown below which no landing sound plays (small drops, hover landings).")]
    [SerializeField, Range(0f, 20f)] private float minLandingSpeed = 2.5f;
    [Tooltip("Downward speed (m/s) at touchdown from which the hard landing plays.")]
    [SerializeField, Range(1f, 40f)] private float hardLandingSpeed = 13f;

    [Header("Hover")]
    [SerializeField] private AudioClip hoverLoop;
    [SerializeField, Range(0f, 1f)] private float hoverVolume = 0.35f;
    [Tooltip("Seconds to fade the hover loop in and out.")]
    [SerializeField, Range(0.01f, 1f)] private float hoverFade = 0.15f;

    [Header("Combat (one entry per combo attack, in order)")]
    [SerializeField] private SoundCue[] swings = new SoundCue[0];
    [Tooltip("Impact per combo attack; later entries should be heavier. The last entry is reused for extra attacks.")]
    [SerializeField] private SoundCue[] impacts = new SoundCue[0];

    [Header("Damage")]
    [SerializeField] private SoundCue damage = new SoundCue();
    [SerializeField] private SoundCue death = new SoundCue();

    private PlayerController controller;
    private float lowestVerticalSpeed;
    private bool wasAirborne;

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
        if (loopSource != null)
        {
            loopSource.clip = hoverLoop;
            loopSource.loop = true;
            loopSource.playOnAwake = false;
            loopSource.volume = 0f;
        }
    }

    private void OnEnable()
    {
        // Components are fetched by PlayerController.Awake, which runs before this OnEnable only if it is
        // earlier on the object; fetch them directly to be order-independent.
        var state = GetComponent<PlayerStateMachine>();
        var combo = GetComponent<PlayerMeleeCombo>();
        var health = GetComponent<PlayerHealth>();
        if (state != null) state.StateChanged += OnStateChanged;
        if (combo != null)
        {
            combo.AttackStarted += OnAttackStarted;
            combo.HitLanded += OnHitLanded;
        }
        if (health != null)
        {
            health.Damaged += OnDamaged;
            health.Died += OnDied;
        }
    }

    private void OnDisable()
    {
        var state = GetComponent<PlayerStateMachine>();
        var combo = GetComponent<PlayerMeleeCombo>();
        var health = GetComponent<PlayerHealth>();
        if (state != null) state.StateChanged -= OnStateChanged;
        if (combo != null)
        {
            combo.AttackStarted -= OnAttackStarted;
            combo.HitLanded -= OnHitLanded;
        }
        if (health != null)
        {
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
        }
        if (loopSource != null) loopSource.Stop();
    }

    private void Update()
    {
        // Track the fastest fall since leaving the ground; the landing sound is chosen from it.
        bool airborne = controller.StateMachine != null && controller.StateMachine.IsAirborne;
        if (airborne)
        {
            if (!wasAirborne) lowestVerticalSpeed = 0f;
            lowestVerticalSpeed = Mathf.Min(lowestVerticalSpeed, controller.Jump.VerticalVelocity);
        }
        wasAirborne = airborne;

        UpdateHoverLoop();
    }

    private void UpdateHoverLoop()
    {
        if (loopSource == null || hoverLoop == null) return;
        bool hovering = controller.StateMachine != null && controller.StateMachine.CurrentState == PlayerState.Hovering;
        float target = hovering ? hoverVolume : 0f;
        loopSource.volume = Mathf.MoveTowards(loopSource.volume, target, hoverVolume / hoverFade * Time.deltaTime);
        if (target > 0f && !loopSource.isPlaying) loopSource.Play();
        else if (target <= 0f && loopSource.volume <= 0.001f && loopSource.isPlaying) loopSource.Stop();
    }

    private void OnStateChanged(PlayerState previous, PlayerState next)
    {
        if (next == PlayerState.Jumping)
        {
            jump.Play(sfxSource);
            return;
        }
        bool wasInAir = previous == PlayerState.Jumping || previous == PlayerState.Falling || previous == PlayerState.Hovering;
        bool grounded = next == PlayerState.Idle || next == PlayerState.Walking || next == PlayerState.Sprinting || next == PlayerState.Landing;
        if (wasInAir && grounded)
        {
            float impact = -lowestVerticalSpeed;
            if (impact >= hardLandingSpeed) landHard.Play(sfxSource);
            else if (impact >= minLandingSpeed) landSoft.Play(sfxSource, Mathf.InverseLerp(minLandingSpeed, hardLandingSpeed, impact) * 0.6f + 0.4f);
            lowestVerticalSpeed = 0f;
        }
    }

    private void OnAttackStarted(int index)
    {
        if (swings.Length > 0) swings[Mathf.Min(index, swings.Length - 1)].Play(sfxSource);
    }

    private void OnHitLanded(int index, IDamageable target, DamageInfo info)
    {
        if (impacts.Length > 0) impacts[Mathf.Min(index, impacts.Length - 1)].Play(sfxSource);
    }

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        if (healthAfter > 0f) damage.Play(sfxSource); // the lethal hit plays the death sound instead
    }

    private void OnDied() => death.Play(sfxSource);
}
