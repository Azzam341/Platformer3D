/// <summary>High-level state of a gameplay scene. Owned by <see cref="GameStateManager"/>.</summary>
public enum GameState
{
    /// <summary>Normal play. Time runs, player input is live.</summary>
    Playing,
    /// <summary>Pause menu open. Time scale 0, gameplay input gated off.</summary>
    Paused,
    /// <summary>Player died and the Game Over screen is open. Time scale 0.</summary>
    GameOver,
    /// <summary>Level completed and the results screen is open. Time scale 0.</summary>
    Victory,
}
