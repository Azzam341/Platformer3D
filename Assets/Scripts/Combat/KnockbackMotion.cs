using System;
using UnityEngine;

/// <summary>
/// Plain-C# knockback integrator shared by the player and enemies: a horizontal push that decays
/// over time, plus a stun window during which the owner should ignore its own movement input/AI.
/// The owner adds <see cref="Tick"/>'s result to its horizontal velocity before moving.
/// </summary>
[Serializable]
public class KnockbackMotion
{
    [Tooltip("Multiplier on incoming knockback speed (0 = immune, 1 = full).")]
    [SerializeField, Range(0f, 3f)] private float strength = 1f;
    [Tooltip("Upward pop speed (m/s) added on each knockback. 0 = stay on the ground.")]
    [SerializeField, Range(0f, 15f)] private float upwardSpeed = 4f;
    [Tooltip("How fast the push decays (m/s lost per second).")]
    [SerializeField, Range(1f, 100f)] private float deceleration = 30f;
    [Tooltip("Seconds the owner loses control after being knocked back.")]
    [SerializeField, Range(0f, 2f)] private float stunDuration = 0.3f;

    public Vector3 Velocity { get; private set; }
    public bool IsStunned => stunLeft > 0f;
    public float UpwardSpeed => upwardSpeed;

    private float stunLeft;

    /// <summary>Starts a knockback. Returns the upward pop speed to apply (0 if none).</summary>
    /// <param name="upwardOverride">Upward speed requested by the hit; negative = this receiver's default.</param>
    public float Apply(Vector3 horizontalDirection, float speed, float upwardOverride = -1f)
    {
        if (speed <= 0f || strength <= 0f) return 0f;
        horizontalDirection.y = 0f;
        Velocity = horizontalDirection.normalized * speed * strength;
        stunLeft = stunDuration;
        return upwardOverride >= 0f ? upwardOverride * strength : upwardSpeed;
    }

    /// <summary>Starts a knockback described by a hit (direction, speed, upward pop).</summary>
    public float Apply(in DamageInfo info, Transform receiver) =>
        Apply(info.KnockbackDirectionFor(receiver), info.Knockback, info.KnockbackUp);

    /// <summary>Advances the decay and returns this frame's knockback velocity.</summary>
    public Vector3 Tick(float deltaTime)
    {
        if (stunLeft > 0f) stunLeft -= deltaTime;
        Velocity = Vector3.MoveTowards(Velocity, Vector3.zero, deceleration * deltaTime);
        return Velocity;
    }

    public void Clear()
    {
        Velocity = Vector3.zero;
        stunLeft = 0f;
    }
}
