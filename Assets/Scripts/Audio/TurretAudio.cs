using UnityEngine;

/// <summary>
/// Turret sounds on one 3D AudioSource: a lock-on beep when it spots the player, a cannon boom for every shell,
/// a reload clunk when a burst ends (the audible cue that the 1.5 s gap has started), a metal clang when hit and
/// an explosion when destroyed. Shell explosions are played by each pooled <see cref="CannonShell"/> where it lands.
/// </summary>
[RequireComponent(typeof(TurretEnemy))]
public class TurretAudio : MonoBehaviour
{
    [SerializeField] private AudioSource source;
    [SerializeField] private SoundCue lockOn = new SoundCue();
    [SerializeField] private SoundCue fire = new SoundCue();
    [SerializeField] private SoundCue reload = new SoundCue();
    [SerializeField] private SoundCue hurt = new SoundCue();
    [SerializeField] private SoundCue death = new SoundCue();

    private TurretEnemy turret;
    private EnemyHealth health;

    private void Awake()
    {
        turret = GetComponent<TurretEnemy>();
        health = GetComponent<EnemyHealth>();
        if (source == null) source = GetComponent<AudioSource>();
    }

    private void OnEnable()
    {
        turret.Spotted += OnSpotted;
        turret.Fired += OnFired;
        turret.BurstFinished += OnBurstFinished;
        if (health != null) { health.Damaged += OnDamaged; health.Died += OnDied; }
    }

    private void OnDisable()
    {
        turret.Spotted -= OnSpotted;
        turret.Fired -= OnFired;
        turret.BurstFinished -= OnBurstFinished;
        if (health != null) { health.Damaged -= OnDamaged; health.Died -= OnDied; }
    }

    private void OnSpotted() => lockOn.Play(source);
    private void OnFired(int muzzle, int shot) => fire.Play(source);
    private void OnBurstFinished() => reload.Play(source);
    private void OnDied() => death.Play(source);

    private void OnDamaged(DamageInfo info, float healthAfter)
    {
        if (healthAfter > 0f) hurt.Play(source);
    }
}
