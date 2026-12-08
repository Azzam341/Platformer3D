using System;
using UnityEngine;

/// <summary>
/// One sound event: a few clip variants, volume, random pitch range and a cooldown that stops the same cue
/// from machine-gunning (several triggers in one frame, rapid contacts). Plays as a one-shot on the AudioSource
/// it is given, so pause (AudioListener.pause) and scene changes behave like every other AudioSource.
/// The cooldown runs on game time, so it does not expire while the game is paused.
/// </summary>
[Serializable]
public class SoundCue
{
    public AudioClip[] clips = Array.Empty<AudioClip>();
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("Random pitch range (x = min, y = max).")]
    public Vector2 pitch = new Vector2(0.95f, 1.05f);
    [Tooltip("Minimum seconds between two plays of this cue.")]
    [Min(0f)] public float cooldown = 0.05f;

    [NonSerialized] private float lastPlayTime = float.NegativeInfinity;
    [NonSerialized] private int lastIndex = -1;

    public bool HasClips => clips != null && clips.Length > 0;

    /// <summary>Plays a variant (never the same one twice in a row). Returns false if on cooldown or empty.</summary>
    public bool Play(AudioSource source, float volumeScale = 1f)
    {
        if (source == null || !HasClips || !source.isActiveAndEnabled) return false;
        float now = Time.time;
        if (now - lastPlayTime < cooldown) return false;

        int index = clips.Length == 1 ? 0 : UnityEngine.Random.Range(0, clips.Length);
        if (clips.Length > 1 && index == lastIndex) index = (index + 1) % clips.Length;
        AudioClip clip = clips[index];
        if (clip == null) return false;

        lastPlayTime = now;
        lastIndex = index;
        source.pitch = UnityEngine.Random.Range(Mathf.Min(pitch.x, pitch.y), Mathf.Max(pitch.x, pitch.y));
        source.PlayOneShot(clip, Mathf.Clamp01(volume * volumeScale));
        return true;
    }
}
