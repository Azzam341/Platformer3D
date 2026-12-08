using UnityEngine;

/// <summary>
/// Run data that has to survive a scene reload: the number of deaths since the level was started from a
/// menu. Retry and Restart reload the level scene and keep the count; New Game, Replay and Next Level start
/// a fresh run with <see cref="Reset"/>. Nothing here is saved to disk.
/// </summary>
public static class LevelSession
{
    /// <summary>Scene the current run belongs to (null before the first level loads).</summary>
    public static string SceneName { get; private set; }
    /// <summary>Player deaths in the current run.</summary>
    public static int Deaths { get; private set; }

    /// <summary>Starts a fresh run (New Game, Replay, Next Level).</summary>
    public static void Reset()
    {
        SceneName = null;
        Deaths = 0;
    }

    /// <summary>Called when a level scene starts. A different scene than last time starts a new run.</summary>
    public static void Enter(string sceneName)
    {
        if (SceneName == sceneName) return;
        SceneName = sceneName;
        Deaths = 0;
    }

    public static void RecordDeath() => Deaths++;

    // Enter Play Mode options may skip the domain reload: never carry a run over from a previous Play session.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Reset();
}
