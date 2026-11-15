using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Visual feedback for <see cref="PlayerHealth"/>: flashes the character while I-frames are active.
/// Uses MaterialPropertyBlocks (or renderer visibility in Blink mode), so shared materials are never
/// modified and no material instances are created. Any pre-existing property blocks are restored.
/// </summary>
public class PlayerDamageFeedback : MonoBehaviour
{
    public enum Style
    {
        /// <summary>Alternate between the flash colour and the normal look.</summary>
        Flash,
        /// <summary>Alternate visibility on and off.</summary>
        Blink,
    }

    [SerializeField] private PlayerHealth health;
    [Tooltip("Renderers to flash. Empty = every mesh renderer under the player (particle renderers excluded).")]
    [SerializeField] private Renderer[] renderers;

    [Header("Effect")]
    [SerializeField] private Style style = Style.Flash;
    [Tooltip("Flash colour (Flash style).")]
    [SerializeField] private Color flashColor = new Color(1f, 0.25f, 0.25f, 1f);
    [Tooltip("How strongly the flash colour replaces the base colour (Flash style).")]
    [SerializeField, Range(0f, 1f)] private float flashStrength = 0.75f;
    [Tooltip("Flashes per second.")]
    [SerializeField, Range(1f, 30f)] private float frequency = 10f;
    [Tooltip("Effect duration in seconds. 0 = match the I-frame duration.")]
    [SerializeField, Range(0f, 5f)] private float duration = 0f;
    [Tooltip("Colour property used by the materials (URP Lit: _BaseColor).")]
    [SerializeField] private string colorProperty = "_BaseColor";

    public bool IsPlaying => timeLeft > 0f;

    private struct Slot
    {
        public Renderer Renderer;
        public int MaterialIndex;
        public Color BaseColor;
        public bool HadBlock;
        public MaterialPropertyBlock Original;
    }

    private readonly List<Slot> slots = new List<Slot>();
    private MaterialPropertyBlock flashBlock;
    private int colorId;
    private float timeLeft, elapsed;
    private bool flashOn;

    private void Awake()
    {
        if (health == null) health = GetComponentInParent<PlayerHealth>();
        if (string.IsNullOrEmpty(colorProperty)) colorProperty = "_BaseColor";
        colorId = Shader.PropertyToID(colorProperty);
        flashBlock = new MaterialPropertyBlock();
        CollectSlots();
    }

    private void OnEnable()
    {
        if (health == null) return;
        health.InvulnerabilityChanged += OnInvulnerabilityChanged;
        health.Damaged += OnDamaged;
    }

    private void OnDisable()
    {
        if (health != null)
        {
            health.InvulnerabilityChanged -= OnInvulnerabilityChanged;
            health.Damaged -= OnDamaged;
        }
        Stop();
    }

    private void CollectSlots()
    {
        slots.Clear();
        if (renderers == null || renderers.Length == 0)
        {
            var found = new List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer)) found.Add(r);
            renderers = found.ToArray();
        }

        foreach (var r in renderers)
        {
            if (r == null) continue;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var original = new MaterialPropertyBlock();
                bool hadBlock = r.HasPropertyBlock();
                if (hadBlock) r.GetPropertyBlock(original, i);
                Color baseColor = mats[i] != null && mats[i].HasProperty(colorId) ? mats[i].GetColor(colorId) : Color.white;
                slots.Add(new Slot { Renderer = r, MaterialIndex = i, BaseColor = baseColor, HadBlock = hadBlock, Original = original });
            }
        }
    }

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        // Lethal hits get no I-frames; still give a short flash so the hit reads.
        if (healthAfter <= 0f) Play(Mathf.Max(0.3f, duration));
    }

    private void OnInvulnerabilityChanged(bool invulnerable, float iFrames)
    {
        if (invulnerable) Play(duration > 0f ? duration : iFrames);
        else if (duration <= 0f) Stop(); // matched to I-frames: end exactly with them
    }

    public void Play(float seconds)
    {
        timeLeft = seconds;
        elapsed = 0f;
        Apply(true);
    }

    public void Stop()
    {
        timeLeft = 0f;
        Restore();
    }

    private void Update()
    {
        if (timeLeft <= 0f) return;
        timeLeft -= Time.deltaTime;
        elapsed += Time.deltaTime;
        if (timeLeft <= 0f) { Restore(); return; }

        bool on = Mathf.Repeat(elapsed * frequency, 1f) < 0.5f;
        if (on != flashOn) Apply(on);
    }

    private void Apply(bool on)
    {
        flashOn = on;
        if (style == Style.Blink)
        {
            foreach (var r in renderers) if (r != null) r.enabled = !on;
            return;
        }

        foreach (var s in slots)
        {
            if (s.Renderer == null) continue;
            if (!on) { RestoreSlot(s); continue; }
            flashBlock.Clear();
            if (s.HadBlock) s.Renderer.GetPropertyBlock(flashBlock, s.MaterialIndex);
            flashBlock.SetColor(colorId, Color.Lerp(s.BaseColor, flashColor, flashStrength));
            s.Renderer.SetPropertyBlock(flashBlock, s.MaterialIndex);
        }
    }

    private void Restore()
    {
        flashOn = false;
        foreach (var r in renderers) if (r != null) r.enabled = true;
        foreach (var s in slots) RestoreSlot(s);
    }

    // Created lazily: Unity forbids creating engine objects in field initializers.
    private static MaterialPropertyBlock emptyBlock;

    private static void RestoreSlot(Slot s)
    {
        if (s.Renderer == null) return;
        if (emptyBlock == null) emptyBlock = new MaterialPropertyBlock();
        // An empty block means "no overrides": the shared material shows exactly as authored.
        s.Renderer.SetPropertyBlock(s.HadBlock ? s.Original : emptyBlock, s.MaterialIndex);
    }
}
