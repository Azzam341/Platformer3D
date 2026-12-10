using UnityEngine;

/// <summary>
/// Makes a light (and optionally an emissive renderer) misbehave like damaged lab hardware:
///   Flicker — a restless buzz around the base intensity;
///   Pulse   — a slow, even throb (warning lights);
///   Fault   — steady, with short stuttering drop-outs at random intervals.
/// Optional spin turns the object around its local up axis (a rotating alarm beacon). Unscaled time.
/// </summary>
public class LightFlicker : MonoBehaviour
{
    public enum Mode { Flicker, Pulse, Fault }

    [SerializeField] private Mode mode = Mode.Flicker;
    [Tooltip("Found on this object if empty.")]
    [SerializeField] private Light target;
    [Tooltip("Optional: an emissive material whose colour follows the light (its _BaseColor / _EmissionColor).")]
    [SerializeField] private Renderer emissive;
    [SerializeField, Range(0f, 1f)] private float amount = 0.35f;
    [SerializeField, Range(0.05f, 20f)] private float speed = 6f;
    [Tooltip("Fault mode: average seconds between drop-outs.")]
    [SerializeField, Range(0.5f, 20f)] private float faultInterval = 4f;
    [Tooltip("Degrees per second around the local up axis (0 = no spin).")]
    [SerializeField] private float spin;

    private float baseIntensity;
    private Color baseEmission;
    private string emissionProperty;
    private MaterialPropertyBlock block;
    private float seed, nextFault, faultEnd;

    private void Awake()
    {
        if (target == null) target = GetComponent<Light>();
        if (target != null) baseIntensity = target.intensity;
        seed = Random.value * 100f;
        nextFault = Time.unscaledTime + Random.Range(0.5f, faultInterval * 2f);
        if (emissive != null && emissive.sharedMaterial != null)
        {
            var m = emissive.sharedMaterial;
            emissionProperty = m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION") ? "_EmissionColor" : m.HasProperty("_BaseColor") ? "_BaseColor" : null;
            if (emissionProperty != null) baseEmission = m.GetColor(emissionProperty);
            block = new MaterialPropertyBlock();
        }
    }

    private void Update()
    {
        float t = Time.unscaledTime;
        float k = 1f;
        switch (mode)
        {
            case Mode.Flicker:
                k = 1f - amount * Mathf.PerlinNoise(seed, t * speed) * (0.6f + 0.4f * Mathf.PerlinNoise(t * speed * 3.1f, seed));
                break;
            case Mode.Pulse:
                k = 1f - amount * (0.5f + 0.5f * Mathf.Sin(t * speed + seed));
                break;
            case Mode.Fault:
                if (t >= nextFault)
                {
                    faultEnd = t + Random.Range(0.08f, 0.45f);
                    nextFault = t + Random.Range(faultInterval * 0.5f, faultInterval * 1.5f);
                }
                k = t < faultEnd ? (Mathf.PerlinNoise(t * 40f, seed) > 0.5f ? 1f : 1f - amount) : 1f - amount * 0.08f * Mathf.PerlinNoise(seed, t * speed);
                break;
        }
        if (target != null) target.intensity = baseIntensity * k;
        if (block != null && emissionProperty != null)
        {
            emissive.GetPropertyBlock(block);
            block.SetColor(emissionProperty, baseEmission * k);
            emissive.SetPropertyBlock(block);
        }
        if (spin != 0f) transform.Rotate(0f, spin * Time.unscaledDeltaTime, 0f, Space.Self);
    }
}
