using UnityEngine;

/// <summary>
/// Vertical motion: gravity, jumping, jump buffering, coyote time and variable jump height.
/// Driven by <see cref="PlayerController"/> with device-agnostic jump flags.
/// </summary>
public class PlayerJump : MonoBehaviour
{
    [Header("Jump")]
    [Tooltip("Apex height of a full (held) jump in metres.")]
    [SerializeField, Range(0.2f, 6f)] private float jumpHeight = 1.8f;
    [Tooltip("Upward velocity is multiplied by this when jump is released early. " +
             "Lower = shorter taps. Minimum jump height ≈ jumpHeight × cut².")]
    [SerializeField, Range(0.1f, 1f)] private float releaseVelocityCut = 0.5f;

    [Header("Forgiveness")]
    [Tooltip("Seconds after leaving a ledge during which a jump is still allowed.")]
    [SerializeField, Range(0f, 0.4f)] private float coyoteTime = 0.12f;
    [Tooltip("Seconds a jump press is remembered before landing.")]
    [SerializeField, Range(0f, 0.4f)] private float jumpBufferTime = 0.15f;

    [Header("Gravity")]
    [SerializeField, Range(-80f, -5f)] private float gravity = -25f;
    [Tooltip("Extra gravity while falling, for a snappier arc.")]
    [SerializeField, Range(1f, 4f)] private float fallGravityMultiplier = 1.8f;
    [SerializeField, Range(5f, 80f)] private float maxFallSpeed = 30f;
    [Tooltip("Small downward velocity applied while grounded so the character stays snapped to slopes.")]
    [SerializeField, Range(-10f, 0f)] private float groundedStickVelocity = -2f;

    public float VerticalVelocity { get; private set; }
    public bool JumpedThisFrame { get; private set; }
    public bool IsJumping { get; private set; }
    public float TimeSinceGrounded => Time.time - lastGroundedTime;

    private float lastGroundedTime = float.NegativeInfinity;
    private float lastJumpPressedTime = float.NegativeInfinity;

    /// <param name="hover">Optional hover state. While it is active, its descent replaces normal gravity.</param>
    public float Tick(bool grounded, bool jumpPressed, bool jumpHeld, bool jumpReleased, float deltaTime,
                      PlayerHoverState hover = null)
    {
        float now = Time.time;
        JumpedThisFrame = false;

        if (jumpPressed) lastJumpPressedTime = now;

        if (grounded && VerticalVelocity <= 0f)
        {
            lastGroundedTime = now;
            IsJumping = false;
            VerticalVelocity = groundedStickVelocity;
        }

        bool buffered = now - lastJumpPressedTime <= jumpBufferTime;
        bool canJump = !IsJumping && now - lastGroundedTime <= coyoteTime;

        if (buffered && canJump)
        {
            VerticalVelocity = Mathf.Sqrt(2f * jumpHeight * -gravity);
            IsJumping = JumpedThisFrame = true;
            lastJumpPressedTime = lastGroundedTime = float.NegativeInfinity; // consume both

            // Jump already released (tap inside one frame, or buffered press released before landing):
            // apply the short-hop cut immediately so it can't become a full jump.
            if (!jumpHeld) VerticalVelocity *= releaseVelocityCut;
            return VerticalVelocity;
        }

        // Variable jump height: cut upward speed once on release.
        if (jumpReleased && IsJumping && VerticalVelocity > 0f)
            VerticalVelocity *= releaseVelocityCut;

        if (!grounded || VerticalVelocity > 0f)
        {
            if (hover != null && hover.IsActive)
            {
                // Single gravity path: hover descent replaces (never stacks on) normal gravity.
                VerticalVelocity = hover.ApplyVertical(VerticalVelocity, -gravity, deltaTime);
            }
            else
            {
                float g = VerticalVelocity < 0f ? gravity * fallGravityMultiplier : gravity;
                VerticalVelocity = Mathf.Max(VerticalVelocity + g * deltaTime, -maxFallSpeed);
            }
        }

        return VerticalVelocity;
    }

    /// <summary>Respawn: no vertical speed, not jumping, no coyote or buffered jump carried over.</summary>
    public void ResetVertical()
    {
        VerticalVelocity = 0f;
        IsJumping = false;
        JumpedThisFrame = false;
        lastGroundedTime = float.NegativeInfinity;
    }

    /// <summary>Caps the downward speed (e.g. while resting on steep ground the controller can't fall through).</summary>
    public void LimitFallSpeed(float maxDownSpeed)
    {
        if (VerticalVelocity < -maxDownSpeed) VerticalVelocity = -maxDownSpeed;
    }

    /// <summary>Called when the character hits a ceiling.</summary>
    public void CancelUpwardVelocity()
    {
        if (VerticalVelocity > 0f) VerticalVelocity = 0f;
    }

    /// <summary>
    /// Pops the player upward (knockback, bounce pads). Not a jump: it can't be cut short by
    /// releasing Jump and doesn't enable hovering. Never reduces an existing upward speed.
    /// </summary>
    public void Launch(float upVelocity)
    {
        VerticalVelocity = Mathf.Max(VerticalVelocity, upVelocity);
        IsJumping = false;
        lastGroundedTime = float.NegativeInfinity; // no coyote jump out of a launch
    }
}
