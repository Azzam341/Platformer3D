using UnityEngine;

/// <summary>
/// Starts one specific <see cref="EncounterController"/> when the player enters this trigger volume while the
/// encounter is idle. It stays armed: after a respawn resets the encounter, walking in starts it again.
/// Place it far enough inside the arena that the player is well past the entrance barrier when it forms.
/// A kinematic Rigidbody is expected on the same object so CharacterController entry always raises trigger events.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class EncounterTrigger : MonoBehaviour
{
    [SerializeField] private EncounterController encounter;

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

    private void OnTriggerEnter(Collider other)
    {
        if (encounter == null) return;
        if (!other.CompareTag("Player") && !other.transform.root.CompareTag("Player")) return;
        if (other.GetComponentInParent<PlayerHealth>() is PlayerHealth health && health.IsDead) return;
        if (encounter.CurrentState == EncounterController.State.Idle) encounter.StartEncounter();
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
