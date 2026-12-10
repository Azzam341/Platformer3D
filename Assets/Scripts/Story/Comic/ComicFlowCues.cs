using System;
using UnityEngine;

// Cues that talk to the game: story events, the skip target and revealing the game world behind the comic.

/// <summary>
/// Raises a story event that game code listens to through <see cref="ComicPlayer.StoryEvent"/> (for example
/// "WeaponActivated" unlocks the gun). Events marked Fire On Skip still fire, flagged as skipped, when Skip jumps
/// over them, so skipping never loses progression.
/// </summary>
[Serializable]
public class ComicEventCue : ComicCue
{
    public string eventId = "Event";
    public bool fireOnSkip = true;

    public override bool TriggersWhenSkipped => fireOnSkip;

    public override void Trigger(ComicRuntime rt) => rt.RaiseEvent(eventId, rt.Skipping);
}

/// <summary>A named point in time. The sequence's Skip Marker names the one Skip jumps to.</summary>
[Serializable]
public class ComicMarkerCue : ComicCue
{
    public string markerName = "skip";

    public override void Bind(ComicRuntime rt) => rt.SetMarker(markerName, start);
}

/// <summary>Fades the comic page and backdrop away, revealing the game world behind it (text on the screen layer stays).</summary>
[Serializable]
public class ComicRevealWorldCue : ComicCue
{
    [Min(0f)] public float duration = 1f;

    public override float Duration => duration;

    public override void Apply(ComicRuntime rt, float t)
    {
        float e = ComicEase.Apply(ComicEaseType.InOutQuad, Progress(t, duration));
        rt.worldCover = Mathf.Min(rt.worldCover, 1f - e);
    }
}
