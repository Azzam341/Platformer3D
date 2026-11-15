using System;
using UnityEngine;

public enum PlayerState { Idle, Walking, Sprinting, Jumping, Falling, Landing, Hovering, Dead }

/// <summary>Snapshot of everything the state machine needs. Contains no device information.</summary>
public struct PlayerStateContext
{
    public bool Grounded;
    public bool JumpedThisFrame;
    public float VerticalVelocity;
    public float HorizontalSpeed;
    public float MoveInputMagnitude;
    public bool IsSprinting;
    public float TimeSinceGrounded;
    /// <summary>Hover physics active this frame (only ever true while airborne).</summary>
    public bool IsHovering;
}

/// <summary>Single, platform-independent player state machine.</summary>
public class PlayerStateMachine : MonoBehaviour
{
    [Tooltip("Horizontal speed below which the player counts as idle.")]
    [SerializeField, Range(0.01f, 1f)] private float idleSpeedThreshold = 0.15f;
    [Tooltip("Airborne time before walking off an edge counts as Falling (avoids flicker on bumps/slopes).")]
    [SerializeField, Range(0f, 0.3f)] private float fallStateDelay = 0.1f;
    [Tooltip("How long the Landing state lasts.")]
    [SerializeField, Range(0f, 0.5f)] private float landingDuration = 0.1f;
    [Tooltip("Minimum air time for a landing to enter the Landing state.")]
    [SerializeField, Range(0f, 1f)] private float minAirTimeForLanding = 0.25f;
    [SerializeField] private bool logStateChanges = false;

    public PlayerState CurrentState { get; private set; } = PlayerState.Idle;
    public PlayerState PreviousState { get; private set; } = PlayerState.Idle;
    public float TimeInState { get; private set; }

    /// <summary>(previous, next)</summary>
    public event Action<PlayerState, PlayerState> StateChanged;

    private float airTime;

    public bool IsAirborne => CurrentState == PlayerState.Jumping || CurrentState == PlayerState.Falling
                              || CurrentState == PlayerState.Hovering;

    public bool IsDead => CurrentState == PlayerState.Dead;

    /// <summary>Terminal state: no transitions are evaluated until <see cref="Revive"/>.</summary>
    public void EnterDead()
    {
        if (!IsDead) ChangeState(PlayerState.Dead);
    }

    /// <summary>Hook for a future respawn system.</summary>
    public void Revive()
    {
        if (IsDead) ChangeState(PlayerState.Idle);
        airTime = 0f;
    }

    public void Evaluate(in PlayerStateContext ctx, float deltaTime)
    {
        TimeInState += deltaTime;
        if (IsDead) return; // Dead is terminal
        airTime = ctx.Grounded ? airTime : airTime + deltaTime;

        PlayerState next = Decide(ctx);
        if (next != CurrentState) ChangeState(next);

        if (ctx.Grounded && !IsAirborne) airTime = 0f;
    }

    private PlayerState Decide(in PlayerStateContext ctx)
    {
        if (ctx.JumpedThisFrame) return PlayerState.Jumping;

        if (!ctx.Grounded)
        {
            // Priority while airborne: Hover > rising Jump > Fall. One decision per frame, so
            // Jump/Hover/Fall can never fight each other.
            if (ctx.IsHovering) return PlayerState.Hovering;                       // Jump/Fall -> Hover
            if (CurrentState == PlayerState.Jumping && ctx.VerticalVelocity > 0f) return PlayerState.Jumping;
            if (IsAirborne || ctx.TimeSinceGrounded >= fallStateDelay) return PlayerState.Falling; // Hover -> Fall
            return CurrentState; // brief ground loss: keep the grounded state
        }

        // Landing straight out of a hover goes directly to Idle / Move (no Landing state).
        if (CurrentState == PlayerState.Hovering) return Locomotion(ctx);

        if (IsAirborne && airTime >= minAirTimeForLanding && landingDuration > 0f)
            return PlayerState.Landing;
        if (CurrentState == PlayerState.Landing && TimeInState < landingDuration)
            return PlayerState.Landing;

        return Locomotion(ctx);
    }

    /// <summary>Idle without movement input, otherwise Walking / Sprinting.</summary>
    private PlayerState Locomotion(in PlayerStateContext ctx)
    {
        if (ctx.HorizontalSpeed < idleSpeedThreshold && ctx.MoveInputMagnitude < 0.01f) return PlayerState.Idle;
        return ctx.IsSprinting ? PlayerState.Sprinting : PlayerState.Walking;
    }

    private void ChangeState(PlayerState next)
    {
        PreviousState = CurrentState;
        CurrentState = next;
        TimeInState = 0f;
        if (logStateChanges) Debug.Log($"[PlayerStateMachine] {PreviousState} -> {next}", this);
        StateChanged?.Invoke(PreviousState, next);
    }
}
