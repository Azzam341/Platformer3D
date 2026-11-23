using System;
using UnityEngine;

/// <summary>
/// Serializable target helper shared by the Turret and Swooper: finds the player once, then answers
/// "is there a valid target", "how far", "where to aim" and "can I see it". Contains no per-frame
/// lookups; call <see cref="Init"/> from the owner's Awake.
/// Detection uses hysteresis: once engaged, the (larger) lose radius applies.
/// </summary>
[Serializable]
public class EnemyTargetSensor
{
    // Shared scratch buffer for line-of-sight raycasts (a plain array, not a Unity object).
    private const int LineOfSightBufferSize = 16;
    private static readonly RaycastHit[] LineOfSightHits = new RaycastHit[LineOfSightBufferSize];

    [Tooltip("What to detect. Empty = the PlayerHealth in the scene, found once in Init (Awake).")]
    [SerializeField] private Transform target;
    [Tooltip("Start engaging when the target is closer than this (m, horizontal).")]
    [SerializeField, Range(3f, 40f)] private float detectionRadius = 14f;
    [Tooltip("Stop engaging when the target is farther than this (m, horizontal). Kept >= detection radius.")]
    [SerializeField, Range(3f, 60f)] private float loseRadius = 18f;
    [Tooltip("Aim point = target position + up * this (m). 0.9 = roughly the player's chest.")]
    [SerializeField, Range(0f, 2f)] private float aimHeight = 0.9f;
    [Tooltip("Whether HasLineOfSight() is enforced. When off it always returns true.")]
    [SerializeField] private bool requireLineOfSight = true;
    [Tooltip("Layers that block line of sight (default: Default layer only). Triggers never block.")]
    [SerializeField] private LayerMask obstacleMask = 1;

    private Transform ownerTransform;
    private Transform targetRoot;
    private IDamageable targetHealth;

    public EnemyTargetSensor() { }

    public EnemyTargetSensor(float detectionRadius, float loseRadius, bool requireLineOfSight)
    {
        this.detectionRadius = detectionRadius;
        this.loseRadius = Mathf.Max(loseRadius, detectionRadius);
        this.requireLineOfSight = requireLineOfSight;
    }

    public float DetectionRadius => detectionRadius;
    public float LoseRadius => Mathf.Max(loseRadius, detectionRadius);
    public bool RequireLineOfSight => requireLineOfSight;
    public Transform Target
    {
        get => target;
        set { target = value; CacheTarget(); }
    }

    /// <summary>Exists, is active in the scene, and is not dead.</summary>
    public bool HasValidTarget =>
        target != null && target.gameObject.activeInHierarchy && (targetHealth == null || !targetHealth.IsDead);

    /// <summary>World aim point (target position + up * aimHeight). Only meaningful while a target exists.</summary>
    public Vector3 AimPoint => target != null ? target.position + Vector3.up * aimHeight : Vector3.zero;

    /// <summary>Resolves the player once. Call from the owner's Awake.</summary>
    public void Init(Component owner)
    {
        ownerTransform = owner.transform;
        if (target == null)
        {
            var player = UnityEngine.Object.FindAnyObjectByType<PlayerHealth>();
            if (player != null) target = player.transform;
        }
        if (target == null) Debug.LogWarning($"{owner.name}: no target assigned and no PlayerHealth found; it will stay idle.", owner);
        CacheTarget();
    }

    /// <summary>Keeps the lose radius at or above the detection radius. Call from OnValidate.</summary>
    public void Validate()
    {
        if (loseRadius < detectionRadius) loseRadius = detectionRadius;
    }

    /// <summary>Horizontal distance from <paramref name="from"/> to the target (infinity without a target).</summary>
    public float HorizontalDistance(Vector3 from)
    {
        if (target == null) return float.PositiveInfinity;
        Vector3 offset = target.position - from;
        offset.y = 0f;
        return offset.magnitude;
    }

    /// <summary>True when there is a valid target inside the detection radius, or the lose radius when already engaged.</summary>
    public bool InDetection(Vector3 from, bool alreadyEngaged)
    {
        if (!HasValidTarget) return false;
        float radius = alreadyEngaged ? LoseRadius : detectionRadius;
        return HorizontalDistance(from) <= radius;
    }

    /// <summary>
    /// Raycast from <paramref name="eye"/> to the aim point against the obstacle mask. Ignores triggers,
    /// the owner's colliders and the target's colliders. Always true when line of sight is not required.
    /// </summary>
    public bool HasLineOfSight(Vector3 eye)
    {
        if (!requireLineOfSight) return true;
        if (!HasValidTarget) return false;

        Vector3 delta = AimPoint - eye;
        float distance = delta.magnitude;
        if (distance < 1e-3f) return true;

        int count = Physics.RaycastNonAlloc(eye, delta / distance, LineOfSightHits, distance, obstacleMask,
                                            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform hit = LineOfSightHits[i].collider.transform;
            if (ownerTransform != null && hit.IsChildOf(ownerTransform)) continue;
            if (targetRoot != null && hit.IsChildOf(targetRoot)) continue;
            return false;
        }
        return true;
    }

    private void CacheTarget()
    {
        targetHealth = target != null ? target.GetComponentInParent<IDamageable>() : null;
        targetRoot = target != null ? target.root : null;
    }
}
