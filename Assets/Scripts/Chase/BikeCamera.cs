using UnityEngine;

/// <summary>
/// The motorcycle chase camera (on the Main Camera, replacing the platformer's orbit camera in this level):
///   • sits high and well behind the bike, looking down the road far enough to read what is coming, so the bike is
///     clearly visible and the pursuer running behind it shows at the lower edge of the frame;
///   • follows the bike sideways only partly (the road edges stay in view and steering reads on screen) and its jumps
///     only partly (no camera bounce), with light smoothing; rolls a touch with the lean;
///   • widens the field of view with speed; shakes on hits and the pursuer's footsteps (scaled by the Settings shake);
///   • starts from a hero framing that matches the story comic's last panel (its own position, aim and field of view)
///     and settles into the chase view (<see cref="SettleFrom"/>), swinging round the bike on an arc (never through
///     the bike or the giant behind it, never out into the trees) while the field of view widens to the chase's.
/// </summary>
[DefaultExecutionOrder(100)] // after the bike and its visuals
[RequireComponent(typeof(Camera))]
public class BikeCamera : MonoBehaviour
{
    [SerializeField] private BikeController bike;
    [Header("Framing")]
    [Tooltip("Camera position relative to the bike (x across, y up, z along the road; z negative = behind).")]
    [SerializeField] private Vector3 offset = new Vector3(0f, 4.6f, -10f);
    [Tooltip("Point looked at: this far ahead of the bike, at this height.")]
    [SerializeField, Range(0f, 40f)] private float lookAhead = 18f;
    [SerializeField, Range(0f, 4f)] private float lookHeight = 0.9f;
    [Tooltip("Share of the bike's sideways position the camera follows.")]
    [SerializeField, Range(0f, 1f)] private float followSideways = 0.7f;
    [Tooltip("Share of the bike's jump height the camera follows.")]
    [SerializeField, Range(0f, 1f)] private float followJump = 0.45f;
    [SerializeField, Range(0.01f, 1f)] private float sideSmoothing = 0.16f;
    [SerializeField, Range(0.01f, 1f)] private float heightSmoothing = 0.22f;
    [SerializeField, Range(0f, 10f)] private float leanRoll = 2.5f;
    [Header("Speed")]
    [SerializeField] private Vector2 fieldOfView = new Vector2(62f, 76f);
    [SerializeField, Range(5f, 50f)] private float topSpeed = 36f;
    [Tooltip("Extra field of view while boosting, and pulled in while braking (degrees).")]
    [SerializeField, Range(0f, 20f)] private float boostFieldOfView = 7f;
    [SerializeField, Range(0f, 20f)] private float brakeFieldOfView = 4f;
    [Header("Caught")]
    [Tooltip("Where the camera swings to while the giant holds the bike (x is mirrored to the clearer side).")]
    [SerializeField] private Vector3 caughtOffset = new Vector3(4.8f, 2.4f, 3.6f);
    [SerializeField, Range(0.1f, 3f)] private float caughtSwing = 0.7f;
    [Header("Shake")]
    [SerializeField, Range(0f, 1f)] private float shakeScale = 1f;

    private Camera cam;
    private float x, xVel, y, yVel, roll;
    private float shakeAmp, shakeTime, shakeLeft;
    private bool settling;
    private float settleStart, settleDuration;
    private Quaternion heroRot;
    private Vector3 heroLocal;     // hero position relative to the bike (so the settle rides along)
    private Vector3 heroLookLocal; // point the hero view looks at, relative to the bike
    private float heroFov = -1f;
    private bool holdHero;
    [Tooltip("During the settle the camera stays within this distance of the road's centre line (the trees start beyond it).")]
    [SerializeField, Range(3f, 10f)] private float settleSideLimit = 6f;

    public Camera Camera => cam;

    private float feel;        // eased boost (+) / brake (-) field of view
    private bool caught;
    private float caughtTime, caughtSide;

    /// <summary>The giant has the bike: swing round to a close view of the two.</summary>
    public void ShowCatch()
    {
        if (caught || bike == null) return;
        caught = true;
        caughtTime = 0f;
        caughtSide = bike.transform.position.x > 0f ? -1f : 1f;
    }

    private void Awake()
    {
        cam = GetComponent<Camera>();
        if (bike == null) bike = FindAnyObjectByType<BikeController>();
        if (bike != null) { x = bike.transform.position.x * followSideways; y = 0f; }
    }

    /// <summary>
    /// Holds the camera at a hero framing (relative to the bike, with its own field of view; 0 keeps the camera's)
    /// until <see cref="SettleFrom"/>.
    /// </summary>
    public void HoldHero(Vector3 positionFromBike, Vector3 lookAtFromBike, float fieldOfViewDegrees = 0f)
    {
        if (bike == null) return;
        if (cam == null) cam = GetComponent<Camera>();
        holdHero = true;
        heroLocal = positionFromBike;
        heroLookLocal = lookAtFromBike;
        if (fieldOfViewDegrees > 0f) cam.fieldOfView = fieldOfViewDegrees;
        heroFov = cam.fieldOfView;
        Vector3 p = bike.transform.position + positionFromBike;
        heroRot = Quaternion.LookRotation(bike.transform.position + lookAtFromBike - p, Vector3.up);
        transform.SetPositionAndRotation(p, heroRot);
    }

