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

    [Header("Steep ground")]
    [Tooltip("Ground steeper than the CharacterController's Slope Limit, any NonWalkableSurface (invisible walls, cliff " +
             "rocks) and the top of an enemy are not ground: the player can't jump off them and slides off them. " +
             "Stops wall and cliff climbing by repeated jumps.")]
    [SerializeField] private bool slideOffSteepGround = true;
    [Tooltip("Horizontal speed (m/s) the player is pushed off steep ground with.")]
    [SerializeField, Range(0f, 20f)] private float steepSlideSpeed = 5f;
    [Tooltip("Fastest fall (m/s) while resting on steep ground, so sliding off a ledge doesn't start at full fall speed.")]
    [SerializeField, Range(1f, 30f)] private float steepMaxFallSpeed = 6f;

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
    /// <summary>Optional: Punch / Gun mode. In Gun mode the attack input fires the gun instead of punching.</summary>
    public PlayerWeaponMode WeaponMode { get; private set; }
    public bool IsGrounded { get; private set; }
    public bool IsDead { get; private set; }
    /// <summary>True while resting on steep / non-walkable ground (sliding off it, not grounded).</summary>
    public bool OnSteepGround => onSteep;

    private CharacterController characterController;
    // Contacts under the capsule reported by this frame's Move (OnControllerColliderHit).
    private bool walkableContact, steepContact;
    private Vector3 steepNormal;
    private Collider steepCollider;
    private bool onSteep;
    private Vector3 steepPush;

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
        WeaponMode = GetComponent<PlayerWeaponMode>();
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

    private bool attackLatched, jumpLatched;

    private void Update()
    {
        if (input == null) return;
        float dt = Time.deltaTime;
        // An impact freeze (HitStop) stops time for a few frames: remember a press made during it for the next moving one.
        attackLatched |= input.AttackPressed;
        jumpLatched |= input.JumpPressed;
        if (dt <= 0f) return;
        bool attackPressed = attackLatched;
        bool jumpDown = jumpLatched;
        attackLatched = jumpLatched = false;

        IsGrounded = characterController.isGrounded && !onSteep;

        // While dead every control input reads as zero; physics (gravity, landing) still runs.
        bool alive = !IsDead;
        bool stunned = Knockback != null && Knockback.IsStunned;
        // While knocked back the player can't steer, jump or hover until the stun ends.
        bool control = alive && !stunned;
        Vector2 move = control ? input.MoveInput : Vector2.zero;
        bool sprint = control && input.SprintHeld;
        bool jumpPressed = control && jumpDown;
        bool jumpHeld = control && input.JumpHeld;
        bool jumpReleased = control && input.JumpReleased;

        // Melee combo: decided on last frame's ground state, before movement. While an attack plays,
        // movement is slowed, facing is held and jumping is blocked (the combo itself never moves us).
        bool allowRotation = true;
        if (Combo != null)
        {
            // State-machine grounding ignores single-frame ground loss (bumps, pushing against an enemy),
            // so a brief CharacterController flicker can't cancel a combo mid-swing.
            bool punchMode = WeaponMode == null || !WeaponMode.IsGunMode;
            Combo.Tick(control && punchMode && attackPressed, control, !StateMachine.IsAirborne, dt);
            move *= Combo.MoveSpeedMultiplier;
            if (Combo.IsAttacking) sprint = false;
            allowRotation = Combo.AllowRotation;
            if (Combo.BlocksJump) jumpPressed = jumpHeld = jumpReleased = false;
        }
        // Gun mode: the character faces where the camera looks (PlayerGun turns it) and moves in any direction.
        if (WeaponMode != null && WeaponMode.IsGunMode) allowRotation = false;

        float cameraYaw = cameraTransform != null ? cameraTransform.eulerAngles.y : 0f;

        // Hover is decided before vertical physics so its descent replaces gravity this same frame.
        // It keys off real ground contact and an actual jump, never the Jump input alone.
        bool hovering = Hover != null && Hover.UpdateActivation(
            IsGrounded, Jump.IsJumping, Jump.VerticalVelocity, jumpPressed, jumpHeld, dt);

        Vector3 horizontal = Movement.Tick(move, sprint, cameraYaw, IsGrounded, dt,
            hovering ? Hover.AirControl : -1f, allowRotation);
        if (onSteep && characterController.isGrounded) Jump.LimitFallSpeed(steepMaxFallSpeed);
        float vertical = Jump.Tick(IsGrounded, jumpPressed, jumpHeld, jumpReleased, dt, Hover);
        if (Knockback != null) horizontal += Knockback.Tick(dt);
        if (onSteep) horizontal += steepPush * steepSlideSpeed; // pushed off the wall / rock / enemy

        walkableContact = steepContact = false;
        steepCollider = null;
        CollisionFlags flags = characterController.Move((horizontal + Vector3.up * vertical) * dt);
        if ((flags & CollisionFlags.Above) != 0) Jump.CancelUpwardVelocity();
        onSteep = slideOffSteepGround && EvaluateSteepGround();
        IsGrounded = characterController.isGrounded && !onSteep;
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

    /// <summary>Centre of the capsule's lower hemisphere (world).</summary>
    private Vector3 BottomSphereCentre()
    {
        var cc = characterController;
        return transform.TransformPoint(cc.center) + Vector3.down * Mathf.Max(0f, cc.height * 0.5f - cc.radius) * transform.lossyScale.y;
    }

    private bool IsWalkable(Collider c, Vector3 normal) =>
        !(c is CharacterController) && !NonWalkableSurface.Is(c) && Vector3.Angle(normal, Vector3.up) <= characterController.slopeLimit + 2f;

    /// <summary>Collects the contacts under the capsule during Move: walkable ground, or steep / non-walkable ground.</summary>
    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) return;
        if (hit.point.y > BottomSphereCentre().y + 0.02f) return; // a wall at body height, not the ground
        if (IsWalkable(hit.collider, hit.normal)) { walkableContact = true; return; }
        if (!steepContact || hit.normal.y > steepNormal.y)
        {
            steepContact = true;
            steepNormal = hit.normal;
            steepCollider = hit.collider;
        }
    }

    /// <summary>
    /// True when the CharacterController rests only on steep or non-walkable ground. A capsule's contact normal leans
    /// over at an edge, so it only counts as steep if a ray straight down from the feet doesn't find walkable ground
    /// within step reach either (stepping up a kerb or standing near a ledge's edge is still ground).
    /// Sets <see cref="steepPush"/>: the horizontal direction off the slope / wall / enemy.
    /// </summary>
    private bool EvaluateSteepGround()
    {
        if (!characterController.isGrounded || walkableContact || !steepContact) return false;
        var cc = characterController;
        float scale = transform.lossyScale.y;
        Vector3 bottom = BottomSphereCentre();
        if (Physics.Raycast(bottom, Vector3.down, out RaycastHit ground, (cc.radius + cc.stepOffset + 0.15f) * scale, ~0, QueryTriggerInteraction.Ignore)
            && !ground.collider.transform.IsChildOf(transform) && IsWalkable(ground.collider, ground.normal))
            return false;

        Vector3 push = Vector3.ProjectOnPlane(Vector3.down, steepNormal); // down the slope
        push.y = 0f;
        if (push.sqrMagnitude < 0.01f && steepCollider != null) // a flat top (rock, enemy): straight off its middle
        {
            push = transform.position - steepCollider.bounds.center;
            push.y = 0f;
        }
        if (push.sqrMagnitude < 1e-4f) push = -transform.forward;
        steepPush = push.normalized;
        return true;
    }
}
