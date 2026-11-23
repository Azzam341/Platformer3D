using UnityEngine;

/// <summary>
/// Straight-flying enemy projectile. Moves in Update, sweeping a sphere along each step so fast shots never
/// tunnel through the player or walls. Damage goes through the <see cref="DamageSource"/> on this object
/// (set it to EventOnly): it filters to the Player tag, and the target's own health decides whether the hit
/// lands (I-frames). The projectile is destroyed on any hit and when its lifetime runs out.
/// Colliders under the owner (the turret that fired it) and triggers are ignored. No pooling (low volume).
/// </summary>
[RequireComponent(typeof(DamageSource))]
public class EnemyProjectile : MonoBehaviour
{
    private const int HitBufferSize = 8;
    private static readonly RaycastHit[] SweepHits = new RaycastHit[HitBufferSize];
    private static readonly Collider[] OverlapHits = new Collider[HitBufferSize];

    [Header("Hit test")]
    [Tooltip("Radius of the swept sphere used for hit detection (m).")]
    [SerializeField, Range(0.02f, 1f)] private float hitRadius = 0.15f;
    [Tooltip("Layers the projectile can hit. Triggers are always ignored.")]
    [SerializeField] private LayerMask hitMask = ~0;

    [Header("Impact")]
    [Tooltip("Optional VFX prefab spawned at the impact point.")]
    [SerializeField] private GameObject impactVfx;
    [Tooltip("Seconds until the spawned impact VFX is destroyed.")]
    [SerializeField, Range(0.2f, 10f)] private float impactVfxLifetime = 2f;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private float age;

    private DamageSource damageSource;
    private Transform ownerTransform;
    private Vector3 direction = Vector3.forward;
    private float speed, lifetime;
    private bool launched, checkedStartOverlap;

    private void Awake()
    {
        damageSource = GetComponent<DamageSource>();
    }

    /// <summary>Starts the projectile. Call right after Instantiate.</summary>
    public void Launch(Vector3 position, Vector3 direction, float speed, float damage, float knockback,
                       float lifetime, GameObject ownerRoot)
    {
        transform.position = position;
        this.direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.forward;
        transform.rotation = Quaternion.LookRotation(this.direction);
        this.speed = speed;
        this.lifetime = lifetime;
        ownerTransform = ownerRoot != null ? ownerRoot.transform : null;
        damageSource.Damage = damage;
        damageSource.Knockback = knockback;
        age = 0f;
        launched = true;
    }

    private void Update()
    {
        if (!launched) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // A spawn point already inside a collider is invisible to the sweep, so test it once.
        if (!checkedStartOverlap)
        {
            checkedStartOverlap = true;
            if (TryOverlapHit()) return;
        }

        float step = speed * dt;
        if (TrySweepHit(step, out RaycastHit hit))
        {
            // A sweep that starts inside a collider reports distance 0 and no usable point.
            Vector3 point = hit.distance > 0f ? hit.point : transform.position;
            transform.position = point;
            Impact(hit.collider, point, hit.normal);
            return;
        }

        transform.position += direction * step;
        age += dt;
        if (age >= lifetime) Destroy(gameObject);
    }

    private bool TrySweepHit(float step, out RaycastHit nearest)
    {
        nearest = default;
        int count = Physics.SphereCastNonAlloc(transform.position, hitRadius, direction, SweepHits, step, hitMask,
                                               QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            if (IsOwner(SweepHits[i].collider) || SweepHits[i].distance >= best) continue;
            best = SweepHits[i].distance;
            nearest = SweepHits[i];
            found = true;
        }
        return found;
    }

    private bool TryOverlapHit()
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, hitRadius, OverlapHits, hitMask,
                                                  QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (IsOwner(OverlapHits[i])) continue;
            Impact(OverlapHits[i], transform.position, -direction);
            return true;
        }
        return false;
    }

    private bool IsOwner(Collider c) => ownerTransform != null && c.transform.IsChildOf(ownerTransform);

    private void Impact(Collider collider, Vector3 point, Vector3 normal)
    {
        damageSource.DealDamage(collider); // DamageSource filters to the Player tag
        if (impactVfx != null)
        {
            Quaternion rotation = normal.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(normal) : Quaternion.identity;
            GameObject vfx = Instantiate(impactVfx, point, rotation);
            Destroy(vfx, impactVfxLifetime);
        }
        Destroy(gameObject);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, hitRadius);
    }
}
