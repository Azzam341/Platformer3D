using UnityEngine;

/// <summary>
/// Repair kit: restores health (a fixed amount plus a share of the maximum). Placed by hand in the levels, in quiet
/// spots after fights and before hard stretches. Not taken while the player is at full health.
/// </summary>
public class HealthPickup : Pickup
{
    [Header("Health")]
    [Tooltip("Health restored (points).")]
    [SerializeField, Min(0f)] private float healAmount = 0f;
    [Tooltip("Health restored as a percentage of the player's maximum (35 = 35%). Added to Heal Amount.")]
    [SerializeField, Range(0f, 100f)] private float healPercent = 35f;

    protected override bool CanUse(PlayerController player) =>
        player.Health != null && !player.Health.IsDead && player.Health.CurrentHealth < player.Health.MaxHealth;

    protected override void Apply(PlayerController player) =>
        player.Health.Heal(healAmount + player.Health.MaxHealth * healPercent / 100f);
}
