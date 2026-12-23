using UnityEngine;

/// <summary>
/// Drops energy cells (<see cref="AmmoPickup"/>) when this enemy dies, so fighting keeps the blaster supplied.
/// The drop pops out of the body in a small arc. Pickups are pooled per prefab (no allocation after the first drops).
/// Drops nothing while the player has no blaster (before the story unlocks it, or in a level without one).
/// </summary>
[RequireComponent(typeof(EnemyHealth))]
public class EnemyLootDrop : MonoBehaviour
{
    [Tooltip("The pickup prefab dropped (an AmmoPickup).")]
    [SerializeField] private AmmoPickup ammoPrefab;
    [Tooltip("Chance (0..1) of a drop on each death.")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.25f;
    [Tooltip("How many pickups drop (each rolls the chance).")]
    [SerializeField, Range(1, 4)] private int count = 1;
    [Tooltip("Cells in each dropped pickup.")]
    [SerializeField, Range(1, 99)] private int cellsPerPickup = 4;
    [Tooltip("Height above the enemy's pivot the drop starts from (m).")]
    [SerializeField, Range(0f, 3f)] private float dropHeight = 0.8f;

    private EnemyHealth health;
    private bool rolled; // a revived enemy (checkpoint respawn) doesn't roll again
    private static readonly System.Collections.Generic.Dictionary<AmmoPickup, System.Collections.Generic.List<AmmoPickup>> Pools =
        new System.Collections.Generic.Dictionary<AmmoPickup, System.Collections.Generic.List<AmmoPickup>>();

    private void Awake() => health = GetComponent<EnemyHealth>();
    private void OnEnable() => health.Died += OnDied;
    private void OnDisable() => health.Died -= OnDied;

    private void OnDied()
    {
        if (ammoPrefab == null || rolled) return;
        var player = FindAnyObjectByType<PlayerController>();
        if (player == null || player.GetComponent<PlayerGun>() == null) return;
        if (player.WeaponMode != null && !player.WeaponMode.GunAvailable) return;
        rolled = true;
        for (int i = 0; i < count; i++)
        {
            if (Random.value > chance) continue;
            var pickup = Get();
            pickup.Cells = cellsPerPickup;
            float angle = Random.Range(0f, 360f);
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            pickup.Drop(transform.position + Vector3.up * dropHeight, dir * Random.Range(1.2f, 2.4f) + Vector3.up * Random.Range(4.5f, 6f));
        }
    }

    /// <summary>A free pickup from the pool (inactive ones are reused; the pool lives as long as the scene).</summary>
    private AmmoPickup Get()
    {
        if (!Pools.TryGetValue(ammoPrefab, out var list)) Pools[ammoPrefab] = list = new System.Collections.Generic.List<AmmoPickup>();
        list.RemoveAll(p => p == null); // destroyed with the previous scene
        foreach (var p in list)
            if (!p.gameObject.activeSelf) { p.gameObject.SetActive(true); p.ResetPickup(); return p; }
        var created = Instantiate(ammoPrefab);
        created.name = ammoPrefab.name + "_Drop";
        list.Add(created);
        return created;
    }
}
