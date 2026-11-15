using UnityEngine;

/// <summary>
/// Drives the Animator from the shared state machine and movement values. No input handling.
/// Expected parameters: Speed (float, 0 idle / 0.5 walk / 1 sprint), Grounded (bool),
/// VerticalSpeed (float), Jump (trigger), State (int), Hovering (bool).
/// The hard-landing clip is chosen inside the Animator (Hover -> Land on touchdown).
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerAnimation : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [Tooltip("Damping applied to the Speed parameter for smooth blend-tree transitions.")]
    [SerializeField, Range(0f, 0.5f)] private float speedDampTime = 0.1f;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int GroundedHash = Animator.StringToHash("Grounded");
    private static readonly int VerticalSpeedHash = Animator.StringToHash("VerticalSpeed");
    private static readonly int JumpHash = Animator.StringToHash("Jump");
    private static readonly int StateHash = Animator.StringToHash("State");
    private static readonly int HoveringHash = Animator.StringToHash("Hovering");
    private static readonly int DeadHash = Animator.StringToHash("Dead");

    private PlayerController controller;
    private PlayerStateMachine stateMachine;

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
        stateMachine = GetComponent<PlayerStateMachine>(); // fetched directly: OnEnable may run before PlayerController.Awake
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.applyRootMotion = false;
    }

    private void OnEnable() => stateMachine.StateChanged += OnStateChanged;
    private void OnDisable() => stateMachine.StateChanged -= OnStateChanged;

    private void OnStateChanged(PlayerState previous, PlayerState next)
    {
        if (animator == null) return;
        animator.SetInteger(StateHash, (int)next);
        animator.SetBool(HoveringHash, next == PlayerState.Hovering);
        // "Dead" is ready for a future death clip; set only if the controller defines it.
        if (HasParameter(DeadHash)) animator.SetBool(DeadHash, next == PlayerState.Dead);
        // Update Grounded together with Hovering: the Animator evaluates before LateUpdate, so a stale
        // Grounded on the landing frame would read as "hover released mid-air" instead of "landed".
        animator.SetBool(GroundedHash, !stateMachine.IsAirborne);
        if (next == PlayerState.Jumping) animator.SetTrigger(JumpHash);
    }

    private bool HasParameter(int hash)
    {
        foreach (var p in animator.parameters) if (p.nameHash == hash) return true;
        return false;
    }

    private void LateUpdate()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;

        PlayerMovement movement = controller.Movement;
        if (movement == null) return;
        float speed = movement.HorizontalSpeed;
        float walk = movement.WalkSpeed;
        float sprint = Mathf.Max(movement.SprintSpeed, walk + 0.001f);
        float normalized = speed <= walk
            ? 0.5f * speed / walk
            : 0.5f + 0.5f * Mathf.Clamp01((speed - walk) / (sprint - walk));

        animator.SetFloat(SpeedHash, normalized, speedDampTime, Time.deltaTime);
        animator.SetBool(GroundedHash, !stateMachine.IsAirborne);
        animator.SetFloat(VerticalSpeedHash, controller.Jump.VerticalVelocity);
    }
}
