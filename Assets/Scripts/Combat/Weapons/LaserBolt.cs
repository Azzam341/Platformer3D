using System;
using UnityEngine;

/// <summary>
/// One pooled blaster bolt: a glowing cylinder (bright core + soft outer glow) with a short trail in the same style as
/// the hover and punch trails (<see cref="TrailStyle"/>, VFX_Trail material).
/// It moves itself every frame and sweeps a thin sphere along the step, so even at high speed it never tunnels
/// through walls or enemies. The first valid hit deals damage through the existing <see cref="IDamageable"/> system,
/// reports the impact and sends the bolt back to its pool; a bolt that hits nothing goes back when its lifetime ends.
/// Everything a bolt carries is set again by <see cref="Launch"/>, so a reused bolt never keeps old state.
/// </summary>
public class LaserBolt : MonoBehaviour
{
    [Tooltip("The glowing cylinder parts (core and outer glow).")]
    [SerializeField] private Renderer[] body = Array.Empty<Renderer>();
    [SerializeField] private TrailRenderer trail;
    [Tooltip("Trail look, same settings as the hover / punch trails (bone is not used).")]
    [SerializeField] private TrailStyle trailStyle = new TrailStyle();
    [Tooltip("Thickness used for hit detection (m).")]
    [SerializeField, Range(0.01f, 0.5f)] private float radius = 0.06f;

    private static readonly RaycastHit[] Hits = new RaycastHit[16];

    private Vector3 velocity;
    private float lifeLeft;
    private float damage;
    private float knockback;
    private GameObject owner;
    private Transform ownerRoot;
    private LayerMask mask;
    private Action<LaserBolt> release;
    private Action<Vector3, Vector3, bool> impact;
    private bool live;
    private MaterialPropertyBlock block;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (trail != null) PlayerAttackEffects.ApplyTrailStyle(trail, trailStyle, block); // width, colour, glow, lifetime
    }

    /// <summary>True between <see cref="Launch"/> and the hit / timeout that sends it back.</summary>
    public bool IsLive => live;

    /// <summary>Fires the bolt from <paramref name="position"/> along <paramref name="direction"/>. Resets all state.</summary>
    public void Launch(Vector3 position, Vector3 direction, float speed, float lifetime, float damageAmount, float knockbackSpeed,
                       GameObject shooter, LayerMask hitMask, Action<LaserBolt> onRelease, Action<Vector3, Vector3, bool> onImpact)
    {
        direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        velocity = direction * speed;
        lifeLeft = lifetime;
        damage = damageAmount;
        knockback = knockbackSpeed;
        owner = shooter;
        ownerRoot = shooter != null ? shooter.transform : null; // the shooter and its children (not a shared parent)
        mask = hitMask;
        release = onRelease;
        impact = onImpact;
        live = true;
        if (trail != null)
        {
            trail.Clear(); // no streak from where this bolt was last used
            trail.emitting = true;
        }
        foreach (var r in body) if (r != null) r.enabled = true;
    }

    private void Update()
    {
        if (!live) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 step = velocity * dt;
        float distance = step.magnitude;
        if (FindHit(transform.position, step / distance, distance, out RaycastHit hit))
        {
            Hit(hit);
            return;
        }
        transform.position += step;
        lifeLeft -= dt;
        if (lifeLeft <= 0f) Finish();
    }

    private bool FindHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit best)
    {
        best = default;
        int count = Physics.SphereCastNonAlloc(origin, radius, direction, Hits, distance, mask, QueryTriggerInteraction.Collide);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            var h = Hits[i];
            var col = h.collider;
            if (ownerRoot != null && col.transform.IsChildOf(ownerRoot)) continue;          // never the shooter
            if (col.isTrigger && col.GetComponent<Hurtbox>() == null) continue;              // only hurtbox triggers count
            if (h.distance == 0f && h.point == Vector3.zero) h.point = origin;               // started inside: hit at once
            if (h.distance < nearest) { nearest = h.distance; best = h; found = true; }
        }
        return found;
    }

    private void Hit(RaycastHit hit)
    {
        live = false; // one hit per bolt, however many colliders it touches this frame
        bool damaged = false;
        var target = hit.collider.GetComponentInParent<IDamageable>();
        if (target != null && !(target is Component c && ownerRoot != null && c.transform.IsChildOf(ownerRoot)))
        {
            var info = new DamageInfo(damage, owner, hit.point, knockback, velocity.normalized, 0f);
            damaged = target.TakeDamage(info);
        }
        Vector3 normal = hit.normal.sqrMagnitude > 0.01f ? hit.normal : -velocity.normalized;
        impact?.Invoke(hit.point, normal, damaged);
        Finish();
    }

    private void Finish()
    {
        live = false;
        if (trail != null) trail.emitting = false;
        var r = release;
        release = null;
        impact = null;
        r?.Invoke(this);
    }

    /// <summary>Called by the pool when the bolt goes back: nothing stays visible.</summary>
    public void ResetForPool()
    {
        live = false;
        velocity = Vector3.zero;
        if (trail != null) { trail.emitting = false; trail.Clear(); }
    }
}
