using UnityEngine;

/// <summary>
/// A room (trigger box) for <see cref="TutorialPrompts"/>: steps tied to this zone wait until the player has
/// entered it, and are skipped once the player has moved on to a later zone. Needs a trigger BoxCollider and,
/// because the player is a CharacterController, a kinematic Rigidbody on the same object.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class TutorialZone : MonoBehaviour
{
    private BoxCollider box;

    /// <summary>True once the player has been inside this zone.</summary>
    public bool Reached { get; private set; }

    private void Awake()
    {
        box = GetComponent<BoxCollider>();
        box.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!Reached && other.GetComponentInParent<PlayerController>() != null) Reached = true;
    }

    /// <summary>Also counts the player as arrived when standing inside at start (no enter event then).</summary>
    public bool Check(Vector3 playerPosition)
    {
        if (!Reached && box != null && box.bounds.Contains(playerPosition + Vector3.up * 0.5f)) Reached = true;
        return Reached;
    }

    private void OnDrawGizmos()
    {
        var b = GetComponent<BoxCollider>();
        if (b == null) return;
        Gizmos.color = new Color(0.35f, 0.85f, 1f, 0.35f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(b.center, b.size);
    }
}
