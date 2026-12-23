using System;
using UnityEngine;

/// <summary>
/// The motorcycle's vertical motion: a physical jump arc (launch speed, gravity, heavier fall), ground detection on the
/// track (<see cref="ChaseTrack.GroundAt"/>: the road, or nothing over a ravine gap), landing, and the forgiveness
/// that makes a jump feel responsive: a press shortly before landing is kept (buffer), and a jump is still allowed for
/// a moment after rolling off an edge (coyote time). One jump per take-off; a short cooldown after landing.
/// Driven by <see cref="BikeController"/> each frame.
/// </summary>
public class BikeJump : MonoBehaviour
{
    [Tooltip("Upward speed at take-off (m/s). 9.5 with the gravity below = about 1.5 m high, 0.85 s in the air.")]
    [SerializeField, Range(3f, 20f)] private float jumpSpeed = 9.5f;
    [SerializeField, Range(-80f, -5f)] private float gravity = -30f;
    [Tooltip("Gravity multiplier while falling (a snappier landing).")]
    [SerializeField, Range(1f, 3f)] private float fallMultiplier = 1.35f;
    [SerializeField, Range(0f, 0.3f)] private float coyoteTime = 0.12f;
    [SerializeField, Range(0f, 0.3f)] private float bufferTime = 0.15f;
    [Tooltip("Seconds after landing before the next jump.")]
    [SerializeField, Range(0f, 0.5f)] private float cooldown = 0.12f;

    public float Height { get; private set; }
    public float VerticalSpeed { get; private set; }
    public bool Grounded { get; private set; } = true;
    public bool Airborne => !Grounded;

    /// <summary>Raised at take-off.</summary>
    public event Action Jumped;
    /// <summary>Raised on landing, with the downward speed at impact (m/s).</summary>
    public event Action<float> Landed;

    private float lastPress = float.NegativeInfinity;
    private float leftGround = float.NegativeInfinity;
    private float landedAt = float.NegativeInfinity;
    private bool jumpedThisAir;

    /// <summary>Advances the vertical motion. Returns the new height.</summary>
    public float Tick(bool jumpPressed, bool hasGround, float groundY, float dt)
    {
        float now = Time.time;
        if (jumpPressed) lastPress = now;

        if (Grounded && !hasGround)
        {
            Grounded = false; // rolled off an edge (a gap): falling, coyote time starts
            leftGround = now;
            jumpedThisAir = false;
        }

        bool coyote = !Grounded && !jumpedThisAir && now - leftGround <= coyoteTime;
        bool canJump = (Grounded || coyote) && now - landedAt >= cooldown;
        if (now - lastPress <= bufferTime && canJump)
        {
            VerticalSpeed = jumpSpeed;
            Grounded = false;
            jumpedThisAir = true;
            leftGround = now;
            lastPress = float.NegativeInfinity;
            Jumped?.Invoke();
        }

        if (!Grounded)
        {
            float g = VerticalSpeed < 0f ? gravity * fallMultiplier : gravity;
            VerticalSpeed += g * dt;
            Height += VerticalSpeed * dt;
            if (hasGround && Height <= groundY && VerticalSpeed <= 0f)
            {
                float impact = -VerticalSpeed;
                Height = groundY;
                VerticalSpeed = 0f;
                Grounded = true;
                landedAt = now;
                Landed?.Invoke(impact);
            }
        }
        else
        {
            Height = groundY;
            VerticalSpeed = 0f;
        }
        return Height;
    }

    /// <summary>
    /// Sets the vertical motion from outside (<see cref="ChaseFinale"/>), raising the same take-off and landing events, so
    /// the sounds, hover trails, suspension and rider react as in a normal jump.
    /// </summary>
    public void Drive(float height, float verticalSpeed, bool grounded)
    {
        bool was = Grounded;
        Height = height;
        Grounded = grounded;
        VerticalSpeed = grounded ? 0f : verticalSpeed;
        if (was && !grounded) Jumped?.Invoke();
        else if (!was && grounded) Landed?.Invoke(Mathf.Max(0f, -verticalSpeed));
    }

    /// <summary>Puts the bike back on the ground at <paramref name="y"/> (respawn after a fall).</summary>
    public void ResetToGround(float y)
    {
        Height = y;
        VerticalSpeed = 0f;
        Grounded = true;
        jumpedThisAir = false;
        lastPress = float.NegativeInfinity;
        landedAt = Time.time;
    }
}
