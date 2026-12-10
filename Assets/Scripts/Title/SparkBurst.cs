using UnityEngine;

/// <summary>
/// A severed cable that spits sparks now and then: at random intervals it emits a burst from its particle system,
/// flashes a light that fades out quickly and plays a crackle. Unscaled time, so it also runs under a paused menu.
/// </summary>
public class SparkBurst : MonoBehaviour
{
    [SerializeField] private ParticleSystem sparks;
    [SerializeField] private Light flash;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip crackle;
    [SerializeField, Range(0f, 1f)] private float volume = 0.5f;
    [SerializeField, Min(0.2f)] private float minInterval = 2.5f;
    [SerializeField, Min(0.2f)] private float maxInterval = 7f;
    [SerializeField, Range(1, 200)] private int minCount = 12;
    [SerializeField, Range(1, 200)] private int maxCount = 40;
    [SerializeField, Range(0f, 20f)] private float flashIntensity = 6f;
    [SerializeField, Range(0.02f, 1f)] private float flashFade = 0.25f;

    private float next, flashStart = -10f;

    private void OnEnable()
    {
        next = Time.unscaledTime + Random.Range(0.8f, minInterval);
        if (flash != null) flash.intensity = 0f;
    }

    private void Update()
    {
        float t = Time.unscaledTime;
        if (t >= next)
        {
            next = t + Random.Range(minInterval, maxInterval);
            // Often a double crackle: a second, smaller burst right after the first.
            if (Random.value < 0.35f) next = t + Random.Range(0.12f, 0.3f);
            Fire();
        }
        if (flash != null)
        {
            float k = Mathf.Clamp01(1f - (t - flashStart) / flashFade);
            flash.intensity = flashIntensity * k * k;
            flash.enabled = k > 0f;
        }
    }

    private void Fire()
    {
        if (sparks != null) sparks.Emit(Random.Range(minCount, maxCount + 1));
        flashStart = Time.unscaledTime;
        if (audioSource != null && crackle != null)
        {
            audioSource.pitch = Random.Range(0.85f, 1.2f);
            audioSource.PlayOneShot(crackle, volume * Random.Range(0.6f, 1f));
        }
    }
}
