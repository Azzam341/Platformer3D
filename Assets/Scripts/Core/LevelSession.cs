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

    // Frame in which the current run's scene was entered. Every object of one scene load wakes up in the same frame,
    // and a reload (Retry, Restart) happens in a later frame, so this tells a run's first load from its reloads.
    private static int runStartFrame = -1;

    /// <summary>Starts a fresh run (New Game, Replay, Next Level).</summary>
    public static void Reset()
    {
        SceneName = null;
        Deaths = 0;
        runStartFrame = -1;
    }

    /// <summary>Called when a level scene starts. A different scene than last time starts a new run.</summary>
    public static void Enter(string sceneName)
    {
        if (SceneName == sceneName) return;
        SceneName = sceneName;
        Deaths = 0;
        runStartFrame = Time.frameCount;
    }

    /// <summary>
    /// True while <paramref name="sceneName"/> is being loaded as the start of a run (New Game from the title,
    /// Next Level, Replay), false when it was reloaded within the run (Retry, Restart). Safe to call from any
    /// Awake of the scene, before or after the level's own <see cref="Enter"/>.
    /// </summary>
    public static bool IsRunStart(string sceneName)
    {
        Enter(sceneName);
        return runStartFrame == Time.frameCount;
    }

    public static void RecordDeath() => Deaths++;

    // Enter Play Mode options may skip the domain reload: never carry a run over from a previous Play session.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Reset();
}
