using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reusable damage dealer for enemies, attacks and hazards. It only detects targets and sends
/// <see cref="DamageInfo"/> to an <see cref="IDamageable"/>; the target's own health system decides
/// whether the hit lands (I-frames, death).
///
/// Contact mode: a target touching this collider is hit on contact, then at most once per
/// <see cref="contactInterval"/> while it stays in contact, never every frame.
/// Event mode: call <see cref="DealDamage"/> from an attack, animation event or AI script.
/// </summary>
public class DamageSource : MonoBehaviour
{
    public enum Mode { Contact, EventOnly }

    [Tooltip("Contact: damage while touching (trigger or collision). EventOnly: only when DealDamage() is called.")]
    [SerializeField] private Mode mode = Mode.Contact;
    [Tooltip("Damage per hit.")]
    [SerializeField, Min(0f)] private float damage = 10f;
    [Tooltip("Minimum seconds between hits on the same target while contact continues.")]
    [SerializeField, Range(0.05f, 10f)] private float contactInterval = 1f;
    [Tooltip("Knockback speed (m/s) pushing the target away from the owner. 0 = none.")]
    [SerializeField, Min(0f)] private float knockback = 8f;
    [Tooltip("Only objects on these layers can be damaged.")]
    [SerializeField] private LayerMask targetLayers = ~0;
    [Tooltip("The object credited as the damage source (defaults to this object's root).")]
    [SerializeField] private GameObject owner;
    [Tooltip("Only objects with this tag (on them or their root) take damage. Enemies use \"Player\" so they " +
             "never hurt each other. Leave empty to damage anything.")]
    [SerializeField] private string targetTag = "Player";

    public float Damage { get => damage; set => damage = Mathf.Max(0f, value); }
    public float Knockback { get => knockback; set => knockback = Mathf.Max(0f, value); }

    /// <summary>(target, info) — raised when a hit from this source was accepted (for attack sounds and effects).</summary>
    public event System.Action<IDamageable, DamageInfo> DamageDealt;

    private readonly Dictionary<IDamageable, float> nextAllowedHit = new Dictionary<IDamageable, float>();
    private readonly List<IDamageable> expired = new List<IDamageable>();

    private void Awake()
    {
        if (owner == null) owner = transform.root.gameObject;
    }

    private void OnDisable() => nextAllowedHit.Clear();

    // ---- Contact detection (trigger or solid collider) ----
    private void OnTriggerEnter(Collider other) => TryContact(other);
    private void OnTriggerStay(Collider other) => TryContact(other);
    private void OnCollisionEnter(Collision c) => TryContact(c.collider, c);
    private void OnCollisionStay(Collision c) => TryContact(c.collider, c);

    private void TryContact(Collider other, Collision collision = null)
    {
        if (mode != Mode.Contact) return;
        IDamageable target = FindTarget(other);
        if (target == null) return;

        float now = Time.time;
        if (nextAllowedHit.TryGetValue(target, out float next) && now < next) return;

        // Only for a real hit: ClosestPoint logs a warning for every non-convex MeshCollider (scenery) touched.
        Vector3 point = collision != null ? collision.GetContact(0).point : other.ClosestPoint(transform.position);
        DealDamage(target, point);
        // Interval applies whether or not the hit landed, so contact can't retry every frame.
        nextAllowedHit[target] = now + contactInterval;
        PruneExpired(now);
    }

    /// <summary>Deals one hit to the target (attack events, AI, projectiles). Returns true if it landed.</summary>
    public bool DealDamage(IDamageable target, Vector3 point)
    {
        if (target == null || target.IsDead || !isActiveAndEnabled) return false;
        var info = new DamageInfo(damage, owner, point, knockback);
        if (!target.TakeDamage(info)) return false;
        DamageDealt?.Invoke(target, info);
        return true;
    }

    /// <summary>Convenience overload for a collider/GameObject found by other means (e.g. an attack overlap).</summary>
    public bool DealDamage(Component targetComponent)
    {
        IDamageable target = targetComponent != null ? FindTarget(targetComponent) : null;
        return target != null && DealDamage(target, targetComponent.transform.position);
    }

    private IDamageable FindTarget(Component other)
    {
        if ((targetLayers.value & (1 << other.gameObject.layer)) == 0) return null;
        if (other.transform.root == transform.root) return null; // never hurt ourselves
        if (!string.IsNullOrEmpty(targetTag) && !other.CompareTag(targetTag) && !other.transform.root.CompareTag(targetTag))
            return null; // e.g. enemies bumping into each other
        return other.GetComponentInParent<IDamageable>();
    }

    private void PruneExpired(float now)
    {
        if (nextAllowedHit.Count < 8) return;
        expired.Clear();
        foreach (var pair in nextAllowedHit)
            if (pair.Value < now - contactInterval) expired.Add(pair.Key);
        foreach (var key in expired) nextAllowedHit.Remove(key);
    }
}
