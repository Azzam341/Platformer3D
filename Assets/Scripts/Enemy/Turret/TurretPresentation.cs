using UnityEngine;

/// <summary>
/// Turret visuals and audio only: status light colour per state (green idle, amber tracking, red pulse from
/// <see cref="EnemyTelegraph"/> while telegraphing and firing, dim blue-grey cooldown), barrel recoil,
/// muzzle flash, vent puff and sounds. Subscribes to <see cref="TurretController.StateChanged"/> and
/// <see cref="TurretWeapon.Fired"/>. Every reference is optional; a missing one simply skips that effect.
/// </summary>
public class TurretPresentation : MonoBehaviour
{
    [Header("References (auto-found on this object when empty)")]
    [SerializeField] private TurretController controller;
    [SerializeField] private TurretWeapon weapon;
    [SerializeField] private EnemyTelegraph telegraph;
    [SerializeField] private EnemySfx sfx;

    [Header("Status light")]
    [Tooltip("The status light. If the EnemyTelegraph pulses this same light it takes over while telegraphing.")]
    [SerializeField] private Light statusLight;
    [SerializeField] private Color idleColor = new Color(0.2f, 1f, 0.3f);
    [SerializeField] private Color trackingColor = new Color(1f, 0.7f, 0.1f);
    [Tooltip("Used for the telegraph and firing states only when no EnemyTelegraph drives the light.")]
    [SerializeField] private Color alertColor = new Color(1f, 0.1f, 0.05f);
    [SerializeField] private Color cooldownColor = new Color(0.35f, 0.45f, 0.6f);
    [SerializeField, Min(0f)] private float activeIntensity = 2.5f;
    [Tooltip("Dim intensity during the cooldown.")]
    [SerializeField, Min(0f)] private float cooldownIntensity = 0.8f;
    [Tooltip("How fast the light blends to a new state's colour and intensity (higher = faster).")]
    [SerializeField, Range(1f, 30f)] private float lightBlendSpeed = 10f;

    [Header("Recoil")]
    [Tooltip("The gun/barrel mesh that kicks back along its local -Z on each shot.")]
    [SerializeField] private Transform barrel;
    [Tooltip("Metres the barrel kicks back.")]
    [SerializeField, Range(0f, 0.6f)] private float recoilDistance = 0.18f;
    [Tooltip("Seconds for the barrel to spring back to rest.")]
    [SerializeField, Range(0.02f, 1f)] private float recoilRecoverTime = 0.12f;

    [Header("Particles (optional)")]
    [SerializeField] private ParticleSystem muzzleFlash;
    [Tooltip("Steam/vent puff played when the cooldown starts.")]
    [SerializeField] private ParticleSystem ventParticles;

    [Header("Audio (optional)")]
    [SerializeField] private AudioClip detectClip;
    [Tooltip("Only used when there is no EnemyTelegraph; otherwise set the charge sound on the EnemyTelegraph.")]
    [SerializeField] private AudioClip chargeClip;
    [SerializeField] private AudioClip shotClip;
    [Tooltip("Played when the cooldown starts (vent / power-down).")]
    [SerializeField] private AudioClip cooldownClip;

    private TurretController.State state = TurretController.State.Idle;
    private Color targetColor;
    private float targetIntensity;
    private Vector3 barrelRest;
    private float recoil, recoilVelocity;

    private void Awake()
    {
        if (controller == null) TryGetComponent(out controller);
        if (weapon == null) TryGetComponent(out weapon);
        if (telegraph == null) TryGetComponent(out telegraph);
        if (sfx == null) TryGetComponent(out sfx);
        if (barrel != null) barrelRest = barrel.localPosition;
    }

    private void OnEnable()
    {
        if (controller != null) controller.StateChanged += OnStateChanged;
        if (weapon != null) weapon.Fired += OnFired;
    }

    private void OnDisable()
    {
        if (controller != null) controller.StateChanged -= OnStateChanged;
        if (weapon != null) weapon.Fired -= OnFired;
    }

    private void Start()
    {
        if (controller != null) state = controller.CurrentState;
        ChooseLightTarget();
        if (statusLight != null)
        {
            statusLight.color = targetColor; // start in the right colour without a blend
            statusLight.intensity = targetIntensity;
        }
    }

    private void OnStateChanged(TurretController.State previous, TurretController.State next)
    {
        state = next;
        ChooseLightTarget();

        if (previous == TurretController.State.Idle && next == TurretController.State.Tracking) PlaySfx(detectClip);

        if (next == TurretController.State.Telegraph)
        {
            if (telegraph != null) telegraph.Begin(controller.TelegraphDuration);
            else PlaySfx(chargeClip);
        }
        else if (next != TurretController.State.Firing && telegraph != null)
        {
            telegraph.End();
        }

        if (next == TurretController.State.Cooldown)
        {
            if (ventParticles != null) ventParticles.Play();
            PlaySfx(cooldownClip);
        }
    }

    private void OnFired(Vector3 position, Vector3 direction)
    {
        recoil = recoilDistance;
        recoilVelocity = 0f;
        if (muzzleFlash != null) muzzleFlash.Play();
        PlaySfx(shotClip);
    }

    private void Update()
    {
        UpdateLight(Time.deltaTime);
        UpdateRecoil(Time.deltaTime);
    }

    private void UpdateLight(float dt)
    {
        if (statusLight == null) return;
        bool telegraphOwnsLight = telegraph != null && telegraph.DrivesLight && telegraph.IsActive;
        if (telegraphOwnsLight) return;
        float blend = 1f - Mathf.Exp(-lightBlendSpeed * dt);
        statusLight.color = Color.Lerp(statusLight.color, targetColor, blend);
        statusLight.intensity = Mathf.Lerp(statusLight.intensity, targetIntensity, blend);
    }

    private void UpdateRecoil(float dt)
    {
        if (barrel == null) return;
        recoil = Mathf.SmoothDamp(recoil, 0f, ref recoilVelocity, recoilRecoverTime, Mathf.Infinity, dt);
        barrel.localPosition = barrelRest + Vector3.back * recoil; // local -Z
    }

    private void ChooseLightTarget()
    {
        switch (state)
        {
            case TurretController.State.Idle: targetColor = idleColor; targetIntensity = activeIntensity; break;
            case TurretController.State.Tracking: targetColor = trackingColor; targetIntensity = activeIntensity; break;
            case TurretController.State.Telegraph:
            case TurretController.State.Firing: targetColor = alertColor; targetIntensity = activeIntensity; break;
            case TurretController.State.Cooldown: targetColor = cooldownColor; targetIntensity = cooldownIntensity; break;
            default: targetColor = cooldownColor; targetIntensity = 0f; break; // Dead: light out
        }
    }

    private void PlaySfx(AudioClip clip)
    {
        if (sfx != null) sfx.Play(clip);
    }
}
