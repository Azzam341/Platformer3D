using UnityEngine;

/// <summary>
/// A bat on the motorcycle chase (the bat enemy's model and wing animation, <see cref="BatVisual"/>, with this simple
/// flight in place of its platforming AI). It waits in the trees beside the road ahead. When the bike is close it
/// screeches (the warning), then swoops low across the road at rider height, aimed at where the bike is at that
/// moment, and flies off the other side: the player must steer out of its line. Swatted (hit by the bike) or shot down
/// by the bike's blaster (one bolt), it tumbles away. Spawned and reset by the <see cref="ChaseDirector"/>.
/// </summary>
public class ChaseBat : MonoBehaviour
{
    [SerializeField] private BatVisual visual;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip screech;
    [SerializeField] private AudioClip swatSound;
    [Tooltip("Seconds of screech before the dive (the warning).")]
    [SerializeField, Range(0.2f, 2f)] private float warning = 0.75f;
    [Tooltip("Seconds to cross the road from side to side.")]
    [SerializeField, Range(0.5f, 3f)] private float crossTime = 1.5f;
    [Tooltip("Height above the road when it crosses (rider height).")]
    [SerializeField, Range(0.5f, 3f)] private float crossHeight = 1.25f;
    [SerializeField, Range(4f, 20f)] private float sideDistance = 10f;

    private enum State { Waiting, Warning, Swooping, Leaving, Swatted }
    private State state;
    private float side = 1f;
    private float timer;
    private Vector3 start, apex, end;
    private float crossLocalZ;
    private BikeController bike;
    private ChaseHazard hazard;
    private EnemyHealth health;
    private ChaseTarget shootTarget;
    private Vector3 tumble;

    private void Awake()
    {
        hazard = GetComponent<ChaseHazard>();
        health = GetComponent<EnemyHealth>();
        shootTarget = GetComponent<ChaseTarget>();
    }

    /// <summary>Places the bat at <paramref name="localZ"/> on the <paramref name="fromSide"/> (-1 left, 1 right) of the road.</summary>
    public void Configure(BikeController target, float localZ, float fromSide)
    {
        bike = target;
        side = fromSide < 0f ? -1f : 1f;
        crossLocalZ = localZ;
        state = State.Waiting;
        timer = 0f;
        transform.position = new Vector3(side * sideDistance, 5.5f, localZ);
        transform.rotation = Quaternion.LookRotation(new Vector3(-side, 0f, -0.3f));
        if (hazard == null) hazard = GetComponent<ChaseHazard>();
        if (hazard != null) hazard.ResetHazard();
        if (health != null) health.ResetHealth();
        if (shootTarget != null) shootTarget.ResetTarget();
        if (visual != null) { visual.ResetPose(); visual.SetMode(BatVisual.Mode.Perched); }
        gameObject.SetActive(true);
    }

    private void OnEnable()
    {
        ChaseWorld.Shifted += OnShift;
        if (health != null) health.Died += OnShot;
    }

    private void OnDisable()
    {
        ChaseWorld.Shifted -= OnShift;
        if (health != null) health.Died -= OnShot;
    }

    /// <summary>Shot down by the bike's blaster: it tumbles out of the air like a swatted bat.</summary>
    private void OnShot()
    {
        if (state != State.Swatted) Swat();
    }
    private void OnShift(float dz) { crossLocalZ += dz; start.z += dz; apex.z += dz; end.z += dz; }

    private void Update()
    {
        if (bike == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        switch (state)
        {
            case State.Waiting:
            {
                // Dive so that the bat is over the middle of the road when the bike gets there.
                float ahead = crossLocalZ - bike.transform.position.z;
                float speed = Mathf.Max(5f, bike.Speed);
                if (ahead > 0f && ahead / speed <= warning + crossTime * 0.5f)
                {
                    state = State.Warning;
                    timer = 0f;
                    if (visual != null) visual.SetMode(BatVisual.Mode.Screech);
                    if (audioSource != null && screech != null) audioSource.PlayOneShot(screech, 0.9f);
                }
                break;
            }
            case State.Warning:
                timer += dt;
                if (timer >= warning)
                {
                    state = State.Swooping;
                    timer = 0f;
                    // Aim the middle of the crossing at the bike's current line.
                    float aimX = Mathf.Clamp(bike.transform.position.x, -4.5f, 4.5f);
                    start = transform.position;
                    apex = new Vector3(aimX, crossHeight, crossLocalZ);
                    end = new Vector3(-side * sideDistance, 6f, crossLocalZ - 4f);
                    if (visual != null) visual.SetMode(BatVisual.Mode.Swoop);
                }
                break;
            case State.Swooping:
            {
                timer += dt;
                float t = Mathf.Clamp01(timer / crossTime);
                // Quadratic curve through the apex at the middle (rider height across the road).
                Vector3 control = 2f * apex - 0.5f * (start + end);
                Vector3 p = (1 - t) * (1 - t) * start + 2f * (1 - t) * t * control + t * t * end;
                Vector3 dir = p - transform.position;
                transform.position = p;
                if (dir.sqrMagnitude > 1e-5f) transform.rotation = Quaternion.LookRotation(dir.normalized);
                if (t >= 1f) { state = State.Leaving; timer = 0f; if (visual != null) visual.SetMode(BatVisual.Mode.Flying); }
                break;
            }
            case State.Leaving:
                timer += dt;
                transform.position += (transform.forward + Vector3.up * 0.6f) * 9f * dt;
                if (timer > 2f) gameObject.SetActive(false);
                break;
            case State.Swatted:
                timer += dt;
                tumble += Physics.gravity * dt;
                transform.position += tumble * dt;
                transform.Rotate(540f * dt, 200f * dt, 0f, Space.Self);
                if (timer > 1.6f) gameObject.SetActive(false);
                break;
        }
    }

    /// <summary>Hit by the bike: knocked out of the air.</summary>
    public void Swat()
    {
        state = State.Swatted;
        timer = 0f;
        tumble = new Vector3(side * -4f, 6f, 10f);
        if (visual != null) visual.SetMode(BatVisual.Mode.Dead);
        if (audioSource != null && swatSound != null) audioSource.PlayOneShot(swatSound, 0.9f);
    }
}
