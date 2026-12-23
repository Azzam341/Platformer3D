using System;
using UnityEngine;

/// <summary>
/// The awakened giant (Quaternius mech, twice the robot's height) running down the road behind the motorcycle.
/// It is a chase rule rather than a free AI: it runs <see cref="Distance"/> metres behind the bike. The gap shrinks
/// every time the bike is hit or falls into a ravine and slowly opens again back to the cruising distance while the
/// rider keeps clean; if it reaches <see cref="catchDistance"/>, the giant grabs the bike (game over).
/// It weaves from side to side across the road behind the bike, so it keeps showing at the lower corner of the chase
/// camera's frame, every footfall thumps (camera shake and sound, stronger the closer it is) and its eyes glow red.
/// <see cref="Proximity"/> (0 far .. 1 caught) feeds the HUD's danger meter.
///
/// 2026-12-24: the gap also follows the rider's speed. Braking lets the giant gain (about four seconds of full braking
/// from the cruising distance to being caught, so a short brake is safe), boosting pulls away from it, a little past the
/// cruising distance but never out of the picture. At a few places the giant charges (<see cref="Surge"/>); it stops
/// short of catching by itself. When it does reach the bike it takes hold of it first, and the crash follows.
/// </summary>
public class PursuerController : MonoBehaviour
{
    [SerializeField] private BikeController bike;
    [SerializeField] private BikeCamera chaseCamera;
    [SerializeField] private Animator animator;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private SoundCue stomp = new SoundCue { cooldown = 0.15f };
    [SerializeField] private SoundCue roar = new SoundCue { cooldown = 1.5f };
    [SerializeField] private AudioClip grabSound;

    [Header("Distance behind the bike (m)")]
    [SerializeField, Range(2f, 30f)] private float cruiseDistance = 7.5f;
    [SerializeField, Range(1f, 10f)] private float catchDistance = 2.4f;
    [Tooltip("Gap regained per second while the rider keeps clean.")]
    [SerializeField, Range(0f, 3f)] private float recoverRate = 0.45f;
    [SerializeField, Range(0f, 10f)] private float hitPenalty = 2.1f;
    [SerializeField, Range(0f, 10f)] private float fallPenalty = 3.2f;

    [Header("Speed changes the gap")]
    [Tooltip("Gap lost per second at full braking.")]
    [SerializeField, Range(0f, 5f)] private float brakeLoss = 1.4f;
    [Tooltip("Gap won per second while boosting.")]
    [SerializeField, Range(0f, 5f)] private float boostGain = 1.25f;
    [Tooltip("Furthest it can fall behind (further back it would leave the camera's view).")]
    [SerializeField, Range(5f, 15f)] private float maxDistance = 9f;
    [Tooltip("While Forgiving (the lessons), it never comes closer than this.")]
    [SerializeField, Range(2.5f, 8f)] private float forgivingDistance = 4f;
    [Tooltip("Seconds it holds the bike before the crash.")]
    [SerializeField, Range(0f, 3f)] private float catchHold = 1.1f;

    [Header("Weave")]
    [Tooltip("How far to the side of the bike's line it runs (it alternates sides).")]
    [SerializeField, Range(0f, 6f)] private float sideOffset = 3f;
    [SerializeField, Range(2f, 30f)] private float weavePeriod = 11f;
    [SerializeField, Range(0.05f, 2f)] private float sideSmoothing = 0.7f;

    [Header("Run animation")]
    [SerializeField] private string runState = "Run";
    [SerializeField] private string grabState = "Punch";
    [SerializeField] private Vector2 animationSpeed = new Vector2(1.4f, 2.4f);
    [SerializeField, Range(5f, 50f)] private float topSpeed = 36f;
    [SerializeField, Range(0f, 0.5f)] private float stompShake = 0.07f;
    [Tooltip("Frame of the run cycle (0..1) held, frozen mid-stride and silent, while the chase waits for the story " +
             "comic; the comic's last panel shows this same pose, so the panel 'comes to life' when the chase starts.")]
    [SerializeField, Range(0f, 1f)] private float heldPoseTime = 0.3f;

    public float Distance { get; private set; }
    /// <summary>0 at the cruising distance (or further) .. 1 at the catch distance.</summary>
    public float Proximity => Mathf.Clamp01(1f - (Distance - catchDistance) / Mathf.Max(0.1f, cruiseDistance - catchDistance));
    public bool Active { get; set; }
    public bool HasCaught { get; private set; }
    /// <summary>The lessons at the start: the giant threatens but can't catch the rider yet.</summary>
    public bool Forgiving { get; set; }
    public bool Surging => surgeLeft > 0f;

    /// <summary>Raised when the giant takes hold of the bike (the crash follows after a moment).</summary>
    public event Action CaughtBike;

    private float surgeLeft, surgeTo, surgeRate;
    private float holdLeft;

    /// <summary>The giant charges to <paramref name="metres"/> behind the bike within <paramref name="seconds"/>. Ignored if it is closer already.</summary>
    public bool Surge(float metres, float seconds)
    {
        if (!Active || HasCaught || Distance <= metres) return false;
        surgeTo = Mathf.Max(catchDistance + 0.5f, metres);
        surgeLeft = seconds;
        surgeRate = (Distance - surgeTo) / Mathf.Max(0.1f, seconds);
        roar.Play(audioSource);
        return true;
    }

