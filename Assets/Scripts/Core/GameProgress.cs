using System;
using UnityEngine;

/// <summary>
/// Story progress that has to survive quitting the game: which story sequences the player has already seen, which
/// progression unlocks they have earned (the gun, found in the Chapter 01 intro) and, for the level select, which
/// levels they have reached and finished, with their best times. Stored in PlayerPrefs, which
/// works the same on PC, Android and WebGL (the browser keeps it in IndexedDB).
///
/// Per-run data that is not saved (deaths in the current attempt) lives in <see cref="LevelSession"/>.
/// For development, the Editor menu Platformer3D/Story resets these flags.
/// </summary>
public static class GameProgress
{
    private const string GunKey = "progress.gun_unlocked";
    private const string SeenPrefix = "story.seen.";

    /// <summary>Raised when the gun is unlocked for the first time.</summary>
    public static event Action GunUnlockedChanged;

    /// <summary>True once the player has found the gun (Chapter 01 intro).</summary>
    public static bool GunUnlocked => PlayerPrefs.GetInt(GunKey, 0) == 1;

    /// <summary>Unlocks the gun for good. Safe to call more than once.</summary>
    public static void UnlockGun()
    {
        if (GunUnlocked) return;
        PlayerPrefs.SetInt(GunKey, 1);
        PlayerPrefs.Save();
        GunUnlockedChanged?.Invoke();
    }

    /// <summary>True if the story sequence <paramref name="id"/> was played to the end (or skipped) before.</summary>
    public static bool HasSeen(string id) => !string.IsNullOrEmpty(id) && PlayerPrefs.GetInt(SeenPrefix + id, 0) == 1;

    /// <summary>Remembers that the story sequence <paramref name="id"/> has been seen, so it is not shown again.</summary>
    public static void MarkSeen(string id)
    {
        if (string.IsNullOrEmpty(id) || HasSeen(id)) return;
        PlayerPrefs.SetInt(SeenPrefix + id, 1);
        PlayerPrefs.Save();
    }

    /// <summary>Forgets that <paramref name="id"/> was seen: it plays again the next time its level starts.</summary>
    public static void ForgetSeen(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        PlayerPrefs.DeleteKey(SeenPrefix + id);
        PlayerPrefs.Save();
    }

    // ---- Levels (level select, 2026-12-15) ----------------------------------------------------------

    private const string ReachedPrefix = "progress.reached.";
    private const string ClearedPrefix = "progress.cleared.";
    private const string BestPrefix = "progress.best.";

    /// <summary>True once the level scene <paramref name="scene"/> has been started at least once.</summary>
    public static bool HasReached(string scene) => !string.IsNullOrEmpty(scene) && PlayerPrefs.GetInt(ReachedPrefix + scene, 0) == 1;

    /// <summary>True once <paramref name="scene"/> has been finished (results screen, or its exit into the next level).</summary>
    public static bool HasCleared(string scene) => !string.IsNullOrEmpty(scene) && PlayerPrefs.GetInt(ClearedPrefix + scene, 0) == 1;

    /// <summary>Fastest finishing time of <paramref name="scene"/> in seconds, or a negative value if never finished.</summary>
    public static float BestTime(string scene) => string.IsNullOrEmpty(scene) ? -1f : PlayerPrefs.GetFloat(BestPrefix + scene, -1f);

    /// <summary>Remembers that <paramref name="scene"/> has been reached (it opens in the level select).</summary>
    public static void MarkReached(string scene)
    {
        if (string.IsNullOrEmpty(scene) || HasReached(scene)) return;
        PlayerPrefs.SetInt(ReachedPrefix + scene, 1);
        PlayerPrefs.Save();
    }

    /// <summary>Remembers that <paramref name="scene"/> was finished in <paramref name="seconds"/> (kept if it is the best time).</summary>
    public static void MarkCleared(string scene, float seconds)
    {
        if (string.IsNullOrEmpty(scene)) return;
        PlayerPrefs.SetInt(ReachedPrefix + scene, 1);
        PlayerPrefs.SetInt(ClearedPrefix + scene, 1);
        float best = BestTime(scene);
        if (seconds > 0f && (best < 0f || seconds < best)) PlayerPrefs.SetFloat(BestPrefix + scene, seconds);
        PlayerPrefs.Save();
    }

    private const string DistancePrefix = "progress.distance.";

    /// <summary>Longest distance ridden in an endless level (the motorcycle chase), or 0.</summary>
    public static float BestDistance(string scene) => string.IsNullOrEmpty(scene) ? 0f : PlayerPrefs.GetFloat(DistancePrefix + scene, 0f);

    /// <summary>Keeps <paramref name="metres"/> if it beats the best distance of <paramref name="scene"/>.</summary>
    public static void RecordDistance(string scene, float metres)
    {
        if (string.IsNullOrEmpty(scene) || metres <= BestDistance(scene)) return;
        PlayerPrefs.SetFloat(DistancePrefix + scene, metres);
        PlayerPrefs.Save();
    }

    /// <summary>Forgets reached / cleared / best time for the listed level scenes (development reset).</summary>
    public static void ResetLevels(params string[] scenes)
    {
        if (scenes == null) return;
        foreach (var s in scenes)
        {
            if (string.IsNullOrEmpty(s)) continue;
            PlayerPrefs.DeleteKey(ReachedPrefix + s);
            PlayerPrefs.DeleteKey(ClearedPrefix + s);
            PlayerPrefs.DeleteKey(BestPrefix + s);
            PlayerPrefs.DeleteKey(DistancePrefix + s);
        }
        PlayerPrefs.Save();
    }

    /// <summary>Removes the gun unlock and every listed seen flag (development reset).</summary>
    public static void ResetAll(params string[] storyIds)
    {
        PlayerPrefs.DeleteKey(GunKey);
        if (storyIds != null) foreach (var id in storyIds) if (!string.IsNullOrEmpty(id)) PlayerPrefs.DeleteKey(SeenPrefix + id);
        PlayerPrefs.Save();
    }
}
