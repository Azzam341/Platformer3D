using UnityEngine;

/// <summary>
/// Starts one specific <see cref="EncounterController"/> when the player enters this trigger volume while the
/// encounter is idle. It stays armed: after a respawn resets the encounter, walking in starts it again.
/// Place it far enough inside the arena that the player is well past the entrance barrier when it forms.
/// Optionally it waits for other encounters to be complete first (<see cref="requiredComplete"/>), e.g. so a
/// fight doesn't start while a turret covering its approach is still shooting; the encounter then starts as soon
/// as the requirement is met while the player is still inside the volume.
/// A kinematic Rigidbody is expected on the same object so CharacterController entry always raises trigger events.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class EncounterTrigger : MonoBehaviour
{
    [SerializeField] private EncounterController encounter;
    [Tooltip("Only start once all of these encounters are complete. Empty = no condition (the usual case).")]
    [SerializeField] private EncounterController[] requiredComplete = System.Array.Empty<EncounterController>();

    private void Awake()
    {
        var box = GetComponent<BoxCollider>();
        if (!box.isTrigger)
        {
            Debug.LogWarning($"{name}: EncounterTrigger collider must be a trigger; fixing at runtime.", this);
            box.isTrigger = true;
        }
        if (encounter == null) Debug.LogError($"{name}: no EncounterController assigned.", this);
    }

    private void OnTriggerEnter(Collider other) => TryStart(other);

    // Only needed with a requirement: the player may already be inside when it is met.
    private void OnTriggerStay(Collider other)
    {
        if (requiredComplete.Length > 0) TryStart(other);
    }

    private void TryStart(Collider other)
    {
        if (encounter == null || encounter.CurrentState != EncounterController.State.Idle) return;
        if (!other.CompareTag("Player") && !other.transform.root.CompareTag("Player")) return;
        if (other.GetComponentInParent<PlayerHealth>() is PlayerHealth health && health.IsDead) return;
        foreach (var r in requiredComplete) if (r != null && !r.IsComplete) return;
        encounter.StartEncounter();
    }

    private void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.35f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(box.center, box.size);
    }
}
