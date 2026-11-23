using UnityEngine;

/// <summary>
/// Warning pulse shown before an enemy attack: pulses the emission colour of its renderers (through a
/// MaterialPropertyBlock), optionally pulses a Light, and plays a warning sound once on <see cref="Begin"/>.
/// Presentation components call Begin/End; the pulse speeds up as the telegraph nears its end.
/// Needs a material with emission enabled to be visible on meshes (the Light works regardless).
/// </summary>
public class EnemyTelegraph : MonoBehaviour
{
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Header("Renderers")]
    [Tooltip("Renderers to pulse. Empty = every child renderer except particles, trails, lines and UI canvases.")]
    [SerializeField] private Renderer[] renderers;
    [Tooltip("Emission colour at the low point of the pulse (black = no glow).")]
    [SerializeField, ColorUsage(false, true)] private Color idleColor = Color.black;
    [Tooltip("Emission colour at the peak of the pulse.")]
    [SerializeField, ColorUsage(false, true)] private Color warningColor = new Color(3f, 0.15f, 0.1f);

    [Header("Pulse")]
    [Tooltip("Pulses per second at the start of the telegraph.")]
    [SerializeField, Range(0.5f, 12f)] private float pulseFrequency = 3f;
    [Tooltip("Pulse speed multiplier reached at the end of the telegraph (1 = constant speed).")]
    [SerializeField, Range(1f, 4f)] private float endSpeedUp = 2f;

    [Header("Light (optional)")]
    [Tooltip("Light to pulse (e.g. the turret status light). Its colour and intensity are restored by End().")]
    [SerializeField] private Light pulseLight;
    [Tooltip("Light colour during the telegraph.")]
    [SerializeField] private Color lightColor = new Color(1f, 0.1f, 0.05f);
    [Tooltip("Light intensity at the low point of the pulse.")]
    [SerializeField, Min(0f)] private float lightMinIntensity = 0.5f;
    [Tooltip("Light intensity at the peak of the pulse.")]
    [SerializeField, Min(0f)] private float lightMaxIntensity = 4f;

    [Header("Audio (optional)")]
    [Tooltip("Played once when the telegraph begins.")]
    [SerializeField] private AudioClip warningClip;
    [Tooltip("Sound player. Empty = the EnemySfx on this object.")]
    [SerializeField] private EnemySfx sfx;

    public bool IsActive { get; private set; }
    /// <summary>0..1 progress through the duration passed to <see cref="Begin"/>.</summary>
    public float Progress { get; private set; }
    /// <summary>True when this component controls a Light, so other scripts should leave that light alone.</summary>
    public bool DrivesLight => pulseLight != null;

    private MaterialPropertyBlock block;
    private EnemyHitFlash hitFlash;
    private float duration, elapsed, phase;
    private Color savedLightColor;
    private float savedLightIntensity;

    private void Awake()
    {
        block = new MaterialPropertyBlock(); // never in a field initializer
        if (sfx == null) TryGetComponent(out sfx);
        TryGetComponent(out hitFlash);
        if (renderers == null || renderers.Length == 0) renderers = EnemyHitFlash.CollectTintRenderers(transform);
    }

    private void OnDisable()
    {
        if (IsActive) End();
    }

    /// <summary>Starts pulsing for <paramref name="duration"/> seconds (it keeps pulsing until <see cref="End"/>).</summary>
    public void Begin(float duration)
    {
        if (IsActive) End();
        IsActive = true;
        this.duration = Mathf.Max(0.01f, duration);
        elapsed = 0f;
        phase = 0f;
        Progress = 0f;
        if (pulseLight != null)
        {
            savedLightColor = pulseLight.color;
            savedLightIntensity = pulseLight.intensity;
            pulseLight.color = lightColor;
        }
        if (sfx != null) sfx.Play(warningClip);
    }

    /// <summary>Stops pulsing and restores renderers and light.</summary>
    public void End()
    {
        if (!IsActive) return;
        IsActive = false;
        Progress = 0f;
        if (hitFlash == null || !hitFlash.IsFlashing) ClearRenderers();
        if (pulseLight != null)
        {
            pulseLight.color = savedLightColor;
            pulseLight.intensity = savedLightIntensity;
        }
    }

    private void Update()
    {
        if (!IsActive) return;
        float dt = Time.deltaTime;
        elapsed += dt;
        Progress = Mathf.Clamp01(elapsed / duration);

        phase += pulseFrequency * Mathf.Lerp(1f, endSpeedUp, Progress) * dt;
        float pulse = 0.5f + 0.5f * Mathf.Sin(phase * Mathf.PI * 2f);

        if (pulseLight != null) pulseLight.intensity = Mathf.Lerp(lightMinIntensity, lightMaxIntensity, pulse);

        // Yield to the hit flash; the pulse reapplies next frame.
        if (hitFlash != null && hitFlash.IsFlashing) return;
        block.Clear();
        block.SetColor(EmissionColorId, Color.Lerp(idleColor, warningColor, pulse));
        foreach (Renderer r in renderers)
            if (r != null) r.SetPropertyBlock(block);
    }

    private void ClearRenderers()
    {
        foreach (Renderer r in renderers)
            if (r != null) r.SetPropertyBlock(null);
    }
}
