using UnityEngine;

/// <summary>Everything a hit carries. Extend here (damage type, knockback, ...) without touching receivers.</summary>
public struct DamageInfo
{
    public float Amount;
    /// <summary>The object that dealt the damage (enemy, hazard, projectile). May be null.</summary>
    public GameObject Source;
    /// <summary>World-space point of contact, if known.</summary>
    public Vector3 Point;

    public DamageInfo(float amount, GameObject source, Vector3 point)
    {
        Amount = amount;
        Source = source;
        Point = point;
    }
}

/// <summary>
/// Common contract for anything that can receive damage (player now; enemies, props later).
/// Damage sources only talk to this interface, never to a concrete health script.
/// </summary>
public interface IDamageable
{
    bool IsDead { get; }

    /// <summary>Apply damage. Returns true if it was accepted (not dead, not invulnerable, amount &gt; 0).</summary>
    bool TakeDamage(DamageInfo damage);
}
