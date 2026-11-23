using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Flashes the enemy's renderers when its health takes damage, using a MaterialPropertyBlock so shared
/// materials are never modified. Sets both _BaseColor and _EmissionColor (properties a shader lacks are
/// ignored, so it also works with Platformer/Vertex Color Lit). Other tint effects such as
/// <see cref="EnemyTelegraph"/> check <see cref="IsFlashing"/> and yield while it is on.
/// </summary>
public class EnemyHitFlash : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Tooltip("Health to listen to. Empty = the Health on this object.")]
    [SerializeField] private Health health;
    [Tooltip("Renderers to flash. Empty = every child renderer except particles, trails, lines and UI canvases.")]
    [SerializeField] private Renderer[] renderers;
    [Tooltip("Flash colour.")]
    [SerializeField] private Color flashColor = Color.white;
    [Tooltip("Seconds the flash lasts.")]
    [SerializeField, Range(0.02f, 0.5f)] private float flashDuration = 0.1f;
    [Tooltip("Multiplier on the flash colour used for emission (HDR glow).")]
    [SerializeField, Range(0f, 5f)] private float emissionBoost = 1f;

    public bool IsFlashing => timeLeft > 0f;

    private MaterialPropertyBlock block;
    private float timeLeft;

    /// <summary>
    /// Collects the renderers worth tinting under <paramref name="root"/>: skips particle, trail and line
    /// renderers and anything inside a Canvas (health bars). Shared with <see cref="EnemyTelegraph"/>.
    /// </summary>
    public static Renderer[] CollectTintRenderers(Transform root)
    {
        var result = new List<Renderer>();
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (r.GetComponentInParent<Canvas>() != null) continue;
            result.Add(r);
        }
        return result.ToArray();
    }

    private void Awake()
    {
        block = new MaterialPropertyBlock(); // never in a field initializer
        if (health == null) TryGetComponent(out health);
        if (renderers == null || renderers.Length == 0) renderers = CollectTintRenderers(transform);
    }

    private void OnEnable()
    {
        if (health != null) health.Damaged += OnDamaged;
    }

    private void OnDisable()
    {
        if (health != null) health.Damaged -= OnDamaged;
        if (timeLeft > 0f) EndFlash();
    }

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        timeLeft = flashDuration;
        block.Clear();
        block.SetColor(BaseColorId, flashColor);
        block.SetColor(EmissionColorId, flashColor * emissionBoost);
        foreach (Renderer r in renderers)
            if (r != null) r.SetPropertyBlock(block);
    }

    private void Update()
    {
        if (timeLeft <= 0f) return;
        timeLeft -= Time.deltaTime;
        if (timeLeft <= 0f) EndFlash();
    }

    private void EndFlash()
    {
        timeLeft = 0f;
        foreach (Renderer r in renderers)
            if (r != null) r.SetPropertyBlock(null); // back to the material's own values
    }
}
