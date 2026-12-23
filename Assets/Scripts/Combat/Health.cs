using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Shared health logic for every character: damage, healing, invincibility frames and death.
/// Concrete components (<see cref="PlayerHealth"/>, <see cref="EnemyHealth"/>) derive from this so
/// other scripts can look up a specific one. Other scripts react through events; nothing else
/// should delay or filter damage.
/// </summary>
public abstract class Health : MonoBehaviour, IDamageable, IHealth
{
    [Header("Health")]
    [Tooltip("Maximum (and starting) health.")]
    [SerializeField, Min(1f)] private float maxHealth = 100f;

    [Header("Invincibility Frames")]
    [Tooltip("Seconds of invulnerability after taking damage. Damage during this window is ignored, except falling into a pit or water.")]
    [SerializeField, Range(0f, 5f)] private float iFrameDuration = 1.0f;

    [Header("Events (for UI, audio, game-over, respawn...)")]
    [SerializeField] private UnityEvent onDeath = new UnityEvent();

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private float currentHealth;
    [SerializeField, ReadOnly] private bool isInvulnerable;
    [SerializeField, ReadOnly] private float invulnerableTimeLeft;
    [SerializeField, ReadOnly] private bool isDead;

    public float MaxHealth => maxHealth;
    public float CurrentHealth => currentHealth;
    public float Normalized => currentHealth / maxHealth;
    public bool IsDead => isDead;
    public bool IsInvulnerable => isInvulnerable;
    public float IFrameDuration => iFrameDuration;

    /// <summary>(info, healthAfter) — raised only for damage that was actually applied.</summary>
    public event Action<DamageInfo, float> Damaged;
    /// <summary>(amountHealed, healthAfter)</summary>
    public event Action<float, float> Healed;
    /// <summary>(isInvulnerable, duration) — raised when I-frames start and end.</summary>
    public event Action<bool, float> InvulnerabilityChanged;
    public event Action Died;
    /// <summary>Raised by <see cref="ResetHealth"/> (respawn / revive): alive again at full health.</summary>
    public event Action Restored;

    protected virtual void Awake()
    {
        currentHealth = maxHealth;
    }

    protected virtual void Update()
    {
        if (!isInvulnerable) return;
        invulnerableTimeLeft -= Time.deltaTime;
        if (invulnerableTimeLeft <= 0f) SetInvulnerable(false, 0f);
    }

    public bool TakeDamage(DamageInfo damage)
    {
        if (isDead || (isInvulnerable && !damage.Environmental) || damage.Amount <= 0f) return false;

        currentHealth = Mathf.Max(0f, currentHealth - damage.Amount);
        Damaged?.Invoke(damage, currentHealth);

        if (currentHealth <= 0f)
        {
            Die();
            return true;
        }

        // A longer protection already running (just respawned) is not cut short by a fall.
        if (iFrameDuration > 0f) SetInvulnerable(true, Mathf.Max(iFrameDuration, invulnerableTimeLeft));
        return true;
    }

    /// <summary>Kills outright, ignoring invulnerability (a scripted death, e.g. caught by the chase's pursuer).</summary>
    public void Kill(GameObject source = null)
    {
        if (isDead) return;
        currentHealth = 0f;
        Damaged?.Invoke(new DamageInfo(maxHealth, source, transform.position), 0f);
        Die();
    }

    /// <summary>Restores health up to the maximum. Returns the amount actually healed.</summary>
    public float Heal(float amount)
    {
        if (isDead || amount <= 0f) return 0f;
        float before = currentHealth;
        currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
        float healed = currentHealth - before;
        if (healed > 0f) Healed?.Invoke(healed, currentHealth);
        return healed;
    }

    /// <summary>Respawn / revive: full reset to living, vulnerable, full health.</summary>
    public void ResetHealth()
    {
        isDead = false;
        currentHealth = maxHealth;
        SetInvulnerable(false, 0f);
        Restored?.Invoke();
    }

    /// <summary>Makes the character ignore damage for a while (for example just after a respawn).</summary>
    public void GrantInvulnerability(float seconds)
    {
        if (isDead || seconds <= 0f) return;
        if (isInvulnerable && invulnerableTimeLeft >= seconds) return;
        SetInvulnerable(true, seconds);
    }

    private void Die()
    {
        isDead = true;
        SetInvulnerable(false, 0f);
        Died?.Invoke();
        onDeath.Invoke();
    }

    private void SetInvulnerable(bool value, float duration)
    {
        bool changed = value != isInvulnerable;
        isInvulnerable = value;
        invulnerableTimeLeft = value ? duration : 0f;
        if (changed) InvulnerabilityChanged?.Invoke(value, duration);
    }

    protected virtual void OnValidate()
    {
        // Keep the debug value meaningful in edit mode; at runtime it is owned by this script.
        if (!Application.isPlaying) currentHealth = maxHealth;
    }
}
