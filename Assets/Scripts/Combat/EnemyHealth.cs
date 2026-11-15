/// <summary>
/// An enemy's health. Shares all damage, I-frame and death logic with the player via <see cref="Health"/>.
/// Anything implementing an attack just calls <see cref="IDamageable.TakeDamage"/> (e.g. through a
/// <see cref="DamageSource"/>); knockback is applied by the enemy's movement script.
/// </summary>
public class EnemyHealth : Health
{
}
