using UnityEngine;

/// <summary>
/// Orchestrates the player each frame: reads the device-agnostic <see cref="PlayerInputHandler"/>,
/// runs movement + jump, moves the CharacterController and updates the state machine.
/// Identical on PC and mobile; it never knows which device produced the input.
/// </summary>
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerMovement))]
[RequireComponent(typeof(PlayerJump))]
[RequireComponent(typeof(PlayerStateMachine))]
public class PlayerController : MonoBehaviour
{
    [SerializeField] private PlayerInputHandler input;
    [Tooltip("Camera whose yaw defines 'forward' for movement. Defaults to Camera.main.")]
    [SerializeField] private Transform cameraTransform;

    public PlayerInputHandler Input => input;
    public PlayerMovement Movement { get; private set; }
    public PlayerJump Jump { get; private set; }
    public PlayerStateMachine StateMachine { get; private set; }
    /// <summary>Optional: hovering is disabled if this component is absent.</summary>
    public PlayerHoverState Hover { get; private set; }
    /// <summary>Optional: without it the player cannot take damage or die.</summary>
    public PlayerHealth Health { get; private set; }
    /// <summary>Optional: without it hits don't push the player.</summary>
    public PlayerKnockback Knockback { get; private set; }
    /// <summary>Optional: without it the player has no melee attack.</summary>
    public PlayerMeleeCombo Combo { get; private set; }
    public bool IsGrounded { get; private set; }
    public bool IsDead { get; private set; }

    private CharacterController characterController;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        Movement = GetComponent<PlayerMovement>();
        Jump = GetComponent<PlayerJump>();
        StateMachine = GetComponent<PlayerStateMachine>();
        Hover = GetComponent<PlayerHoverState>();
        Health = GetComponent<PlayerHealth>();
        Knockback = GetComponent<PlayerKnockback>();
        Combo = GetComponent<PlayerMeleeCombo>();
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
    }

    private void OnEnable()
    {
        if (Health != null) Health.Died += HandleDeath;
    }

    private void OnDisable()
    {
        if (Health != null) Health.Died -= HandleDeath;
    }

    /// <summary>
    /// Death: stop player control (input, movement, jumping, hovering) and enter the Dead state.
    /// Gravity keeps running so a mid-air death still falls to the ground. Respawn/game-over can
    /// subscribe to <see cref="PlayerHealth.Died"/> and later call <see cref="Revive"/>.
    /// </summary>
    private void HandleDeath()
    {
        if (IsDead) return;
        IsDead = true;
        if (input != null) input.SetInputEnabled(false);
        Movement.ResetVelocity();
        if (Hover != null) Hover.ForceStop();
        StateMachine.EnterDead();
    }

    /// <summary>Hook for a future respawn system (health is reset separately via PlayerHealth.ResetHealth).</summary>
    public void Revive()
    {
        if (!IsDead) return;
        IsDead = false;
        StateMachine.Revive();
        if (input != null) input.SetInputEnabled(true);
    }

    /// <summary>
    /// Moves the player to <paramref name="position"/> facing <paramref name="yawDegrees"/> without any
    /// movement, clearing velocity, vertical motion, hover and knockback, and snaps the camera behind them.
    /// The CharacterController is disabled around the move so it cannot cancel the teleport.
    /// </summary>
    public void TeleportTo(Vector3 position, float yawDegrees)
    {
        characterController.enabled = false;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
        Movement.ResetVelocity();
        Jump.ResetVerticalMotion();
        if (Hover != null) Hover.ForceStop();
        if (Knockback != null) Knockback.ClearKnockback();
        characterController.enabled = true;
        if (cameraTransform != null && cameraTransform.TryGetComponent(out ThirdPersonCamera cam)) cam.SnapToTarget(yawDegrees);
    }

    private void Update()
    {
        if (input == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        IsGrounded = characterController.isGrounded;

        // While dead every control input reads as zero; physics (gravity, landing) still runs.
        bool alive = !IsDead;
        bool stunned = Knockback != null && Knockback.IsStunned;
        // While knocked back the player can't steer, jump or hover until the stun ends.
        bool control = alive && !stunned;
        Vector2 move = control ? input.MoveInput : Vector2.zero;
        bool sprint = control && input.SprintHeld;
        bool jumpPressed = control && input.JumpPressed;
        bool jumpHeld = control && input.JumpHeld;
        bool jumpReleased = control && input.JumpReleased;

        // Melee combo: decided on last frame's ground state, before movement. While an attack plays,
        // movement is slowed, facing is held and jumping is blocked (the combo itself never moves us).
        bool allowRotation = true;
        if (Combo != null)
        {
            // State-machine grounding ignores single-frame ground loss (bumps, pushing against an enemy),
            // so a brief CharacterController flicker can't cancel a combo mid-swing.
            Combo.Tick(control && input.AttackPressed, control, !StateMachine.IsAirborne, dt);
            move *= Combo.MoveSpeedMultiplier;
            if (Combo.IsAttacking) sprint = false;
            allowRotation = Combo.AllowRotation;
            if (Combo.BlocksJump) jumpPressed = jumpHeld = jumpReleased = false;
        }

        float cameraYaw = cameraTransform != null ? cameraTransform.eulerAngles.y : 0f;

        // Hover is decided before vertical physics so its descent replaces gravity this same frame.
        // It keys off real ground contact and an actual jump, never the Jump input alone.
        bool hovering = Hover != null && Hover.UpdateActivation(
            IsGrounded, Jump.IsJumping, Jump.VerticalVelocity, jumpPressed, jumpHeld, dt);

        Vector3 horizontal = Movement.Tick(move, sprint, cameraYaw, IsGrounded, dt,
            hovering ? Hover.AirControl : -1f, allowRotation);
        float vertical = Jump.Tick(IsGrounded, jumpPressed, jumpHeld, jumpReleased, dt, Hover);
        if (Knockback != null) horizontal += Knockback.Tick(dt);

        CollisionFlags flags = characterController.Move((horizontal + Vector3.up * vertical) * dt);
        if ((flags & CollisionFlags.Above) != 0) Jump.CancelUpwardVelocity();
        IsGrounded = characterController.isGrounded;
        if (IsGrounded && hovering)
        {
            Hover.ForceStop(); // landed this frame: hover ends immediately
            hovering = false;
        }

        var ctx = new PlayerStateContext
        {
            Grounded = IsGrounded,
            JumpedThisFrame = Jump.JumpedThisFrame,
            VerticalVelocity = Jump.VerticalVelocity,
            HorizontalSpeed = Movement.HorizontalSpeed,
            MoveInputMagnitude = move.magnitude,
            IsSprinting = Movement.IsSprinting,
            TimeSinceGrounded = IsGrounded ? 0f : Jump.TimeSinceGrounded,
            IsHovering = hovering,
        };
        StateMachine.Evaluate(ctx, dt);
    }
}
