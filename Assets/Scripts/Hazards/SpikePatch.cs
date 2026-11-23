using UnityEngine;

/// <summary>
/// Periodic spike plate. Cycle: Idle (spikes retracted) -> Warning (tips peek, plate pulses orange through an
/// <see cref="EnemyTelegraph"/>, tick sound) -> Active (spikes snap up, trigger collider on) -> Cooldown (retract,
/// trigger collider off) -> Idle. The cycle clock is global (<c>Time.time - phaseOffset</c>), so hazards with
/// different <c>phaseOffset</c> keep a fixed rhythm; a cycle only runs when the player was in range at its start
/// (or arrived during its idle part), so every strike is preceded by a full warning.
///
/// Damage goes through the <see cref="DamageSource"/> on the trigger object. The DamageSource component stays
/// enabled; only the trigger <see cref="Collider"/> is switched, so nothing is "used up" while the plate is safe.
/// Re-enabling the collider with the player inside raises OnTriggerEnter, which hits at once.
/// </summary>
public class SpikePatch : HazardBase
{
    public enum Phase { Idle, Warning, Active, Cooldown }

    private const float MinWarning = 0.8f;
    private const float MinContactInterval = 1f;
    private const float HiddenDepth = 0.02f; // retracted tips sit this far below the plate top

    [Header("Timing (seconds)")]
    [Tooltip("Spikes retracted, plate dull.")]
    [SerializeField, Min(0.1f)] private float idleDuration = 2f;
    [Tooltip("Warning before the strike (minimum 0.8 s): tips peek, plate pulses, tick sound.")]
    [SerializeField, Min(0.8f)] private float warningDuration = 1.2f;
    [Tooltip("Spikes up and dangerous.")]
    [SerializeField, Min(0.1f)] private float activeDuration = 0.8f;
    [Tooltip("Retract time and recovery before the next idle. Always safe.")]
    [SerializeField, Min(0.1f)] private float cooldownDuration = 1f;

    [Header("Damage")]
    [SerializeField, Min(0f)] private float damage = 12f;
    [SerializeField, Min(0f)] private float knockback = 6f;
    [Tooltip("Minimum seconds between hits (kept at or above the player's I-frame time, 1 s).")]
    [SerializeField, Min(1f)] private float contactInterval = 1f;

    [Header("Motion")]
    [Tooltip("Height of the spike tips above the plate when fully up (m).")]
    [SerializeField, Min(0.1f)] private float spikeHeight = 0.7f;
    [Tooltip("Height the tips peek out during the warning (m).")]
    [SerializeField, Min(0f)] private float warningPeekHeight = 0.12f;
    [Tooltip("Seconds for the spikes to snap up.")]
    [SerializeField, Min(0.01f)] private float riseTime = 0.08f;
    [Tooltip("Seconds for the spikes to retract during the cooldown.")]
    [SerializeField, Min(0.01f)] private float retractTime = 0.35f;
    [Tooltip("Y of the plate top, relative to this object (m). Spikes extend above it.")]
    [SerializeField] private float plateTopHeight = 0.08f;

    [Header("References")]
    [Tooltip("Child holding the spike meshes. Moved up and down.")]
    [SerializeField] private Transform spikeRoot;
    [Tooltip("DamageSource on the trigger object (Contact mode). Never disabled; the collider is switched instead.")]
    [SerializeField] private DamageSource damageSource;
    [Tooltip("Trigger collider that is on only while Active.")]
    [SerializeField] private Collider triggerCollider;
    [Tooltip("Plate pulse (EnemyTelegraph). Optional; it works without EnemySfx.")]
    [SerializeField] private EnemyTelegraph telegraph;
    [SerializeField] private AudioClip warningClip;
    [SerializeField] private AudioClip activeClip;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private Phase phase = Phase.Idle;
    [SerializeField, ReadOnly] private bool armed;

    public Phase CurrentPhase => phase;
    public float IdleDuration => idleDuration;
    public float WarningDuration => warningDuration;
    public float ActiveDuration => activeDuration;
    public float CooldownDuration => cooldownDuration;
    public float ContactInterval => contactInterval;
    public float Period => idleDuration + warningDuration + activeDuration + cooldownDuration;

