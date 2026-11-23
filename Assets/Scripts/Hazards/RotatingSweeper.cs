using UnityEngine;

/// <summary>
/// Low bar that rotates around a hub. The motion is its own telegraph: it spins up over <see cref="spinUpTime"/>
/// when the player comes into range and spins down when the player leaves. The bar is a trigger collider on a
/// kinematic Rigidbody moved with <c>MoveRotation</c> in FixedUpdate; its DamageSource (Contact mode) is always
/// enabled and hits the player on contact, at most once per <see cref="contactInterval"/>.
///
/// Hierarchy this script expects: this object = hub; <see cref="bar"/> = a child that carries the Rigidbody, the
/// trigger BoxCollider, the DamageSource and the bar visual (<see cref="barVisual"/>, a unit-length model that is
/// scaled to <see cref="armLength"/> and <see cref="barThickness"/>).
/// </summary>
public class RotatingSweeper : HazardBase
{
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Header("Bar")]
    [Tooltip("Length of each arm from the hub (m). The bar is twice this long.")]
    [SerializeField, Min(0.5f)] private float armLength = 4.5f;
    [Tooltip("Width and height of the bar collider and visual (m).")]
    [SerializeField, Min(0.1f)] private float barThickness = 0.5f;
    [Tooltip("Height of the bar centre above the hub's ground point (m). Low enough to jump (jump height ~1.8 m).")]
    [SerializeField, Min(0.1f)] private float barHeight = 0.45f;

    [Header("Motion")]
    [Tooltip("Rotation speed at full spin (degrees per second). The tip moves at speed * arm * pi / 180 m/s.")]
    [SerializeField, Min(1f)] private float angularSpeed = 35f;
    [Tooltip("+1 = clockwise seen from above, -1 = counter-clockwise.")]
    [SerializeField] private int direction = 1;
    [Tooltip("Seconds to reach full speed when the player enters range (and to stop when the player leaves).")]
    [SerializeField, Min(0.1f)] private float spinUpTime = 1.5f;
    [Tooltip("Bar angle when the scene starts (degrees).")]
    [SerializeField] private float startAngle = 0f;

    [Header("Damage")]
    [SerializeField, Min(0f)] private float damage = 10f;
    [SerializeField, Min(0f)] private float knockback = 8f;
    [Tooltip("Kept at or above the player's I-frame time (1 s).")]
    [SerializeField, Min(1f)] private float contactInterval = 1f;

    [Header("References")]
    [Tooltip("Rotating child with the kinematic Rigidbody, the trigger BoxCollider and the DamageSource.")]
    [SerializeField] private Transform bar;
    [Tooltip("Unit-length bar model (x from -1 to 1) under the bar; scaled to the arm length and thickness.")]
    [SerializeField] private Transform barVisual;
    [SerializeField] private BoxCollider barCollider;
    [SerializeField] private DamageSource damageSource;

    [Header("Hub pulse (optional)")]
    [Tooltip("Renderer whose emission pulses while the bar is turning.")]
    [SerializeField] private Renderer pulseRenderer;
    [SerializeField, ColorUsage(false, true)] private Color pulseColor = new Color(2.2f, 1.4f, 0.1f);
    [SerializeField, Range(0.2f, 6f)] private float pulseFrequency = 1.5f;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private float spin;
    [SerializeField, ReadOnly] private float angle;

    public float ArmLength => armLength;
    public float BarThickness => barThickness;
    public float ContactInterval => contactInterval;
    public float TipSpeed => angularSpeed * Mathf.Deg2Rad * armLength;

    private Rigidbody body;
    private MaterialPropertyBlock block;
    private float pulsePhase;

    protected override void Awake()
    {
        base.Awake();
        block = new MaterialPropertyBlock(); // never in a field initializer
        if (bar != null) bar.TryGetComponent(out body);
        if (damageSource != null)
        {
            damageSource.Damage = damage;
            damageSource.Knockback = knockback;
        }
        angle = startAngle;
        ApplyGeometry();
        if (bar != null) bar.rotation = transform.rotation * Quaternion.Euler(0f, angle, 0f);
    }

    private void Update()
    {
        TickRange();
        UpdatePulse();
    }

    private void FixedUpdate()
    {
        float target = PlayerInRange ? 1f : 0f;
        spin = Mathf.MoveTowards(spin, target, Time.fixedDeltaTime / Mathf.Max(0.01f, spinUpTime));
        if (spin <= 0f) return;

        float eased = spin * spin * (3f - 2f * spin);
        float sign = direction >= 0 ? 1f : -1f;
        angle = Mathf.Repeat(angle + sign * angularSpeed * eased * Time.fixedDeltaTime, 360f);
        ApplyAngle();
    }

    private void ApplyAngle()
    {
        if (bar == null) return;
        Quaternion world = transform.rotation * Quaternion.Euler(0f, angle, 0f);
        if (body != null) body.MoveRotation(world);
        else bar.rotation = world;
    }

    // Sizes the collider and visual from the inspector values (also called from OnValidate).
    private void ApplyGeometry()
    {
        if (barCollider != null)
        {
            barCollider.isTrigger = true;
            barCollider.size = new Vector3(armLength * 2f, barThickness, barThickness);
            barCollider.center = Vector3.zero;
        }
        if (barVisual != null) barVisual.localScale = new Vector3(armLength, barThickness, barThickness);
        if (bar != null)
        {
            Vector3 p = bar.localPosition;
            p.y = barHeight;
            bar.localPosition = p;
        }
    }

    private void UpdatePulse()
    {
        if (pulseRenderer == null || block == null) return;
        pulsePhase += pulseFrequency * Time.deltaTime;
        float wave = 0.5f + 0.5f * Mathf.Sin(pulsePhase * Mathf.PI * 2f);
        float level = Mathf.Lerp(0.35f, 1f, spin) * Mathf.Lerp(0.6f, 1.1f, wave);
        block.Clear();
        block.SetColor(EmissionColorId, pulseColor * level);
        pulseRenderer.SetPropertyBlock(block);
    }

    private void OnValidate()
    {
        contactInterval = Mathf.Max(1f, contactInterval);
        direction = direction >= 0 ? 1 : -1;
        ApplyGeometry();
        EditorSyncDamageSource(damageSource, damage, knockback, contactInterval);
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        Gizmos.color = new Color(1f, 0.8f, 0.1f, 0.9f);
        Vector3 c = transform.position + Vector3.up * barHeight;
        const int steps = 48;
        Vector3 prev = c + new Vector3(armLength, 0f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            Vector3 next = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * armLength;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}
