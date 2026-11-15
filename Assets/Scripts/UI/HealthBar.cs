using TMPro;
using UnityEngine;

/// <summary>
/// uGUI health bar for any <see cref="IHealth"/> (player HUD or enemy world-space bar).
/// Drives a Filled image, with an optional trailing "damage chip" image that catches up after a
/// short delay, a colour gradient by health, and an optional "current / max" label.
/// Polls the health each frame, so it works with any health source without event wiring.
/// </summary>
public class HealthBar : MonoBehaviour
{
    [Tooltip("Component implementing IHealth (PlayerHealth, EnemyHealth). Empty = search parents.")]
    [SerializeField] private MonoBehaviour healthSource;

    [Header("Graphics")]
    [Tooltip("Image with Image Type = Filled (Horizontal) showing current health.")]
    [SerializeField] private UnityEngine.UI.Image fill;
    [Tooltip("Optional Filled image behind 'fill' that trails down after damage.")]
    [SerializeField] private UnityEngine.UI.Image damageChip;
    [Tooltip("Optional '75 / 100' label.")]
    [SerializeField] private TMP_Text label;
    [Tooltip("Fill colour from empty (left) to full (right).")]
    [SerializeField] private Gradient colorByHealth = DefaultGradient();

    [Header("Animation")]
    [Tooltip("How fast the main fill follows health (fraction per second). 0 = instant.")]
    [SerializeField, Min(0f)] private float fillSpeed = 4f;
    [Tooltip("Seconds the chip waits before shrinking.")]
    [SerializeField, Min(0f)] private float chipDelay = 0.4f;
    [SerializeField, Min(0.01f)] private float chipSpeed = 1f;

    [Header("Visibility")]
    [Tooltip("Hide while health is full (useful for crowds of enemies).")]
    [SerializeField] private bool hideWhenFull = false;
    [SerializeField] private bool hideWhenDead = true;
    [Tooltip("Group whose alpha is toggled; defaults to one on this object (added if missing).")]
    [SerializeField] private CanvasGroup group;

    private IHealth health;
    private float shown = 1f, chip = 1f, chipWait;
    private int lastCurrent = -1, lastMax = -1;

    public void SetSource(IHealth source)
    {
        health = source;
        healthSource = source as MonoBehaviour;
        if (health != null) shown = chip = health.Normalized;
    }

    private void Awake()
    {
        health = healthSource as IHealth;
        if (health == null) health = GetComponentInParent<IHealth>();
        if (group == null && !TryGetComponent(out group)) group = gameObject.AddComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;
        if (health != null) shown = chip = health.Normalized;
        Refresh(force: true);
    }

    private void LateUpdate() => Refresh(force: false);

    private void Refresh(bool force)
    {
        if (health == null) { group.alpha = 0f; return; }

        float target = Mathf.Clamp01(health.Normalized);
        float dt = Time.unscaledDeltaTime;

        // Main fill: snaps up on heals, eases down on damage.
        shown = force || fillSpeed <= 0f || target > shown ? target : Mathf.MoveTowards(shown, target, fillSpeed * dt);

        // Chip: holds briefly at the old value, then drains to the current one.
        if (target >= chip || force) { chip = target; chipWait = chipDelay; }
        else if (chipWait > 0f) chipWait -= dt;
        else chip = Mathf.MoveTowards(chip, target, chipSpeed * dt);

        if (fill != null)
        {
            fill.fillAmount = shown;
            fill.color = colorByHealth.Evaluate(target);
        }
        if (damageChip != null) damageChip.fillAmount = chip;

        if (label != null)
        {
            int current = Mathf.CeilToInt(health.CurrentHealth), max = Mathf.CeilToInt(health.MaxHealth);
            if (current != lastCurrent || max != lastMax)
            {
                label.SetText("{0} / {1}", current, max);
                lastCurrent = current;
                lastMax = max;
            }
        }

        bool hidden = (hideWhenDead && health.IsDead) || (hideWhenFull && target >= 1f && chip >= 1f);
        group.alpha = hidden ? 0f : 1f;
    }

    private static Gradient DefaultGradient()
    {
        var g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.85f, 0.15f, 0.15f), 0f),
                new GradientColorKey(new Color(0.95f, 0.75f, 0.15f), 0.45f),
                new GradientColorKey(new Color(0.3f, 0.85f, 0.35f), 1f),
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    private void OnValidate()
    {
        if (healthSource != null && !(healthSource is IHealth))
        {
            Debug.LogWarning($"{name}: '{healthSource.GetType().Name}' does not implement IHealth.", this);
            healthSource = null;
        }
    }
}
