using System;
using UnityEngine;

/// <summary>
/// The player's lives for one level. <see cref="GameStateManager"/> takes a life when the player dies: while lives
/// remain the player respawns at the current checkpoint (<see cref="CheckpointManager"/>); losing the last life
/// opens Game Over. Lives belong to the level scene, so restarting the level starts again with the full count.
/// </summary>
public class PlayerLives : MonoBehaviour
{
    [Tooltip("Lives at the start of the level. Each death costs one; the last one ends the run (Game Over).")]
    [SerializeField, Range(1, 9)] private int startingLives = 3;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private int lives;
    [SerializeField, ReadOnly] private bool awaitingRespawn;

    public int StartingLives => startingLives;
    public int Lives => lives;

    /// <summary>(livesNow, livesBefore) — raised when a life is lost.</summary>
    public event Action<int, int> LivesChanged;

    private void Awake() => lives = startingLives;

    /// <summary>
    /// Takes one life for a death. Only one life is taken per death: further calls before
    /// <see cref="NotifyRespawned"/> are ignored. Returns true if lives remain (respawn), false if none (Game Over).
    /// </summary>
    public bool LoseLife()
    {
        if (awaitingRespawn) return lives > 0;
        awaitingRespawn = true;
        int before = lives;
        lives = Mathf.Max(0, lives - 1);
        LivesChanged?.Invoke(lives, before);
        return lives > 0;
    }

    /// <summary>The player is alive again: the next death may take another life.</summary>
    public void NotifyRespawned() => awaitingRespawn = false;

    private void OnValidate()
    {
        if (!Application.isPlaying) lives = startingLives;
    }
}
