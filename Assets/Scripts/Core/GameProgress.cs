using System;
using UnityEngine;

/// <summary>
/// Story progress that has to survive quitting the game: which story sequences the player has already seen and
/// which progression unlocks they have earned (the gun, found in the Chapter 01 intro). Stored in PlayerPrefs, which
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

    /// <summary>Removes the gun unlock and every listed seen flag (development reset).</summary>
    public static void ResetAll(params string[] storyIds)
    {
        PlayerPrefs.DeleteKey(GunKey);
        if (storyIds != null) foreach (var id in storyIds) if (!string.IsNullOrEmpty(id)) PlayerPrefs.DeleteKey(SeenPrefix + id);
        PlayerPrefs.Save();
    }
}
