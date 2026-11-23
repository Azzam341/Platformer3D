using UnityEngine;

/// <summary>
/// Thin, null-safe AudioSource wrapper for enemy sounds: <see cref="Play"/> does nothing without a clip
/// or source, and adds a small random pitch change so repeated sounds do not sound identical.
/// </summary>
public class EnemySfx : MonoBehaviour
{
    [Tooltip("Source used for one-shots (3D). Empty = the AudioSource on this object; none = silent.")]
    [SerializeField] private AudioSource source;
    [Tooltip("Random pitch variation per sound: pitch = 1 +/- this.")]
    [SerializeField, Range(0f, 0.5f)] private float pitchJitter = 0.08f;
    [Tooltip("Master volume multiplier for sounds played through this component.")]
    [SerializeField, Range(0f, 1f)] private float volume = 1f;

    private void Awake()
    {
        if (source == null) TryGetComponent(out source);
    }

    /// <summary>Plays <paramref name="clip"/> once. Safe to call with a null clip or without an AudioSource.</summary>
    public void Play(AudioClip clip, float volumeScale = 1f)
    {
        if (clip == null || source == null) return;
        source.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        source.PlayOneShot(clip, volume * volumeScale);
    }
}
