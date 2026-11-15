using UnityEngine;

/// <summary>
/// Logic for the <see cref="PlayerState.Hovering"/> state: activation rules, hover physics and the
/// per-airtime hover budget. It is driven by <see cref="PlayerController"/> with device-agnostic jump
/// flags, so PC and touch behave identically.
///
/// Hovering requires a real jump (never a walk-off fall), actual airborne status and Jump held.
/// While it is active, <see cref="PlayerJump"/> uses <see cref="ApplyVertical"/> instead of its normal
/// gravity, so only one vertical acceleration is ever applied.
/// </summary>
public class PlayerHoverState : MonoBehaviour
{
    public enum ActivationMode
    {
        /// <summary>Keep holding Jump after jumping; hover starts once the player stops rising.</summary>
        HoldThroughApex,
        /// <summary>Hover needs a new Jump press made in the air after the jump started.</summary>
        PressAgainInAir,
    }

    [Header("Activation")]
    [Tooltip("HoldThroughApex: keep holding Jump and hover starts near the top of the jump.\n" +
             "PressAgainInAir: release after jumping, then press and hold Jump again while airborne.")]
    [SerializeField] private ActivationMode activation = ActivationMode.HoldThroughApex;
    [Tooltip("Hover can start once vertical speed is at or below this value (m/s). 0 = exactly at the apex; " +
             "small positive values start just before it. A full held jump still reaches almost its normal height.")]
    [SerializeField, Range(-5f, 5f)] private float activationVerticalSpeed = 0.5f;
    [Tooltip("Jump must be held continuously for this long before hover can start. Stops quick taps " +
             "(e.g. a buffered jump press just before landing) from flickering into a hover.")]
    [SerializeField, Range(0f, 0.5f)] private float minHoldTime = 0.12f;
    [Tooltip("After releasing Jump mid-hover, allow holding it again to resume hovering before landing.")]
    [SerializeField] private bool allowReactivation = true;

    [Header("Physics")]
    [Tooltip("Steady downward speed while hovering (m/s).")]
    [SerializeField, Range(0.1f, 10f)] private float descentSpeed = 1.5f;
    [Tooltip("How quickly vertical speed settles to the hover descent speed, as a fraction of normal gravity. " +
             "Lower = softer, floatier transition into the hover.")]
    [SerializeField, Range(0.05f, 3f)] private float hoverGravityMultiplier = 0.6f;
    [Tooltip("Horizontal control while hovering (0 = none, 1 = same as on the ground).")]
    [SerializeField, Range(0f, 1f)] private float hoverAirControl = 0.85f;
    [Tooltip("Maximum total hover time per jump, in seconds. 0 = unlimited.")]
    [SerializeField, Range(0f, 10f)] private float maxHoverDuration = 0f;

    /// <summary>True while hovering this frame.</summary>
    public bool IsActive { get; private set; }
    /// <summary>Hover time used since the last landing.</summary>
    public float HoverTimeUsed { get; private set; }
    public float AirControl => hoverAirControl;
    public float DescentSpeed => descentSpeed;
    public bool BudgetExhausted => maxHoverDuration > 0f && HoverTimeUsed >= maxHoverDuration;

    private bool freshPressInAir;
    private bool releasedDuringHover;
    private float heldTime;

    /// <summary>
    /// Decides whether the player hovers this frame. Call once per frame before vertical physics.
    /// </summary>
    /// <param name="grounded">Actual ground contact (CharacterController).</param>
    /// <param name="hasJumped">True once a jump has started and the player has not landed since.</param>
    /// <param name="verticalVelocity">Current vertical speed before this frame's physics.</param>
    public bool UpdateActivation(bool grounded, bool hasJumped, float verticalVelocity,
                                 bool jumpPressed, bool jumpHeld, float deltaTime)
    {
        heldTime = jumpHeld ? heldTime + deltaTime : 0f;

        if (grounded)
        {
            ResetForLanding();
            return false;
        }

        // A press only counts as "fresh" once the jump is already underway.
        if (jumpPressed && hasJumped) freshPressInAir = true;

        bool armed = activation == ActivationMode.HoldThroughApex || freshPressInAir;
        bool blocked = BudgetExhausted || (!allowReactivation && releasedDuringHover);
        bool nearOrPastApex = IsActive || verticalVelocity <= activationVerticalSpeed;

        bool heldLongEnough = IsActive || heldTime >= minHoldTime;

        bool wantsHover = hasJumped && jumpHeld && heldLongEnough && armed && !blocked && nearOrPastApex;

        if (IsActive && !wantsHover && !jumpHeld) releasedDuringHover = true;
        IsActive = wantsHover;

        if (IsActive) HoverTimeUsed += deltaTime;
        return IsActive;
    }

    /// <summary>
    /// Hover replacement for gravity: eases vertical speed toward the descent speed.
    /// </summary>
    /// <param name="gravityMagnitude">Absolute value of the normal gravity (m/s²).</param>
    public float ApplyVertical(float verticalVelocity, float gravityMagnitude, float deltaTime)
    {
        return Mathf.MoveTowards(verticalVelocity, -descentSpeed,
            gravityMagnitude * hoverGravityMultiplier * deltaTime);
    }

    /// <summary>Ends hovering immediately (landing, ceiling, external interruption).</summary>
    public void ForceStop() => IsActive = false;

    private void ResetForLanding()
    {
        IsActive = false;
        HoverTimeUsed = 0f;
        freshPressInAir = false;
        releasedDuringHover = false;
    }

    private void OnDisable() => ResetForLanding();
}
