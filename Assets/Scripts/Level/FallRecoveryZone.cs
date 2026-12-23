using UnityEngine;

/// <summary>
/// Catches anything that falls into a pit. The player is put back on <see cref="respawnPoint"/> (optionally taking
/// damage - a fixed amount and/or a percentage of max health - that can never be lethal); an enemy that falls in is killed, so an encounter can't be left
/// waiting for a robot that can no longer reach the player. Use one zone per pit, each with its own respawn point,
/// plus a large one far below the level as a last safety net (with <see cref="preferCheckpoint"/>, so a fall out of a
/// locked arena puts the player back inside it instead of behind its closed barrier).
/// A kinematic Rigidbody is expected on the same object so CharacterController entry always raises trigger events.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class FallRecoveryZone : MonoBehaviour
{
    [Tooltip("Where the player is put back (position and facing).")]
    [SerializeField] private Transform respawnPoint;
    [Tooltip("Put the player back at the current room checkpoint instead, once one has been reached (level-wide safety net).")]
    [SerializeField] private bool preferCheckpoint = false;
    [Tooltip("Damage for falling. Never lethal: the player is always left with at least 1 health.")]
    [SerializeField, Min(0f)] private float fallDamage = 0f;
    [Tooltip("Extra damage for falling, as a percentage of the player's max health (10 = 10%). Never lethal either.")]
    [SerializeField, Range(0f, 100f)] private float fallDamagePercent = 0f;
    [Tooltip("Kill enemies that fall into this zone.")]
    [SerializeField] private bool killEnemies = true;

    // One fall is charged and recovered once, even where two zones overlap or several physics steps see the same entry.
    private const float SameFallSeconds = 0.25f;
    private static float lastRecovery = float.NegativeInfinity;

    private CheckpointManager checkpoints;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => lastRecovery = float.NegativeInfinity;

    private void Awake()
    {
        var box = GetComponent<BoxCollider>();
        if (!box.isTrigger)
        {
            Debug.LogWarning($"{name}: FallRecoveryZone collider must be a trigger; fixing at runtime.", this);
            box.isTrigger = true;
        }
        if (preferCheckpoint) checkpoints = FindAnyObjectByType<CheckpointManager>();
        if (respawnPoint == null) Debug.LogError($"{name}: no respawn point assigned.", this);
    }

    private void OnTriggerEnter(Collider other) => Handle(other);
    // Stay as well: an enemy still in its invulnerability window when it entered is caught on a later frame.
    private void OnTriggerStay(Collider other) => Handle(other);

    private void Handle(Collider other)
    {
        var player = other.GetComponentInParent<PlayerController>();
        if (player != null)
        {
            RecoverPlayer(player);
            return;
        }
        if (killEnemies && other.GetComponentInParent<EnemyHealth>() is EnemyHealth enemy && !enemy.IsDead)
            enemy.TakeDamage(DamageInfo.FromEnvironment(enemy.CurrentHealth, gameObject, other.transform.position));
    }

    private void RecoverPlayer(PlayerController player)
    {
        if (respawnPoint == null || player.IsDead) return;
        if (Time.time - lastRecovery < SameFallSeconds) return;
        lastRecovery = Time.time;

        float total = fallDamage + (player.Health != null ? player.Health.MaxHealth * fallDamagePercent / 100f : 0f);
        if (total > 0f && player.Health != null && !player.Health.IsDead)
        {
            float damage = Mathf.Min(total, player.Health.CurrentHealth - 1f);
            if (damage > 0f) player.Health.TakeDamage(DamageInfo.FromEnvironment(damage, gameObject, player.transform.position));
        }

        Transform target = checkpoints != null && checkpoints.Current != null ? checkpoints.Current.SpawnPoint : respawnPoint;

        // A CharacterController overrides transform writes while enabled.
        var cc = player.GetComponent<CharacterController>();
        bool wasEnabled = cc != null && cc.enabled;
        if (cc != null) cc.enabled = false;
        player.transform.SetPositionAndRotation(target.position, Quaternion.Euler(0f, target.eulerAngles.y, 0f));
        if (cc != null) cc.enabled = wasEnabled;
        // Nothing of the fall carries on: leftover knockback could push the player straight back in.
        if (player.Combo != null) player.Combo.CancelCombo();
        if (player.Knockback != null) player.Knockback.Clear();
        if (player.Hover != null) player.Hover.ForceStop();
        player.Jump.ResetVertical();
        player.Movement.ResetVelocity();
    }

    private void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = new Color(1f, 0.15f, 0.15f, 0.3f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(box.center, box.size);
        Gizmos.matrix = Matrix4x4.identity;
        if (respawnPoint != null) Gizmos.DrawLine(transform.position, respawnPoint.position);
    }
}