    private int lastCycle = int.MinValue;

    protected override void Awake()
    {
        base.Awake();
        if (damageSource != null)
        {
            damageSource.Damage = damage;
            damageSource.Knockback = knockback;
        }
        SetTrigger(false);
        SetSpikeExtension(-HiddenDepth);
    }

    private void OnDisable()
    {
        SetTrigger(false);
        if (telegraph != null) telegraph.End();
        phase = Phase.Idle;
        armed = false;
        lastCycle = int.MinValue;
    }

    private void Update()
    {
        TickRange();

        float period = Period;
        float t = Time.time - PhaseOffset;
        int cycle = Mathf.FloorToInt(t / period);
        float inCycle = t - cycle * period;

        if (cycle != lastCycle)
        {
            lastCycle = cycle;
            armed = false; // a new cycle: re-check the player below
        }
        // Only arm while the cycle is still in its idle part, so a strike never comes without a full warning.
        if (!armed && PlayerInRange && inCycle < idleDuration) armed = true;

        Phase next = Phase.Idle;
        float phaseTime = inCycle;
        if (armed)
        {
            float warnStart = idleDuration;
            float activeStart = warnStart + warningDuration;
            float coolStart = activeStart + activeDuration;
            if (inCycle < warnStart) { next = Phase.Idle; phaseTime = inCycle; }
            else if (inCycle < activeStart) { next = Phase.Warning; phaseTime = inCycle - warnStart; }
            else if (inCycle < coolStart) { next = Phase.Active; phaseTime = inCycle - activeStart; }
            else { next = Phase.Cooldown; phaseTime = inCycle - coolStart; }
        }

        if (next != phase) EnterPhase(next);
        Animate(phaseTime);
    }

    private void EnterPhase(Phase next)
    {
        Phase previous = phase;
        phase = next;

        if (previous == Phase.Warning && telegraph != null) telegraph.End();

        switch (next)
        {
            case Phase.Warning:
                if (telegraph != null) telegraph.Begin(warningDuration);
                PlaySfx(warningClip, 0.6f, 1.4f);
                break;
            case Phase.Active:
                SetTrigger(true);
                PlaySfx(activeClip, 0.9f, 1.2f);
                break;
            default:
                SetTrigger(false);
                break;
        }
    }

    private void Animate(float phaseTime)
    {
        float extension;
        switch (phase)
        {
            case Phase.Warning:
                extension = Mathf.Lerp(-HiddenDepth, warningPeekHeight, Mathf.Clamp01(phaseTime / 0.25f));
                break;
            case Phase.Active:
                extension = Mathf.Lerp(warningPeekHeight, spikeHeight, Mathf.Clamp01(phaseTime / riseTime));
                break;
            case Phase.Cooldown:
                float k = Mathf.Clamp01(phaseTime / retractTime);
                extension = Mathf.Lerp(spikeHeight, -HiddenDepth, k * k * (3f - 2f * k));
                break;
            default:
                extension = -HiddenDepth;
                break;
        }
        SetSpikeExtension(extension);
    }

    // Spike meshes have their base at y 0 and the tips at spikeHeight; extension = tip height above the plate top.
    private void SetSpikeExtension(float extension)
    {
        if (spikeRoot == null) return;
        Vector3 p = spikeRoot.localPosition;
        p.y = plateTopHeight + extension - spikeHeight;
        spikeRoot.localPosition = p;
    }

    private void SetTrigger(bool on)
    {
        if (triggerCollider != null && triggerCollider.enabled != on) triggerCollider.enabled = on;
    }

    private void OnValidate()
    {
        warningDuration = Mathf.Max(MinWarning, warningDuration);
        contactInterval = Mathf.Max(MinContactInterval, contactInterval);
        riseTime = Mathf.Min(riseTime, activeDuration);
        EditorSyncDamageSource(damageSource, damage, knockback, contactInterval);
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        Gizmos.color = new Color(1f, 0.35f, 0.1f, 0.9f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(new Vector3(0f, 0.6f, 0f), new Vector3(3f, 1.2f, 3f));
    }
}
