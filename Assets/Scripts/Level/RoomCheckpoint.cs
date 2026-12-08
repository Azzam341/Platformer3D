using UnityEngine;

/// <summary>
/// One room of a level as a checkpoint. The trigger box covers the room's floor; the room becomes the current
/// checkpoint when the player is properly inside it (the player's position, not just their collider, inside the
/// box) and <see cref="CheckpointManager"/> accepts it: rooms only count going forward, and only once every
/// earlier room's encounters are complete, so a checkpoint can't be gained by bypassing a fight.
/// After a death the player respawns at <see cref="SpawnPoint"/> and this room's unfinished encounters restart.
/// A kinematic Rigidbody is expected on the same object so CharacterController entry always raises trigger events.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class RoomCheckpoint : MonoBehaviour
{
    [Tooltip("Position in the level's room sequence (1 = first room). Only higher numbers replace the current checkpoint.")]
    [SerializeField, Min(0)] private int order = 1;
    [Tooltip("Shown in the 'Checkpoint' notice.")]
    [SerializeField] private string roomName = "ZONE 1";
    [Tooltip("Where the player respawns (position and facing): the room's entrance.")]
    [SerializeField] private Transform spawnPoint;
    [Tooltip("This room's encounters: unfinished ones restart when the player respawns here.")]
    [SerializeField] private EncounterController[] encounters = System.Array.Empty<EncounterController>();
    [Tooltip("Found automatically if empty.")]
    [SerializeField] private CheckpointManager manager;

    [Header("Marker (optional)")]
    [Tooltip("Floor marker at the spawn point: dim until this room is the current checkpoint, then lit.")]
    [SerializeField] private Renderer marker;
    [SerializeField] private Color idleColor = new Color(0.5f, 0.6f, 0.7f, 0.25f);
    [SerializeField] private Color activeColor = new Color(0.3f, 1f, 0.8f, 0.85f);

    private BoxCollider box;
    private MaterialPropertyBlock block;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public int Order => order;
    public string RoomName => roomName;
    public Transform SpawnPoint => spawnPoint != null ? spawnPoint : transform;
    public EncounterController[] Encounters => encounters;

    private void Awake()
    {
        box = GetComponent<BoxCollider>();
        box.isTrigger = true;
        if (manager == null) manager = FindAnyObjectByType<CheckpointManager>();
        SetMarker(false);
    }

    private void OnTriggerStay(Collider other)
    {
        if (manager == null || manager.Current == this) return;
        var player = other.GetComponentInParent<PlayerController>();
        if (player == null || player.IsDead) return;
        // Brushing the box from outside (a doorway edge, a jump past it) doesn't count: the player must be inside.
        if (!box.bounds.Contains(player.transform.position + Vector3.up * 0.1f)) return;
        manager.TryRegister(this);
    }

    /// <summary>Lights or dims the floor marker (called by <see cref="CheckpointManager"/>).</summary>
    public void SetMarker(bool active)
    {
        if (marker == null) return;
        block ??= new MaterialPropertyBlock();
        marker.GetPropertyBlock(block);
        block.SetColor(BaseColorId, active ? activeColor : idleColor);
        marker.SetPropertyBlock(block);
    }

    private void OnDrawGizmos()
    {
        var b = GetComponent<BoxCollider>();
        if (b == null) return;
        Gizmos.color = new Color(0.3f, 1f, 0.8f, 0.25f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(b.center, b.size);
        Gizmos.matrix = Matrix4x4.identity;
        if (spawnPoint != null)
        {
            Gizmos.DrawSphere(spawnPoint.position + Vector3.up * 0.2f, 0.3f);
            Gizmos.DrawRay(spawnPoint.position + Vector3.up * 0.2f, spawnPoint.forward * 1.5f);
        }
    }
}
