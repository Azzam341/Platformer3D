using UnityEngine;

/// <summary>
/// Visual death handling for the new enemies. On <see cref="Health.Died"/> it disables every
/// <see cref="DamageSource"/> and <see cref="Hurtbox"/> collider below this object, spawns an optional burst
/// VFX, waits <see cref="delayBeforeShrink"/>, shrinks the root to nothing and deactivates it.
///
/// Grounding choice (kept simple): there is no controller interface. A flying enemy assigns its
/// CharacterController to <see cref="groundCheck"/>; the delay then only starts counting once that controller
/// reports grounded (or after <see cref="maxGroundWait"/> seconds as a safety net), so it is never shrunk
/// while still falling. The enemy's own controller keeps moving it down while dead.
/// </summary>
public class EnemyDeathSequence : MonoBehaviour
{
    [Tooltip("Health to listen to. Empty = the Health on this object.")]
    [SerializeField] private Health health;

    [Header("Burst")]
    [Tooltip("Optional VFX prefab spawned once (destroyed after Death Vfx Lifetime).")]
    [SerializeField] private GameObject deathVfx;
    [Tooltip("Where the burst appears. Empty = this object.")]
    [SerializeField] private Transform vfxAnchor;
    [Tooltip("Seconds until the spawned burst object is destroyed.")]
    [SerializeField, Range(0.5f, 10f)] private float deathVfxLifetime = 3f;
    [Tooltip("Spawn the burst when grounded instead of the moment of death (needs Ground Check).")]
    [SerializeField] private bool burstWhenGrounded = false;

    [Header("Timing")]
    [Tooltip("Seconds to wait (after grounding, if Ground Check is set) before shrinking.")]
    [SerializeField, Range(0f, 5f)] private float delayBeforeShrink = 0.6f;
    [Tooltip("Seconds to shrink to zero scale before the object is deactivated.")]
    [SerializeField, Range(0.05f, 3f)] private float shrinkDuration = 0.4f;

    [Header("Flying enemies")]
    [Tooltip("Optional: wait until this controller is grounded before the delay starts.")]
    [SerializeField] private CharacterController groundCheck;
    [Tooltip("Maximum seconds to wait for grounding before continuing anyway.")]
    [SerializeField, Range(0.5f, 10f)] private float maxGroundWait = 4f;

    private enum Phase { Alive, WaitingForGround, Delay, Shrinking, Done }

    private DamageSource[] damageSources;
    private Collider[] hurtboxColliders;
    private Vector3 baseScale;
    private Phase phase = Phase.Alive;
    private float timer;
    private bool burstSpawned;

    private void Awake()
    {
        if (health == null) TryGetComponent(out health);
        if (vfxAnchor == null) vfxAnchor = transform;
        baseScale = transform.localScale;
        damageSources = GetComponentsInChildren<DamageSource>(true);
        var hurtboxes = GetComponentsInChildren<Hurtbox>(true);
        hurtboxColliders = new Collider[hurtboxes.Length];
        for (int i = 0; i < hurtboxes.Length; i++) hurtboxColliders[i] = hurtboxes[i].GetComponent<Collider>();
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
        if (phase != Phase.Alive) return;
        foreach (DamageSource source in damageSources)
            if (source != null) source.enabled = false;
        foreach (Collider c in hurtboxColliders)
            if (c != null) c.enabled = false;

        timer = 0f;
        bool wait = groundCheck != null;
        phase = wait ? Phase.WaitingForGround : Phase.Delay;
        if (!(wait && burstWhenGrounded)) SpawnBurst();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        switch (phase)
        {
            case Phase.WaitingForGround:
                timer += dt;
                if (groundCheck.isGrounded || timer >= maxGroundWait)
                {
                    SpawnBurst();
                    timer = 0f;
                    phase = Phase.Delay;
                }
                break;
            case Phase.Delay:
                timer += dt;
                if (timer >= delayBeforeShrink)
                {
                    timer = 0f;
                    phase = Phase.Shrinking;
                }
                break;
            case Phase.Shrinking:
                timer += dt;
                float t = Mathf.Clamp01(timer / shrinkDuration);
                transform.localScale = baseScale * (1f - t * t);
                if (t >= 1f)
                {
                    phase = Phase.Done;
                    gameObject.SetActive(false);
                }
                break;
        }
    }

    private void SpawnBurst()
    {
        if (burstSpawned || deathVfx == null) return;
        burstSpawned = true;
        GameObject vfx = Instantiate(deathVfx, vfxAnchor.position, vfxAnchor.rotation);
        Destroy(vfx, deathVfxLifetime);
    }

    /// <summary>Hook for a respawn: restores scale and re-enables the colliders and damage sources.</summary>
    public void ResetSequence()
    {
        phase = Phase.Alive;
        timer = 0f;
        burstSpawned = false;
        transform.localScale = baseScale;
        foreach (DamageSource source in damageSources)
            if (source != null) source.enabled = true;
        foreach (Collider c in hurtboxColliders)
            if (c != null) c.enabled = true;
    }
}
