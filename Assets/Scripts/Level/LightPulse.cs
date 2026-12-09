using UnityEngine;

/// <summary>
/// Pulses a light's intensity (and optionally spins it around world up), e.g. a red alarm beacon. Uses scaled
/// time, so it freezes with the game when a menu opens.
/// </summary>
[RequireComponent(typeof(Light))]
public class LightPulse : MonoBehaviour
{
    [SerializeField, Min(0f)] private float minIntensity = 0f;
    [SerializeField, Min(0f)] private float maxIntensity = 4f;
    [Tooltip("Pulses per second.")]
    [SerializeField, Range(0.05f, 5f)] private float frequency = 1.2f;
    [Tooltip("Degrees per second around world up (0 = no spin; use with a spot light for a rotating beacon).")]
    [SerializeField, Range(0f, 720f)] private float spinSpeed = 0f;

    private Light pulseLight;
    private float clock;

    private void Awake() => pulseLight = GetComponent<Light>();

    private void Update()
    {
        clock += Time.deltaTime;
        float k = 0.5f + 0.5f * Mathf.Sin(clock * frequency * Mathf.PI * 2f);
        pulseLight.intensity = Mathf.Lerp(minIntensity, maxIntensity, k * k);
        if (spinSpeed > 0f) transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
    }
}
