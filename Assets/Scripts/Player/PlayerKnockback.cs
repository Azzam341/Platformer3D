using UnityEngine;

/// <summary>
/// Knocks the player away from whatever damaged them. Listens to <see cref="PlayerHealth.Damaged"/>;
/// <see cref="PlayerController"/> adds <see cref="Tick"/> to movement and ignores move input while stunned.
/// Works alongside the I-frames in <see cref="Health"/>: the knockback separates the player from the
/// enemy while it can't be hit again.
/// </summary>
[RequireComponent(typeof(PlayerHealth))]
public class PlayerKnockback : MonoBehaviour
{
    [SerializeField] private KnockbackMotion knockback = new KnockbackMotion();

    public bool IsStunned => knockback.IsStunned;

    private PlayerHealth health;
    private PlayerJump jump;
    private PlayerHoverState hover;

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        jump = GetComponent<PlayerJump>();
        hover = GetComponent<PlayerHoverState>();
    }

    private void OnEnable() => health.Damaged += OnDamaged;
    private void OnDisable()
    {
        health.Damaged -= OnDamaged;
        knockback.Clear();
    }

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        float up = knockback.Apply(info, transform);
        if (up <= 0f) return;
        if (hover != null) hover.ForceStop();
        if (jump != null) jump.Launch(up);
    }

    /// <summary>Cancels any running knockback and stun (used when the player is teleported).</summary>
    public void ClearKnockback() => knockback.Clear();

    /// <summary>This frame's knockback velocity (horizontal). Called by <see cref="PlayerController"/>.</summary>
    public Vector3 Tick(float deltaTime) => knockback.Tick(deltaTime);
}
