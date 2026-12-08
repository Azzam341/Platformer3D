using UnityEngine;

/// <summary>
/// Bat sounds on one 3D AudioSource: a wing flap on every downstroke of <see cref="BatVisual"/> (louder in fast
/// flight, none while perched or dazed), a screech when it gets ready to dive, a whoosh as the swoop starts, a soft
/// thud when it lands, a bite when the swoop actually hits the player, a squeak when hurt and a squeal on death.
/// </summary>
[RequireComponent(typeof(EnemyBat))]
public class BatAudio : MonoBehaviour
{
    [SerializeField] private AudioSource source;
    [SerializeField] private SoundCue flap = new SoundCue();
    [SerializeField] private SoundCue screech = new SoundCue();
    [SerializeField] private SoundCue swoop = new SoundCue();
    [SerializeField] private SoundCue land = new SoundCue();
    [SerializeField] private SoundCue bite = new SoundCue();
    [SerializeField] private SoundCue hurt = new SoundCue();
    [SerializeField] private SoundCue death = new SoundCue();

    private EnemyBat bat;
    private EnemyHealth health;
    private BatVisual visual;
    private DamageSource hitbox;

    private void Awake()
    {
        bat = GetComponent<EnemyBat>();
        health = GetComponent<EnemyHealth>();
        visual = bat.Visual != null ? bat.Visual : GetComponentInChildren<BatVisual>(true);
        hitbox = bat.Hitbox != null ? bat.Hitbox : GetComponentInChildren<DamageSource>(true);
        if (source == null) source = GetComponent<AudioSource>();
    }

    private void OnEnable()
    {
        bat.StateChanged += OnStateChanged;
        if (health != null) { health.Damaged += OnDamaged; health.Died += OnDied; }
        if (visual != null) visual.Flapped += OnFlapped;
        if (hitbox != null) hitbox.DamageDealt += OnBite;
    }

    private void OnDisable()
    {
        bat.StateChanged -= OnStateChanged;
        if (health != null) { health.Damaged -= OnDamaged; health.Died -= OnDied; }
        if (visual != null) visual.Flapped -= OnFlapped;
        if (hitbox != null) hitbox.DamageDealt -= OnBite;
    }

    private void OnStateChanged(EnemyBat.State previous, EnemyBat.State current)
    {
        switch (current)
        {
            case EnemyBat.State.Screeching: screech.Play(source); break;
            case EnemyBat.State.Swooping: swoop.Play(source); break;
            case EnemyBat.State.Grounded: land.Play(source); break;
        }
    }

    private void OnFlapped(float strength) => flap.Play(source, 0.5f + 0.5f * strength);
    private void OnBite(IDamageable target, DamageInfo info) => bite.Play(source);

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        if (healthAfter > 0f) hurt.Play(source);
    }

    private void OnDied() => death.Play(source);
}
