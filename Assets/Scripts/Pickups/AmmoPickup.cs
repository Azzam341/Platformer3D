using UnityEngine;

/// <summary>
/// Energy cells for the blaster (<see cref="PlayerGun"/>). Dropped by defeated enemies (<see cref="EnemyLootDrop"/>)
/// and occasionally left in the level. Not taken while the blaster's cells are full or the player has no blaster.
/// </summary>
public class AmmoPickup : Pickup
{
    [Header("Energy cells")]
    [SerializeField, Range(1, 99)] private int cells = 10;

    public int Cells { get => cells; set => cells = Mathf.Max(1, value); }

    private PlayerGun gun;

    private PlayerGun GunOf(PlayerController player)
    {
        if (gun == null || gun.gameObject != player.gameObject) gun = player.GetComponent<PlayerGun>();
        return gun;
    }

    protected override bool CanUse(PlayerController player)
    {
        var g = GunOf(player);
        return g != null && g.CanTakeAmmo && (player.WeaponMode == null || player.WeaponMode.GunAvailable);
    }

    protected override void Apply(PlayerController player) => GunOf(player).AddAmmo(cells);
}
