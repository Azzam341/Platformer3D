using UnityEngine;

/// <summary>
/// Shows the player's death. The Jammo rig has no death clip, so unless the Animator controller defines a
/// Bool parameter named <see cref="deadParameter"/> (set by <see cref="PlayerAnimation"/>), this component
/// plays a documented procedural fallback: the character tips over backwards around its feet and the
/// Animator freezes once it is down. <see cref="Restore"/> undoes it for a future respawn.
///
/// Only the transform's rotation changes; the CharacterController capsule always stays upright, so
/// collision and the camera target are unaffected.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerDeathPose : MonoBehaviour
{
    [Tooltip("If the Animator controller has a Bool parameter with this name, it is assumed to own the death " +
             "animation and the procedural fallback is skipped.")]
    [SerializeField] private string deadParameter = "Dead";
    [Tooltip("Play the procedural fall when the Animator has no death animation.")]
    [SerializeField] private bool proceduralFallback = true;
    [Tooltip("Degrees the character tips over. Below 90 so the body rests on the ground instead of sinking into it.")]
    [SerializeField, Range(10f, 90f)] private float fallAngle = 80f;
    [Tooltip("Seconds to fall over.")]
    [SerializeField, Range(0.1f, 2f)] private float fallDuration = 0.55f;
    [Tooltip("Fall backwards (on): reads as being knocked down. Off: falls forwards onto the face.")]
    [SerializeField] private bool fallBackwards = true;
    [Tooltip("Stop the Animator once the fall ends, so the pose holds still.")]
    [SerializeField] private bool freezeAnimatorWhenDown = true;

    private PlayerHealth health;
    private Animator animator;
    private bool playing;
    private bool fallen;
    private float timer;
    private Quaternion uprightRotation;
    private float animatorSpeed = 1f;

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        animator = GetComponentInChildren<Animator>();
    }

    private void OnEnable()
    {
        if (health != null) health.Died += OnDied;
    }

    private void OnDisable()
    {
        if (health != null) health.Died -= OnDied;
    }

    private void OnDied()
    {
        if (!proceduralFallback || AnimatorHandlesDeath()) return;
        // Keep only the heading, so the fall always starts from upright.
        uprightRotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        timer = 0f;
        playing = fallen = true;
    }

    private bool AnimatorHandlesDeath()
    {
        if (animator == null || animator.runtimeAnimatorController == null || string.IsNullOrEmpty(deadParameter))
            return false;
        foreach (var p in animator.parameters)
            if (p.type == AnimatorControllerParameterType.Bool && p.name == deadParameter) return true;
        return false;
    }

    // LateUpdate: after PlayerController has moved the character this frame.
    private void LateUpdate()
    {
        if (!playing) return;
        timer += Time.deltaTime;
        float t = Mathf.Clamp01(timer / fallDuration);
        float angle = fallAngle * t * t; // accelerating, like a body falling
        transform.rotation = uprightRotation * Quaternion.Euler(fallBackwards ? -angle : angle, 0f, 0f);

        if (t >= 1f)
        {
            playing = false;
            if (freezeAnimatorWhenDown && animator != null)
            {
                animatorSpeed = animator.speed;
                animator.speed = 0f;
            }
        }
    }

    /// <summary>Stands the character back up and restarts the Animator (for a respawn).</summary>
    public void Restore()
    {
        if (!fallen) return;
        playing = fallen = false;
        transform.rotation = uprightRotation;
        if (animator != null && animator.speed == 0f) animator.speed = animatorSpeed > 0f ? animatorSpeed : 1f;
    }
}
