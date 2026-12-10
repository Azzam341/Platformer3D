using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A comic story sequence (a chapter intro, a discovery, a boss introduction): pages of panels, each with a timeline of
/// cues: panel entrances, reveals, captions, sound-effect words with their sounds, camera moves, shakes, flashes and
/// story events. Played by <see cref="ComicPlayer"/>. Everything is data, so new sequences need no new code.
/// </summary>
[CreateAssetMenu(fileName = "ComicSequence", menuName = "Platformer3D/Story/Comic Sequence")]
public class ComicSequence : ScriptableObject
{
    [Tooltip("Stable id, used to remember that the player has seen the sequence.")]
    public string sequenceId = "sequence";
    public ComicTheme theme;
    [Tooltip("Screen colour around the page (letterbox) and behind it.")]
    public Color backdrop = Color.black;
    [Tooltip("Seconds of black before the first page starts (the scene finishes loading behind it).")]
    [Min(0f)] public float startDelay = 0.5f;
    [Tooltip("Marker cue that Skip jumps to. Every story event before it still fires (marked as skipped). Empty = the end.")]
    public string skipMarker = "skip";
    public List<ComicPage> pages = new List<ComicPage>();
}