    private float x, xVel;
    private float lastCycle;
    private float weaveClock;
    private int runHash;

    /// <summary>The held run-cycle frame (the story's last panel is drawn from it).</summary>
    public float HeldPoseTime => heldPoseTime;

    private void Awake()
    {
        if (bike == null) bike = FindAnyObjectByType<BikeController>();
        if (chaseCamera == null) chaseCamera = FindAnyObjectByType<BikeCamera>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        runHash = Animator.StringToHash(runState);
        Distance = cruiseDistance;
    }

    private void OnEnable()
    {
        if (bike == null) return;
        bike.HitHazard += OnBikeHit;
        bike.FellIntoGap += OnBikeFell;
    }

    private void OnDisable()
    {
        if (bike == null) return;
        bike.HitHazard -= OnBikeHit;
        bike.FellIntoGap -= OnBikeFell;
    }

    /// <summary>Places the giant <paramref name="distance"/> behind the bike (start of the chase).</summary>
    public void PlaceBehind(float distance)
    {
        Distance = distance;
        if (bike == null) return;
        x = bike.transform.position.x;
        transform.position = new Vector3(x, 0f, bike.transform.position.z - Distance);
        transform.rotation = Quaternion.identity;
    }

    private void OnBikeHit(ChaseHazard h)
    {
        Distance -= hitPenalty;
        roar.Play(audioSource);
    }

    /// <summary>The rider downed an enemy with the blaster: the giant loses a little ground (never past cruising).</summary>
    public void Reward(float metres)
    {
        if (HasCaught) return;
        Distance = Mathf.Min(cruiseDistance, Distance + metres);
    }

    private void OnBikeFell()
    {
        Distance -= fallPenalty;
        roar.Play(audioSource);
    }

    private void Update()
    {
        if (bike == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 b = bike.transform.position;

        // Before the chase starts (the story comic is still on): frozen mid-stride where it was placed, silent.
        if (!Active && !HasCaught && bike.CurrentMode == BikeController.Mode.Parked)
        {
            if (animator != null) { animator.speed = 0f; animator.Play(runHash, 0, heldPoseTime); }
            return;
        }
        weaveClock += dt;

        if (Active && !HasCaught && bike.CurrentMode == BikeController.Mode.Riding)
        {
            if (bike.Boosting)
            {
                surgeLeft = 0f; // outrun
                Distance = Mathf.Max(Distance, Mathf.Min(maxDistance, Distance + boostGain * dt));
            }
            else if (bike.Braking) Distance -= brakeLoss * bike.BrakeAmount * dt;
            else if (surgeLeft > 0f)
            {
                surgeLeft -= dt;
                Distance = Mathf.MoveTowards(Distance, surgeTo, surgeRate * dt);
            }
            else Distance = Mathf.MoveTowards(Distance, cruiseDistance, recoverRate * dt);
            if (Forgiving) Distance = Mathf.Max(Distance, forgivingDistance);
            if (Distance <= catchDistance) Catch();
        }
        else if (HasCaught || bike.CurrentMode == BikeController.Mode.Crashed)
        {
            if (holdLeft > 0f && (holdLeft -= dt) <= 0f) bike.Caught(gameObject);
            Distance = Mathf.MoveTowards(Distance, 1.6f, 6f * dt); // closes on the wreck
        }

        float weave = Mathf.Sin(weaveClock * Mathf.PI * 2f / weavePeriod); // starts on the bike's line
        float limit = 5.5f;
        float targetX = Mathf.Clamp(b.x + weave * sideOffset, -limit, limit);
        x = Mathf.SmoothDamp(x, targetX, ref xVel, sideSmoothing, Mathf.Infinity, dt);
        Vector3 pos = new Vector3(x, 0f, b.z - Distance);
        Vector3 face = new Vector3(b.x - x, 0f, Mathf.Max(4f, Distance));
        transform.SetPositionAndRotation(pos, Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face.normalized), 1f - Mathf.Exp(-dt * 5f)));

        if (animator != null && !HasCaught)
        {
            float k = Mathf.Clamp01(bike.Speed / topSpeed);
            animator.speed = bike.CurrentMode == BikeController.Mode.Parked ? 1f : Mathf.Lerp(animationSpeed.x, animationSpeed.y, k);
            // Footfalls: twice per run cycle.
            var st = animator.GetCurrentAnimatorStateInfo(0);
            if (st.shortNameHash == runHash)
            {
                float cycle = st.normalizedTime * 2f;
                if (Mathf.Floor(cycle) != Mathf.Floor(lastCycle)) OnFootfall();
                lastCycle = cycle;
            }
        }
    }

    private void OnFootfall()
    {
        float near = 0.35f + 0.65f * Proximity;
        if (chaseCamera != null && bike.CurrentMode != BikeController.Mode.Parked) chaseCamera.Shake(stompShake * near, 0.18f);
        stomp.Play(audioSource, near);
    }

    private void Catch()
    {
        HasCaught = true;
        if (animator != null) { animator.speed = 1f; animator.CrossFadeInFixedTime(grabState, 0.08f); }
        if (audioSource != null && grabSound != null) audioSource.PlayOneShot(grabSound);
        if (chaseCamera != null) chaseCamera.Shake(0.35f, 0.6f);
        bike.Seize();
        CaughtBike?.Invoke();
        holdLeft = Mathf.Max(0.01f, catchHold);
    }
}
