using System;
using UnityEngine;

/// <summary>
/// One timed beat of a comic page. A cue starts <see cref="at"/> seconds after its page starts and
///   • <see cref="Bind"/>: is prepared once when the sequence is built (creates its text element, finds its panel,
///     works out where a move starts from);
///   • <see cref="Apply"/>: sets the visual state for "t seconds after my start". It is called every frame for every
///     cue that has started, in start order, so the picture is a pure function of the sequence time: seeking, skipping
///     and frame drops can never desynchronise anything;
///   • <see cref="Trigger"/>: runs once when playback crosses the start (sounds, story events). A sound-effect word
///     plays its sound in Trigger and draws its word from Apply(t = 0) in the same frame, so word and sound always
///     appear together.
/// New cue types are new subclasses; the player needs no changes.
/// </summary>
[Serializable]
public abstract class ComicCue
{
    [Tooltip("Seconds after the page starts.")]
    [Min(0f)] public float at;

    /// <summary>Start time in the whole sequence (set when the sequence is built).</summary>
    [NonSerialized] public float start;
    /// <summary>Index of the page this cue belongs to.</summary>
    [NonSerialized] public int page;

    /// <summary>Seconds the cue animates for (informational; Apply is called for as long as the page is shown).</summary>
    public virtual float Duration => 0f;
    /// <summary>True for cues whose Trigger must still run when Skip jumps over them (story events).</summary>
    public virtual bool TriggersWhenSkipped => false;

    public virtual void Bind(ComicRuntime rt) { }
    public virtual void Apply(ComicRuntime rt, float t) { }
    public virtual void Trigger(ComicRuntime rt) { }

    protected static float Progress(float t, float duration) => duration <= 0f ? 1f : Mathf.Clamp01(t / duration);
}
