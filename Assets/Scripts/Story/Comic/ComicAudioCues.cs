using System;
using UnityEngine;

// Sound cues. A sound that belongs to a visible word lives in ComicWordCue; these are for sounds without a word
// (an alarm starting with its banner, footsteps under a running panel) and for ambience beds.

/// <summary>Plays a one-shot sound for an on-screen action that has no word.</summary>
[Serializable]
public class ComicSoundCue : ComicCue
{
    public AudioClip clip;
    [Range(0f, 1f)] public float volume = 1f;
    [Range(0.5f, 2f)] public float pitch = 1f;

    public override void Trigger(ComicRuntime rt) => rt.PlayOneShot(clip, volume, pitch);
}

/// <summary>
/// Sets the ambience loop of a channel (0 = room tone / environment, 1 = alarms). The previous loop of the channel
/// crossfades out over Fade seconds. An empty clip fades the channel to silence. Evaluated from the timeline, so
/// skipping lands on the right ambience.
/// </summary>
[Serializable]
public class ComicAmbienceCue : ComicCue
{
    [Range(0, 1)] public int channel;
    public AudioClip clip;
    [Range(0f, 1f)] public float volume = 0.5f;
    [Min(0f)] public float fade = 1.5f;
    [NonSerialized] public int sourceIndex;

    public override float Duration => fade;

    public override void Bind(ComicRuntime rt) => rt.RegisterAmbience(this);
}