    /// <summary>Blends from the hero framing into the chase view over <paramref name="duration"/> seconds.</summary>
    public void SettleFrom(float duration)
    {
        holdHero = false;
        settling = true;
        settleStart = Time.time;
        settleDuration = Mathf.Max(0.05f, duration);
    }

    public void Shake(float amplitude, float duration)
    {
        if (amplitude * shakeScale <= shakeAmp * (shakeLeft / Mathf.Max(0.01f, shakeTime))) return;
        shakeAmp = amplitude * shakeScale;
        shakeTime = shakeLeft = Mathf.Max(0.01f, duration);
    }

    /// <summary>Settings > Camera shake (0..1).</summary>
    public float ShakeScale { get => shakeScale; set => shakeScale = Mathf.Clamp01(value); }

    private void LateUpdate()
    {
        if (bike == null) return;
        float dt = Time.deltaTime;
        Vector3 b = bike.transform.position;
        if (holdHero)
        {
            Vector3 hp = b + heroLocal;
            transform.SetPositionAndRotation(hp, heroRot);
            return;
        }
        if (dt <= 0f) return;

        x = Mathf.SmoothDamp(x, b.x * followSideways, ref xVel, sideSmoothing, Mathf.Infinity, dt);
        y = Mathf.SmoothDamp(y, Mathf.Max(0f, b.y) * followJump, ref yVel, heightSmoothing, Mathf.Infinity, dt);
        float steer = bike.MaxSteerSpeed > 0f ? bike.SteerVelocity / bike.MaxSteerSpeed : 0f;
        roll = Mathf.Lerp(roll, -steer * leanRoll, 1f - Mathf.Exp(-dt * 6f));

        Vector3 pos = new Vector3(x + offset.x, y + offset.y, b.z + offset.z);
        Vector3 look = new Vector3(x * 0.85f, y + lookHeight, b.z + lookAhead);
        Quaternion rot = Quaternion.LookRotation(look - pos, Vector3.up) * Quaternion.Euler(0f, 0f, roll);

        float speedK = Mathf.Clamp01(bike.Speed / topSpeed);
        float fov = Mathf.Lerp(fieldOfView.x, fieldOfView.y, speedK * speedK);
        if (settling)
        {
            float k = Mathf.Clamp01((Time.time - settleStart) / settleDuration);
            float e = k * k * k * (k * (6f * k - 15f) + 10f); // smootherstep
            // Round the bike on an arc (angle, radius and height blend separately), aiming from the hero point of
            // interest to the chase's, never wider than the road's clear edge.
            Vector3 from = heroLocal, to = pos - b;
            float a0 = Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg, a1 = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float a = Mathf.LerpAngle(a0, a1, e) * Mathf.Deg2Rad;
            float r = Mathf.Lerp(new Vector2(from.x, from.z).magnitude, new Vector2(to.x, to.z).magnitude, e);
            Vector3 arc = new Vector3(Mathf.Sin(a) * r, Mathf.Lerp(from.y, to.y, e), Mathf.Cos(a) * r);
            arc.x = Mathf.Clamp(arc.x, -settleSideLimit, settleSideLimit);
            Vector3 aim = Vector3.Lerp(b + heroLookLocal, look, e);
            pos = b + arc;
            rot = Quaternion.LookRotation(aim - pos, Vector3.up) * Quaternion.Euler(0f, 0f, roll * e);
            if (heroFov > 0f) fov = Mathf.Lerp(heroFov, fov, e);
            if (k >= 1f) settling = false;
        }

        feel = Mathf.Lerp(feel, bike.Boosting ? boostFieldOfView : -brakeFieldOfView * bike.BrakeAmount, 1f - Mathf.Exp(-dt * 4f));
        fov += feel;
        if (caught)
        {
            caughtTime += dt;
            float e = Mathf.SmoothStep(0f, 1f, caughtTime / caughtSwing);
            // Round the side of the bike: out to the side first, then forward, never through the giant behind it.
            Vector3 side = b + new Vector3(caughtOffset.x * caughtSide, 0f, 0f);
            side.x = Mathf.Clamp(side.x, -settleSideLimit, settleSideLimit);
            side.y = caughtOffset.y;
            side.z = b.z + Mathf.Lerp(offset.z * 0.4f, caughtOffset.z, e);
            pos = Vector3.Lerp(pos, side, e);
            rot = Quaternion.Slerp(rot, Quaternion.LookRotation(b + new Vector3(0f, 1.7f, -1.4f) - pos, Vector3.up), e);
            fov = Mathf.Lerp(fov, 58f, e);
        }

        if (shakeLeft > 0f)
        {
            shakeLeft -= dt;
            float a = shakeAmp * Mathf.Clamp01(shakeLeft / shakeTime);
            float t = Time.time * 31f;
            pos += new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (2f * a);
        }

        transform.SetPositionAndRotation(pos, rot);
        cam.fieldOfView = fov;
    }
}
