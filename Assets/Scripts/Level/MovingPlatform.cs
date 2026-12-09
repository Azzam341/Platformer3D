using UnityEngine;

/// <summary>
/// A platform (log raft, stone slab...) that travels back and forth between its start position and
/// start + <see cref="travel"/>, easing in and out and pausing at each end, and carries anything standing on it.
///
/// Riders are CharacterControllers (the player, a walker) whose feet are inside a thin box just above the
/// <see cref="surface"/> collider's top face. The platform runs before the player (execution order -60): it moves,
/// syncs its collider, then moves each rider by the same horizontal step (plus a small downward nudge so the rider
/// stays grounded). The player controller then runs as usual on top of a platform that has already moved, so
/// jumping, hovering, shooting and the melee combo all work while riding.
///
/// Only the platform root moves (no rotation). An optional <see cref="visual"/> child bobs gently on the water;
/// the collider never bobs, so the standing height is constant. Movement uses scaled time, so it stops while the
/// game is paused. Time is shared by every platform from level load, so <see cref="startPhase"/> sets their
/// relative timing exactly.
/// </summary>
[DefaultExecutionOrder(-60)]
public class MovingPlatform : MonoBehaviour
{
    [Header("Path")]
    [Tooltip("World-space offset from the start position to the far end of the trip.")]
    [SerializeField] private Vector3 travel = new Vector3(6f, 0f, 0f);
    [Tooltip("Seconds for one trip (start to far end).")]
    [SerializeField, Min(0.1f)] private float travelTime = 3f;
    [Tooltip("Seconds it waits at each end.")]
    [SerializeField, Min(0f)] private float pauseTime = 0.8f;
    [Tooltip("Where in the cycle it starts (0 = waiting at the start, 0.5 = waiting at the far end).")]
    [SerializeField, Range(0f, 1f)] private float startPhase = 0f;

    [Header("Riders")]
    [Tooltip("Collider whose top face riders stand on. Found on this object if empty.")]
    [SerializeField] private BoxCollider surface;
    [Tooltip("Height of the rider check above the top face (m).")]
    [SerializeField, Range(0.05f, 1f)] private float riderCheckHeight = 0.3f;

    [Header("Visual bob (optional)")]
    [Tooltip("Child that bobs and rocks a little, like a raft on water. Its colliders are not moved separately.")]
    [SerializeField] private Transform visual;
    [SerializeField, Range(0f, 0.2f)] private float bobHeight = 0.05f;
    [SerializeField, Range(0f, 5f)] private float bobDegrees = 1.2f;
    [SerializeField, Range(0.05f, 2f)] private float bobFrequency = 0.45f;

    private static readonly Collider[] Overlaps = new Collider[16];
    private readonly CharacterController[] riders = new CharacterController[8];

    private Vector3 start;
    private Vector3 visualBase;
    private Quaternion visualBaseRotation;
    private float clock;

    /// <summary>World-space movement of this frame (zero while paused at an end).</summary>
    public Vector3 FrameDelta { get; private set; }
    public Vector3 StartPosition => start;
    public Vector3 EndPosition => start + travel;

    private void Awake()
    {
        start = transform.position;
        if (surface == null) surface = GetComponent<BoxCollider>();
        if (visual != null)
        {
            visualBase = visual.localPosition;
            visualBaseRotation = visual.localRotation;
        }
        clock = startPhase * CycleLength;
        transform.position = PositionAt(clock);
    }

    private float CycleLength => 2f * (travelTime + pauseTime);

    /// <summary>Position at cycle time t: pause at start, travel out, pause at the end, travel back.</summary>
    private Vector3 PositionAt(float t)
    {
        float cycle = CycleLength;
        t = Mathf.Repeat(t, cycle);
        float s;
        if (t < pauseTime) s = 0f;
        else if (t < pauseTime + travelTime) s = Ease((t - pauseTime) / travelTime);
        else if (t < 2f * pauseTime + travelTime) s = 1f;
        else s = 1f - Ease((t - 2f * pauseTime - travelTime) / travelTime);
        return start + travel * s;
    }

    private static float Ease(float x) => x * x * (3f - 2f * x);

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        clock += dt;
        Vector3 target = PositionAt(clock);
        Vector3 delta = target - transform.position;
        FrameDelta = delta;

        int riderCount = FindRiders();
        if (delta.sqrMagnitude > 0f)
        {
            transform.position = target;
            Physics.SyncTransforms(); // the riders' Move below must see the platform where it is now
            for (int i = 0; i < riderCount; i++)
            {
                var cc = riders[i];
                if (cc != null && cc.enabled) cc.Move(delta + Vector3.down * 0.02f);
                riders[i] = null;
            }
        }
        else
        {
            for (int i = 0; i < riderCount; i++) riders[i] = null;
        }

        if (visual != null && (bobHeight > 0f || bobDegrees > 0f))
        {
            float w = clock * bobFrequency * Mathf.PI * 2f;
            visual.localPosition = visualBase + Vector3.up * (Mathf.Sin(w) * bobHeight);
            visual.localRotation = visualBaseRotation * Quaternion.Euler(Mathf.Sin(w * 0.7f + 1.1f) * bobDegrees, 0f, Mathf.Sin(w * 0.9f) * bobDegrees);
        }
    }

    /// <summary>CharacterControllers standing on the top face (feet within the check band above it).</summary>
    private int FindRiders()
    {
        if (surface == null) return 0;
        Bounds b = surface.bounds;
        float top = b.max.y;
        Vector3 centre = new Vector3(b.center.x, top + riderCheckHeight * 0.5f, b.center.z);
        Vector3 half = new Vector3(Mathf.Max(0.05f, b.extents.x - 0.02f), riderCheckHeight * 0.5f, Mathf.Max(0.05f, b.extents.z - 0.02f));
        int hits = Physics.OverlapBoxNonAlloc(centre, half, Overlaps, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        int count = 0;
        for (int i = 0; i < hits && count < riders.Length; i++)
        {
            var cc = Overlaps[i] as CharacterController;
            if (cc == null) continue;
            // Standing on it, not brushing its side: the controller's feet are at or above the top face.
            float feet = cc.transform.position.y + (cc.center.y - cc.height * 0.5f) * cc.transform.lossyScale.y;
            if (feet < top - 0.15f) continue;
            bool duplicate = false;
            for (int k = 0; k < count; k++) if (riders[k] == cc) { duplicate = true; break; }
            if (!duplicate) riders[count++] = cc;
        }
        return count;
    }

    private void OnDrawGizmos()
    {
        Vector3 a = Application.isPlaying ? start : transform.position;
        Vector3 b = a + travel;
        Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.8f);
        Gizmos.DrawLine(a, b);
        Gizmos.DrawWireSphere(a, 0.25f);
        Gizmos.DrawWireSphere(b, 0.25f);
        var box = surface != null ? surface : GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.matrix = Matrix4x4.TRS(b, transform.rotation, transform.lossyScale);
        Gizmos.DrawWireCube(box.center, box.size);
    }
}
