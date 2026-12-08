using System;
using UnityEngine;

/// <summary>
/// A short pooled effect (for example a bolt impact: sparks, a flash and a sound). <see cref="Play"/> places it,
/// restarts its particle systems and sound, and after <see cref="duration"/> it hands itself back to its pool.
/// </summary>
public class PooledEffect : MonoBehaviour
{
    [SerializeField] private ParticleSystem[] particles = Array.Empty<ParticleSystem>();
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip[] clips = Array.Empty<AudioClip>();
    [SerializeField, Range(0.5f, 1.5f)] private float pitchMin = 0.92f;
    [SerializeField, Range(0.5f, 1.5f)] private float pitchMax = 1.08f;
    [Tooltip("Seconds until the effect returns to its pool.")]
    [SerializeField, Range(0.05f, 3f)] private float duration = 0.5f;

    private Action<PooledEffect> release;
    private float timeLeft;

    public void Play(Vector3 position, Vector3 normal, Action<PooledEffect> onRelease)
    {
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : Vector3.up));
        release = onRelease;
        timeLeft = duration;
        foreach (var p in particles)
        {
            if (p == null) continue;
            p.Clear(true); // nothing left over from the previous use
            p.Play(true);
        }
        if (audioSource != null && clips.Length > 0)
        {
            audioSource.pitch = UnityEngine.Random.Range(pitchMin, pitchMax);
            audioSource.PlayOneShot(clips[UnityEngine.Random.Range(0, clips.Length)]);
        }
    }

    private void Update()
    {
        if (release == null) return;
        timeLeft -= Time.deltaTime;
        if (timeLeft > 0f) return;
        var r = release;
        release = null;
        r(this);
    }

    /// <summary>Called by the pool when the effect goes back.</summary>
    public void ResetForPool()
    {
        release = null;
        foreach (var p in particles) if (p != null) p.Clear(true);
    }
}
