using System;
using UnityEngine;

/// <summary>
/// One pooled turret cannon shell: a small metal slug with a glowing tip and a fiery smoke trail.
/// It moves itself every frame and sweeps a sphere along the step, so it never tunnels through walls or the player.
/// It hurts only the player (anything whose root is tagged "Player"); it flies through other enemies and its own
/// turret, and explodes on the first wall, floor or player it reaches.
///
/// On impact it hides its body, reports the explosion (the turret draws the sparks), plays the blast on its own
/// AudioSource and waits <see cref="linger"/> seconds for the sound and trail to finish before it goes back to the
/// pool. A shell that hits nothing fizzles out at the end of its lifetime. <see cref="Launch"/> resets every field,
/// so a reused shell never keeps old state.
/// </summary>
public class CannonShell : MonoBehaviour
{
    [Tooltip("Visible parts (body and glowing tip), hidden on impact.")]
    [SerializeField] private Renderer[] body = Array.Empty<Renderer>();
    [SerializeField] private TrailRenderer trail;
    [Tooltip("Trail look (same settings as the hover / punch trails; bone is not used).")]
    [SerializeField] private TrailStyle trailStyle = new TrailStyle();
    [Tooltip("Thickness used for hit detection (m).")]
    [SerializeField, Range(0.02f, 0.5f)] private float radius = 0.12f;
    [Tooltip("Spin around its flight axis (degrees per second), purely visual.")]
    [SerializeField, Range(0f, 2000f)] private float spin = 720f;
    [Tooltip("Upward knockback (m/s) given to the player on a hit.")]
    [SerializeField, Range(0f, 10f)] private float knockbackUp = 2.5f;

    [Header("Explosion sound")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private SoundCue explosion = new SoundCue();
    [Tooltip("Seconds the shell stays (invisible) after exploding, so its sound and trail can finish.")]
    [SerializeField, Range(0.05f, 3f)] private float linger = 0.8f;

    private static readonly RaycastHit[] Hits = new RaycastHit[16];

    private Vector3 velocity;
    private float lifeLeft, lingerLeft;
    private float damage, knockback;
    private GameObject owner;
    private Transform ownerRoot;
    private LayerMask mask;
    private Action<CannonShell> release;
    private Action<Vector3, Vector3, bool> impact;
    private bool live, lingering;
    private MaterialPropertyBlock block;

    /// <summary>True from <see cref="Launch"/> until it explodes or fizzles.</summary>
    public bool IsLive => live;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (trail != null) PlayerAttackEffects.ApplyTrailStyle(trail, trailStyle, block);
    }

    /// <summary>Fires the shell from <paramref name="position"/> along <paramref name="direction"/>. Resets all state.</summary>
    public void Launch(Vector3 position, Vector3 direction, float speed, float lifetime, float damageAmount, float knockbackSpeed,
                       GameObject shooter, LayerMask hitMask, Action<CannonShell> onRelease, Action<Vector3, Vector3, bool> onImpact)
    {
        direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        velocity = direction * speed;
        lifeLeft = lifetime;
        damage = damageAmount;
        knockback = knockbackSpeed;
        owner = shooter;
        ownerRoot = shooter != null ? shooter.transform : null;
        mask = hitMask;
        release = onRelease;
        impact = onImpact;
        live = true;
        lingering = false;
        foreach (var r in body) if (r != null) r.enabled = true;
        if (trail != null)
        {
            trail.Clear(); // no streak from where this shell was last used
            trail.emitting = true;
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (lingering)
        {
            lingerLeft -= dt;
            if (lingerLeft <= 0f) Release();
            return;
        }
        if (!live) return;

        Vector3 step = velocity * dt;
        float distance = step.magnitude;
        if (distance > 1e-6f && FindHit(transform.position, step / distance, distance, out RaycastHit hit))
        {
            Explode(hit);
            return;
        }
        transform.position += step;
        transform.Rotate(0f, 0f, spin * dt, Space.Self);
        lifeLeft -= dt;
        if (lifeLeft <= 0f) StartLinger(); // fizzles out in the air
    }

    private bool FindHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit best)
    {
        best = default;
        int count = Physics.SphereCastNonAlloc(origin, radius, direction, Hits, distance, mask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            var h = Hits[i];
            var col = h.collider;
            if (ownerRoot != null && col.transform.IsChildOf(ownerRoot)) continue; // never its own turret
            if (col.GetComponentInParent<EnemyHealth>() != null) continue;           // flies through other enemies
            if (h.distance == 0f && h.point == Vector3.zero) h.point = origin;        // started inside: hit at once
            if (h.distance < nearest) { nearest = h.distance; best = h; found = true; }
        }
        return found;
    }

    private void Explode(RaycastHit hit)
    {
        live = false; // one hit per shell
        bool damaged = false;
        var col = hit.collider;
        if (col.CompareTag("Player") || col.transform.root.CompareTag("Player"))
        {
            var target = col.GetComponentInParent<IDamageable>();
            if (target != null)
            {
                Vector3 dir = new Vector3(velocity.x, 0f, velocity.z);
                var info = new DamageInfo(damage, owner, hit.point, knockback, dir, knockbackUp);
                damaged = target.TakeDamage(info);
            }
        }
        transform.position = hit.point;
        Vector3 normal = hit.normal.sqrMagnitude > 0.01f ? hit.normal : -velocity.normalized;
        impact?.Invoke(hit.point, normal, damaged);
        explosion.Play(audioSource);
        StartLinger();
    }

    private void StartLinger()
    {
        live = false;
        lingering = true;
        lingerLeft = linger;
        impact = null;
        foreach (var r in body) if (r != null) r.enabled = false;
        if (trail != null) trail.emitting = false;
    }

    private void Release()
    {
        lingering = false;
        var r = release;
        release = null;
        r?.Invoke(this);
    }

    /// <summary>Called by the pool when the shell goes back: nothing stays visible or audible.</summary>
    public void ResetForPool()
    {
        live = lingering = false;
        velocity = Vector3.zero;
        release = null;
        impact = null;
        foreach (var r in body) if (r != null) r.enabled = false;
        if (trail != null) { trail.emitting = false; trail.Clear(); }
        if (audioSource != null) audioSource.Stop();
    }
}
