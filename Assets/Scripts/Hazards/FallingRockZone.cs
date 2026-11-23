using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Falling-rock zone. Inside <see cref="zoneRadius"/> it repeatedly picks a random point (seeded RNG, at least
/// <see cref="minPointSpacing"/> from the previous one), marks it on the ground with a red ring that fills up for
/// <see cref="warningDuration"/>, then drops a boulder that lands after <see cref="fallDuration"/>. On impact one
/// <see cref="Physics.OverlapSphere"/> finds everything inside <see cref="impactRadius"/> and each collider goes
/// through <see cref="DamageSource.DealDamage(Component)"/> (EventOnly mode, Player tag only; the player's I-frames
/// decide whether it lands). The point is never aimed at the player; it is always marked before it falls.
///
/// Cycle: Idle (random <see cref="idleMin"/>..<see cref="idleMax"/>, only counts down while the player is in
/// range) -> Warning -> Fall -> Rubble -> Cooldown -> Idle. A strike that has started is always finished.
/// </summary>
public class FallingRockZone : HazardBase
{
    public enum Phase { Idle, Warning, Fall, Rubble, Cooldown }

    private const float MinWarning = 1f;
    private const float MarkerLift = 0.1f;
    private const float RaycastStartHeight = 30f;
    private const float DustLifetime = 3f;
    private const int GroundHitBuffer = 8;

    [Header("Zone")]
    [Tooltip("Radius (m) inside which strike points are picked.")]
    [SerializeField, Min(1f)] private float zoneRadius = 5.5f;
    [Tooltip("Radius (m) of the ground marker and of the impact.")]
    [SerializeField, Min(0.3f)] private float impactRadius = 1.8f;
    [Tooltip("Minimum distance (m) between consecutive strike points.")]
    [SerializeField, Min(0f)] private float minPointSpacing = 3f;
    [Tooltip("RNG seed for strike points and idle times. 0 = random every run.")]
    [SerializeField] private int seed = 0;

    [Header("Timing (seconds)")]
    [SerializeField, Min(0.1f)] private float idleMin = 2.5f;
    [SerializeField, Min(0.1f)] private float idleMax = 4f;
    [Tooltip("Marker time before the rock falls (minimum 1 s).")]
    [SerializeField, Min(1f)] private float warningDuration = 1.5f;
    [SerializeField, Min(0.05f)] private float fallDuration = 0.35f;
    [Tooltip("Time the boulder lies (and sinks) after the impact. Harmless.")]
    [SerializeField, Min(0.1f)] private float rubbleDuration = 0.6f;
    [SerializeField, Min(0f)] private float cooldownDuration = 1f;

    [Header("Damage")]
    [SerializeField, Min(0f)] private float damage = 18f;
    [SerializeField, Min(0f)] private float knockback = 8f;
    [Tooltip("Kept at or above the player's I-frame time (1 s).")]
    [SerializeField, Min(1f)] private float contactInterval = 1f;
    [Tooltip("Layers the impact sphere looks at. The DamageSource still filters to the Player tag.")]
    [SerializeField] private LayerMask targetLayers = ~0;

    [Header("Boulder")]
    [Tooltip("Height above the ground (m) the boulder falls from.")]
    [SerializeField, Min(1f)] private float dropHeight = 12f;
    [Tooltip("Layers used to find the ground under a strike point (the terrain is preferred).")]
    [SerializeField] private LayerMask groundMask = ~0;

    [Header("References")]
    [Tooltip("DamageSource in EventOnly mode. Its owner should be the boulder so knockback points away from the impact.")]
    [SerializeField] private DamageSource damageSource;
    [Tooltip("Parent of the ground marker (ring + fill). Placed on the ground at the strike point.")]
    [SerializeField] private Transform marker;
    [Tooltip("Inner fill of the marker; grows from 0 to the full size during the warning.")]
    [SerializeField] private Transform markerFill;
    [Tooltip("Boulder visual. Hidden while idle.")]
    [SerializeField] private Transform boulder;
    [Tooltip("Optional dust prefab spawned at the impact (e.g. Enemy_LandingDust).")]
    [SerializeField] private GameObject dustPrefab;
    [SerializeField] private AudioClip warningClip;
    [SerializeField] private AudioClip impactClip;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private Phase phase = Phase.Idle;

    public Phase CurrentPhase => phase;
    public float ZoneRadius => zoneRadius;
    public float ImpactRadius => impactRadius;
    public float WarningDuration => warningDuration;
    public float ContactInterval => contactInterval;

    private readonly RaycastHit[] groundHits = new RaycastHit[GroundHitBuffer];
    private readonly List<Transform> hitRoots = new List<Transform>(4);
    private System.Random rng;
    private float phaseTime, idleLeft;
    private bool hasLastPoint;
    private Vector3 lastPoint, target, dropStart;

    protected override void Awake()
    {
        base.Awake();
        rng = seed == 0 ? new System.Random() : new System.Random(seed);
        if (damageSource != null)
        {
            damageSource.Damage = damage;
            damageSource.Knockback = knockback;
        }
        idleLeft = NextIdle() + PhaseOffset;
        HideVisuals();
    }

    private void OnDisable()
    {
        HideVisuals();
        phase = Phase.Idle;
    }

    private void Update()
    {
        TickRange();
        float dt = Time.deltaTime;

        switch (phase)
        {
            case Phase.Idle:
                if (!PlayerInRange) break; // only counts down while the player is near
                idleLeft -= dt;
                if (idleLeft <= 0f) BeginWarning();
                break;

            case Phase.Warning:
                phaseTime += dt;
                UpdateMarker(Mathf.Clamp01(phaseTime / warningDuration));
                if (phaseTime >= warningDuration) BeginFall();
                break;

            case Phase.Fall:
                phaseTime += dt;
                float k = Mathf.Clamp01(phaseTime / fallDuration);
                if (boulder != null) boulder.position = Vector3.Lerp(dropStart, target, k * k); // accelerates
                if (phaseTime >= fallDuration) Impact();
                break;

            case Phase.Rubble:
                phaseTime += dt;
                if (boulder != null)
                {
                    float sink = Mathf.Clamp01(phaseTime / rubbleDuration);
                    boulder.position = target + Vector3.down * (sink * sink * 1.2f);
                }
                if (phaseTime >= rubbleDuration) BeginCooldown();
                break;

            case Phase.Cooldown:
                phaseTime += dt;
                if (phaseTime >= cooldownDuration) EndCycle();
                break;
        }
    }

    // ---- phases ----

    private void BeginWarning()
    {
        phase = Phase.Warning;
        phaseTime = 0f;
        target = PickPoint();
        lastPoint = target;
        hasLastPoint = true;

        if (marker != null)
        {
            marker.gameObject.SetActive(true);
            marker.position = target + Vector3.up * MarkerLift;
            marker.localScale = new Vector3(impactRadius, 1f, impactRadius);
        }
        UpdateMarker(0f);
        PlaySfx(warningClip, 0.8f, 0.7f);
    }

    private void BeginFall()
    {
        phase = Phase.Fall;
        phaseTime = 0f;
        dropStart = target + Vector3.up * dropHeight;
        if (boulder != null)
        {
            boulder.position = dropStart;
            boulder.gameObject.SetActive(true);
        }
    }

    private void Impact()
    {
        phase = Phase.Rubble;
        phaseTime = 0f;
        if (boulder != null) boulder.position = target;
        if (marker != null) marker.gameObject.SetActive(false);

        DamageEverythingInRadius();

        if (dustPrefab != null)
        {
            GameObject dust = Instantiate(dustPrefab, target, Quaternion.identity);
            ParticleSystem ps = dust.GetComponentInChildren<ParticleSystem>();
            if (ps != null) ps.Play();
            Destroy(dust, DustLifetime);
        }
        PlaySfx(impactClip, 1f, 0.9f);
    }

    private void BeginCooldown()
    {
        phase = Phase.Cooldown;
        phaseTime = 0f;
        if (boulder != null) boulder.gameObject.SetActive(false);
    }

    private void EndCycle()
    {
        phase = Phase.Idle;
        phaseTime = 0f;
        idleLeft = NextIdle();
    }

    // ---- helpers ----

    private float NextIdle()
    {
        float lo = Mathf.Min(idleMin, idleMax);
        float hi = Mathf.Max(idleMin, idleMax);
        return lo + (float)rng.NextDouble() * (hi - lo);
    }

    private Vector3 PickPoint()
    {
        Vector3 center = transform.position;
        Vector2 flat = Vector2.zero;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            float r = zoneRadius * Mathf.Sqrt((float)rng.NextDouble());
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            flat = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            if (!hasLastPoint) break;
            Vector3 candidate = new Vector3(center.x + flat.x, lastPoint.y, center.z + flat.y);
            Vector3 delta = candidate - lastPoint;
            delta.y = 0f;
            if (delta.magnitude >= minPointSpacing) break;
        }
        float x = center.x + flat.x;
        float z = center.z + flat.y;
        return new Vector3(x, GroundHeight(x, z, center.y), z);
    }

    // Prefers the terrain collider so the player's or an enemy's capsule never becomes "the ground".
    private float GroundHeight(float x, float z, float fallback)
    {
        Vector3 origin = new Vector3(x, transform.position.y + RaycastStartHeight, z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, RaycastStartHeight * 2f,
                                            groundMask, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        float y = fallback;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (!(hit.collider is TerrainCollider)) continue;
            if (hit.distance < best)
            {
                best = hit.distance;
                y = hit.point.y;
            }
        }
        return y;
    }

    private void UpdateMarker(float fill)
    {
        if (markerFill == null) return;
        float s = Mathf.Max(0.001f, fill);
        markerFill.localScale = new Vector3(s, 1f, s);
    }

    private void DamageEverythingInRadius()
    {
        if (damageSource == null) return;
        Collider[] found = Physics.OverlapSphere(target, impactRadius, targetLayers, QueryTriggerInteraction.Ignore);
        hitRoots.Clear();
        for (int i = 0; i < found.Length; i++)
        {
            Collider col = found[i];
            Transform root = col.transform.root;
            if (hitRoots.Contains(root)) continue; // one hit per target, not per collider
            if (damageSource.DealDamage(col)) hitRoots.Add(root);
        }
    }

    private void HideVisuals()
    {
        if (marker != null) marker.gameObject.SetActive(false);
        if (boulder != null) boulder.gameObject.SetActive(false);
    }

    private void OnValidate()
    {
        warningDuration = Mathf.Max(MinWarning, warningDuration);
        contactInterval = Mathf.Max(1f, contactInterval);
        if (idleMax < idleMin) idleMax = idleMin;
        EditorSyncDamageSource(damageSource, damage, knockback, contactInterval);
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        Gizmos.color = new Color(1f, 0.25f, 0.1f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, zoneRadius);
        Gizmos.color = new Color(1f, 0.25f, 0.1f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, zoneRadius + impactRadius);
    }
}
