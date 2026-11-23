using System;
using UnityEngine;

/// <summary>
/// Spawns turret projectiles from the muzzle with a random spread cone and announces each shot through
/// <see cref="Fired"/>. Holds no tuning of its own: <see cref="TurretController"/> passes speed, damage,
/// knockback, lifetime and spread with every shot.
/// </summary>
public class TurretWeapon : MonoBehaviour
{
    [Tooltip("Projectile prefab (EnemyProjectile + DamageSource in EventOnly mode).")]
    [SerializeField] private EnemyProjectile projectilePrefab;
    [Tooltip("Spawn point and firing direction reference (+Z forward). Empty = this object.")]
    [SerializeField] private Transform muzzle;

    /// <summary>(muzzle position, shot direction) raised for every projectile fired.</summary>
    public event Action<Vector3, Vector3> Fired;

    public Transform Muzzle => muzzle != null ? muzzle : transform;

    /// <summary>Fires one projectile along <paramref name="direction"/> (world) with up to <paramref name="spreadDegrees"/> of random cone.</summary>
    public void Fire(Vector3 direction, float speed, float damage, float knockback, float lifetime, float spreadDegrees)
    {
        if (direction.sqrMagnitude < 1e-6f) direction = Muzzle.forward;
        Quaternion basis = Quaternion.LookRotation(direction.normalized, Vector3.up);
        Vector2 cone = UnityEngine.Random.insideUnitCircle * spreadDegrees;
        Vector3 shot = basis * Quaternion.Euler(cone.y, cone.x, 0f) * Vector3.forward;
        Vector3 origin = Muzzle.position;

        if (projectilePrefab != null)
        {
            EnemyProjectile projectile = Instantiate(projectilePrefab, origin, Quaternion.LookRotation(shot));
            projectile.Launch(origin, shot, speed, damage, knockback, lifetime, gameObject);
        }
        Fired?.Invoke(origin, shot);
    }
}
