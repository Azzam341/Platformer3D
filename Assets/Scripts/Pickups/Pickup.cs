using UnityEngine;

/// <summary>
/// Base for collectibles: a trigger sphere the player walks through. The visual bobs and spins; when collected the
/// pickup plays its sound and a particle burst (the same particle look as the punch hits) and disappears.
/// A pickup the player can't use right now (full health, full energy cells) stays where it is, so it isn't wasted.
///
/// Dropped pickups (<see cref="Drop"/>, used by <see cref="EnemyLootDrop"/>) pop out of the enemy in a small arc,
/// settle on the ground, fly to the player when it comes close (if the player can use them) and blink out after
/// <see cref="dropLifetime"/> seconds. Pickups placed in the level never expire.
/// </summary>
[RequireComponent(typeof(SphereCollider))]
public abstract class Pickup : MonoBehaviour
{
    [Header("Look")]
    [Tooltip("The model that bobs and spins (a child).")]
    [SerializeField] private Transform visual;
    [SerializeField, Range(0f, 0.5f)] private float bobHeight = 0.12f;
    [SerializeField, Range(0f, 4f)] private float bobSpeed = 1.6f;
    [SerializeField, Range(0f, 360f)] private float spinSpeed = 90f;
    [Tooltip("Additive VFX particle material (VFX_Particle) for the collect burst.")]
    [SerializeField] private Material particleMaterial;
    [SerializeField] private ImpactSettings collectBurst = new ImpactSettings { sparkCount = 16, ringCount = 18, ringSpeed = 3f, upwardBias = 2f, forwardBias = 0f, flashSize = 0.9f };

    [Header("Sound")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip collectSound;
    [SerializeField, Range(0f, 1f)] private float volume = 0.8f;

    [Header("Dropped pickups")]
    [Tooltip("Seconds a dropped pickup stays before it blinks out (0 = forever). Placed pickups never expire.")]
    [SerializeField, Min(0f)] private float dropLifetime = 30f;
    [Tooltip("Within this distance a dropped pickup flies to the player, if the player can use it.")]
    [SerializeField, Range(0f, 6f)] private float magnetRadius = 2.5f;
    [SerializeField, Range(0f, 30f)] private float magnetSpeed = 10f;
    [SerializeField, Range(-40f, -1f)] private float gravity = -20f;

    private static ParticleSystem fxSparks, fxFlashes;
    private static MaterialPropertyBlock fxBlock;

    private SphereCollider trigger;
    private Vector3 visualBase;
    private float phase;
    private bool collected;
    private bool dropped, airborne;
    private Vector3 velocity;
    private float age;
    private PlayerController player;

    /// <summary>True if the player can use this pickup right now.</summary>
    protected abstract bool CanUse(PlayerController player);
    /// <summary>Gives the pickup to the player (only called when <see cref="CanUse"/> is true).</summary>
    protected abstract void Apply(PlayerController player);

    protected virtual void Awake()
    {
        trigger = GetComponent<SphereCollider>();
        trigger.isTrigger = true;
        if (visual != null) visualBase = visual.localPosition;
        phase = Random.value * 10f;
    }

    /// <summary>Makes a collected (pooled) pickup collectable again.</summary>
    public void ResetPickup()
    {
        CancelInvoke();
        collected = false;
        if (trigger != null) trigger.enabled = true;
        if (visual != null) visual.gameObject.SetActive(true);
    }

    /// <summary>Launches this pickup from <paramref name="from"/> (an enemy that just died) in a small arc.</summary>
    public void Drop(Vector3 from, Vector3 launchVelocity)
    {
        transform.position = from;
        velocity = launchVelocity;
        dropped = airborne = true;
        age = 0f;
    }

    private void Update()
    {
        if (collected) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (visual != null)
        {
            visual.localPosition = visualBase + Vector3.up * (Mathf.Sin((Time.time + phase) * bobSpeed * Mathf.PI) * bobHeight);
            visual.Rotate(0f, spinSpeed * dt, 0f, Space.World);
        }
        if (!dropped) return;

        age += dt;
        if (airborne) Fly(dt);
        else Magnet(dt);

        if (dropLifetime > 0f)
        {
            float left = dropLifetime - age;
            if (left <= 0f) { gameObject.SetActive(false); return; }
            if (visual != null) visual.gameObject.SetActive(left > 4f || Mathf.Repeat(age * (left < 1.5f ? 10f : 5f), 1f) > 0.3f);
        }
    }

    /// <summary>Ballistic arc until it lands on something solid.</summary>
    private void Fly(float dt)
    {
        velocity.y += gravity * dt;
        Vector3 step = velocity * dt;
        Vector3 pos = transform.position;
        const float rest = 0.45f; // height of the pickup's centre above the ground
        if (velocity.y < 0f && Physics.Raycast(pos + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, rest + 0.2f - step.y, ~(1 << 2), QueryTriggerInteraction.Ignore)
            && hit.collider.GetComponentInParent<CharacterController>() == null)
        {
            transform.position = hit.point + Vector3.up * rest;
            airborne = false;
            return;
        }
        transform.position = pos + step;
        if (transform.position.y < -60f) gameObject.SetActive(false); // fell out of the world
    }

    private void Magnet(float dt)
    {
        if (magnetRadius <= 0f) return;
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (player == null || player.IsDead || !CanUse(player)) return;
        Vector3 target = player.transform.position + Vector3.up * 0.9f;
        Vector3 to = target - transform.position;
        if (to.sqrMagnitude > magnetRadius * magnetRadius) return;
        transform.position = Vector3.MoveTowards(transform.position, target, magnetSpeed * dt);
    }

    private void OnTriggerEnter(Collider other) => TryCollect(other);
    // Stay as well: standing on a health pickup at full health collects it as soon as the player is hurt.
    private void OnTriggerStay(Collider other) => TryCollect(other);

    private void TryCollect(Collider other)
    {
        if (collected) return;
        var p = other.GetComponentInParent<PlayerController>();
        if (p == null || p.IsDead || !CanUse(p)) return;
        Apply(p);
        collected = true;
        trigger.enabled = false;
        if (visual != null) visual.gameObject.SetActive(false);
        Burst(transform.position);
        float wait = 0f;
        if (audioSource != null && collectSound != null)
        {
            audioSource.pitch = Random.Range(0.97f, 1.03f);
            audioSource.PlayOneShot(collectSound, volume);
            wait = collectSound.length + 0.1f;
        }
        if (wait > 0f) Invoke(nameof(Hide), wait); else Hide();
    }

    private void Hide() => gameObject.SetActive(false);

    private void Burst(Vector3 at)
    {
        if (particleMaterial == null) return;
        if (fxSparks == null || fxFlashes == null)
        {
            var root = new GameObject("PickupFX").transform;
            if (fxBlock == null) fxBlock = new MaterialPropertyBlock();
            fxSparks = PlayerAttackEffects.CreateImpactParticles("Pickup_Sparks", root, particleMaterial, true, 128, 3f, 0.6f, fxBlock);
            fxFlashes = PlayerAttackEffects.CreateImpactParticles("Pickup_Flash", root, particleMaterial, false, 32, 3f, 0f, fxBlock);
        }
        PlayerAttackEffects.EmitImpact(fxSparks, fxFlashes, collectBurst, at, Vector3.up);
    }
}
