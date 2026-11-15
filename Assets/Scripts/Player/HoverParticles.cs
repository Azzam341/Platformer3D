using UnityEngine;

/// <summary>
/// Hover visual: emits a light particle stream from beneath the feet while the state machine is in
/// <see cref="PlayerState.Hovering"/>. Emission stops the moment the state is left. On landing the
/// remaining particles are cleared so nothing lingers on the ground.
/// </summary>
public class HoverParticles : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerStateMachine stateMachine;
    [Tooltip("Particle system used for the hover effect (a child of the player, under the feet).")]
    [SerializeField] private ParticleSystem particles;

    [Header("Emission")]
    [Tooltip("Particles per second while hovering.")]
    [SerializeField, Range(1f, 200f)] private float emissionRate = 35f;
    [Tooltip("Seconds each particle lives. Short lifetimes keep the effect tight and cheap.")]
    [SerializeField, Range(0.05f, 3f)] private float lifetime = 0.45f;
    [Tooltip("Upper limit on live particles (performance guard).")]
    [SerializeField, Range(8, 500)] private int maxParticles = 60;

    [Header("Look")]
    [SerializeField, Range(0.01f, 1f)] private float sizeMin = 0.08f;
    [SerializeField, Range(0.01f, 1f)] private float sizeMax = 0.2f;
    [SerializeField] private Color startColor = new Color(0.45f, 0.9f, 1f, 0.9f);
    [SerializeField] private Color endColor = new Color(0.2f, 0.5f, 1f, 0f);
    [Tooltip("Speed particles are pushed downward/outward from the feet (m/s).")]
    [SerializeField, Range(0f, 10f)] private float emitSpeed = 1.2f;

    [Header("Placement")]
    [Tooltip("Emitter position relative to the player's root (feet).")]
    [SerializeField] private Vector3 positionOffset = new Vector3(0f, 0.05f, 0f);

    [Header("Cleanup")]
    [Tooltip("Remove remaining particles instantly when hover ends by landing.")]
    [SerializeField] private bool clearOnLanding = true;
    [Tooltip("Remove remaining particles instantly when hover ends in the air (release / time limit).")]
    [SerializeField] private bool clearOnRelease = false;

    private void Awake()
    {
        if (stateMachine == null) stateMachine = GetComponentInParent<PlayerStateMachine>();
        ApplySettings();
        if (particles != null) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void OnEnable()
    {
        if (stateMachine != null) stateMachine.StateChanged += OnStateChanged;
    }

    private void OnDisable()
    {
        if (stateMachine != null) stateMachine.StateChanged -= OnStateChanged;
        if (particles != null) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void OnStateChanged(PlayerState previous, PlayerState next)
    {
        if (particles == null) return;

        if (next == PlayerState.Hovering)
        {
            if (!particles.isEmitting) particles.Play(true);
        }
        else if (previous == PlayerState.Hovering)
        {
            bool landed = next != PlayerState.Falling && next != PlayerState.Jumping;
            bool clear = landed ? clearOnLanding : clearOnRelease;
            particles.Stop(true, clear
                ? ParticleSystemStopBehavior.StopEmittingAndClear
                : ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private void LateUpdate()
    {
        // Safety net: never keep emitting outside the hover state, even if an event was missed.
        if (particles != null && particles.isEmitting && stateMachine != null
            && stateMachine.CurrentState != PlayerState.Hovering)
            particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    private void OnValidate()
    {
        if (sizeMax < sizeMin) sizeMax = sizeMin;
        ApplySettings();
    }

    private void ApplySettings()
    {
        if (particles == null) return;

        particles.transform.localPosition = positionOffset;

        var main = particles.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = lifetime;
        main.startSpeed = emitSpeed;
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = startColor;
        main.maxParticles = maxParticles;
        main.simulationSpace = ParticleSystemSimulationSpace.World; // trail stays behind as the player drifts

        var emission = particles.emission;
        emission.rateOverTime = emissionRate;

        var colorOverLifetime = particles.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(startColor, 0f), new GradientColorKey(endColor, 1f) },
            new[] { new GradientAlphaKey(startColor.a, 0f), new GradientAlphaKey(endColor.a, 1f) });
        colorOverLifetime.color = gradient;
    }
}
