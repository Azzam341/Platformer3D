using UnityEngine;

/// <summary>Everything a hit carries. Extend here (damage type, ...) without touching receivers.</summary>
public struct DamageInfo
{
    public float Amount;
    /// <summary>The object that dealt the damage (enemy, hazard, projectile). May be null.</summary>
    public GameObject Source;
    /// <summary>World-space point of contact, if known.</summary>
    public Vector3 Point;
    /// <summary>
    /// Knockback speed (m/s) pushing the receiver away from <see cref="Source"/>. 0 = no knockback.
    /// The receiver's movement script decides how it reacts (resistance, stun time).
    /// </summary>
    public float Knockback;
    /// <summary>
    /// Optional fixed horizontal knockback direction (e.g. an attacker's facing). Zero = push the
    /// receiver directly away from <see cref="Source"/>.
    /// </summary>
    public Vector3 KnockbackDirection;
    /// <summary>Upward knockback speed (m/s). Negative = use the receiver's own default pop.</summary>
    public float KnockbackUp;
    /// <summary>
    /// Damage from the world itself (a pit, water): it is applied even during the invulnerability an enemy's hit or a
    /// respawn gave. The hazard makes sure one fall is only charged once.
    /// </summary>
    public bool Environmental;

    public DamageInfo(float amount, GameObject source, Vector3 point, float knockback = 0f)
    {
        Amount = amount;
        Source = source;
        Point = point;
        Knockback = knockback;
        KnockbackDirection = Vector3.zero;
        KnockbackUp = -1f;
        Environmental = false;
    }

    /// <summary>Hit with an explicit knockback direction and upward speed (launchers, uppercuts).</summary>
    public DamageInfo(float amount, GameObject source, Vector3 point, float knockback, Vector3 knockbackDirection, float knockbackUp)
        : this(amount, source, point, knockback)
    {
        KnockbackDirection = knockbackDirection;
        KnockbackUp = knockbackUp;
    }

    /// <summary>Damage from falling into a pit or water: not blocked by invulnerability.</summary>
    public static DamageInfo FromEnvironment(float amount, GameObject source, Vector3 point) =>
        new DamageInfo(amount, source, point) { Environmental = true };

    /// <summary>Horizontal unit direction the receiver should be pushed in.</summary>
    public Vector3 KnockbackDirectionFor(Transform receiver)
    {
        Vector3 dir = KnockbackDirection;
        dir.y = 0f;
        return dir.sqrMagnitude > 1e-4f ? dir.normalized : HorizontalDirectionFrom(receiver);
    }

    /// <summary>Horizontal unit direction from the source to <paramref name="receiver"/> (fallback: receiver's back).</summary>
    public Vector3 HorizontalDirectionFrom(Transform receiver)
    {
        Vector3 from = Source != null ? Source.transform.position : Point;
        Vector3 dir = receiver.position - from;
        dir.y = 0f;
        return dir.sqrMagnitude > 1e-4f ? dir.normalized : -receiver.forward;
    }
}

/// <summary>
/// Common contract for anything that can receive damage (player, enemies, props).
/// Damage sources only talk to this interface, never to a concrete health script.
/// </summary>
public interface IDamageable
{
    bool IsDead { get; }

    /// <summary>Apply damage. Returns true if it was accepted (not dead, not invulnerable, amount &gt; 0).</summary>
    bool TakeDamage(DamageInfo damage);
}

/// <summary>Read-only view of a health value, used by health bars.</summary>
public interface IHealth
{
    float CurrentHealth { get; }
    float MaxHealth { get; }
    /// <summary>CurrentHealth / MaxHealth, 0..1.</summary>
    float Normalized { get; }
    bool IsDead { get; }
}
