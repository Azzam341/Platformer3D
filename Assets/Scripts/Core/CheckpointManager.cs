using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tracks the level's current checkpoint (the last <see cref="RoomCheckpoint"/> the player legitimately entered)
/// and puts the player back there after a death. Progression rule: checkpoints only move forward, and a room only
/// becomes the checkpoint once every earlier room's encounters are complete. On respawn, the current room's
/// unfinished encounters (and any other encounter still running) are reset to their starting state; completed
/// rooms are never reset. With no room reached (or no rooms in the level) the player returns to where the level
/// started them.
/// </summary>
[DefaultExecutionOrder(-40)]
public class CheckpointManager : MonoBehaviour
{
    [Header("References (found automatically if empty)")]
    [SerializeField] private PlayerController player;
    [SerializeField] private ThirdPersonCamera cameraRig;

    [Header("Respawn")]
    [Tooltip("Seconds the player can't be hurt after respawning.")]
    [SerializeField, Range(0f, 5f)] private float respawnInvulnerability = 1.5f;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private RoomCheckpoint current;

    private readonly List<RoomCheckpoint> rooms = new List<RoomCheckpoint>();
    private EncounterController[] allEncounters = Array.Empty<EncounterController>();
    private Vector3 startPosition;
    private Quaternion startRotation;

    public RoomCheckpoint Current => current;

    /// <summary>Raised when a new room becomes the checkpoint.</summary>
    public event Action<RoomCheckpoint> CheckpointChanged;
    /// <summary>Raised after the player has been put back at the checkpoint.</summary>
    public event Action Respawned;

    private void Awake()
    {
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (cameraRig == null) cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        rooms.AddRange(FindObjectsByType<RoomCheckpoint>(FindObjectsInactive.Include));
        rooms.Sort((a, b) => a.Order.CompareTo(b.Order));
        allEncounters = FindObjectsByType<EncounterController>(FindObjectsInactive.Include);
        if (player != null)
        {
            startPosition = player.transform.position;
            startRotation = Quaternion.Euler(0f, player.transform.eulerAngles.y, 0f);
        }
    }

    /// <summary>
    /// Makes <paramref name="room"/> the checkpoint if the progression rule allows it: it lies further along than
    /// the current one, and every encounter in the rooms before it is complete. Returns true if accepted.
    /// </summary>
    public bool TryRegister(RoomCheckpoint room)
    {
        if (room == null || room == current) return false;
        if (current != null && room.Order <= current.Order) return false; // never backwards
        foreach (var r in rooms)
        {
            if (r.Order >= room.Order) break;
            foreach (var e in r.Encounters)
                if (e != null && !e.IsComplete) return false; // an earlier fight is unfinished: no skipping ahead
        }
        if (current != null) current.SetMarker(false);
        current = room;
        current.SetMarker(true);
        CheckpointChanged?.Invoke(room);
        return true;
    }

    /// <summary>Resets the unfinished encounters and puts the player back at the checkpoint, alive and at full health.</summary>
    public void RespawnPlayer()
    {
        // 1. Room state: restart the current room's unfinished fights; also anything else still running.
        var reset = new HashSet<EncounterController>();
        if (current != null)
            foreach (var e in current.Encounters)
                if (e != null && !e.IsComplete && e.ResetEncounter()) reset.Add(e);
        foreach (var e in allEncounters)
            if (e != null && !reset.Contains(e) && e.CurrentState == EncounterController.State.Active) e.ResetEncounter();

        if (player == null) return;

        // 2. Position: the room's entrance (or the level start).
        Vector3 position = current != null ? current.SpawnPoint.position : startPosition;
        Quaternion rotation = current != null ? Quaternion.Euler(0f, current.SpawnPoint.eulerAngles.y, 0f) : startRotation;
        var cc = player.GetComponent<CharacterController>();
        bool ccWasEnabled = cc != null && cc.enabled;
        if (cc != null) cc.enabled = false; // a CharacterController overrides transform writes while enabled
        player.transform.SetPositionAndRotation(position, rotation);
        if (cc != null) cc.enabled = ccWasEnabled;

        // 3. Player state: clear every effect of the death and of the fight before it.
        HitStop.Cancel();
        if (player.TryGetComponent(out PlayerDeathPose pose)) pose.Restore();
        if (player.Combo != null) player.Combo.CancelCombo();
        if (player.Knockback != null) player.Knockback.Clear();
        if (player.Hover != null) player.Hover.ForceStop();
        player.Jump.ResetVertical();
        player.Movement.ResetVelocity();
        if (player.Health != null)
        {
            player.Health.ResetHealth();
            player.Health.GrantInvulnerability(respawnInvulnerability);
        }
        player.Revive();
        player.transform.rotation = rotation; // the death pose may have tipped the body; stand it upright
        if (cameraRig != null) cameraRig.SnapBehindTarget();

        Respawned?.Invoke();
    }
}
