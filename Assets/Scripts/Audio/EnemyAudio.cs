using UnityEngine;

/// <summary>
/// Robot walker sounds: mechanical footsteps paced by the distance actually walked (so they speed up and slow
/// down with the walker and stop when it stands still or is powered down), an attack sound when its contact
/// hitbox actually damages the player, and a shutdown sound on death. Uses one 3D AudioSource on the enemy.
/// </summary>
[RequireComponent(typeof(EnemyChaser))]
public class EnemyAudio : MonoBehaviour
{
    [SerializeField] private AudioSource source;
    [SerializeField] private SoundCue step = new SoundCue();
    [SerializeField] private SoundCue attack = new SoundCue();
    [SerializeField] private SoundCue death = new SoundCue();
    [Tooltip("Metres walked per footstep sound.")]
    [SerializeField, Range(0.2f, 3f)] private float stepDistance = 0.75f;
    [Tooltip("Ground speed (m/s) below which no footsteps play.")]
    [SerializeField, Range(0f, 2f)] private float minStepSpeed = 0.3f;

    private EnemyChaser chaser;
    private EnemyHealth health;
    private DamageSource[] hitboxes;
    private float walked;

    private void Awake()
    {
        chaser = GetComponent<EnemyChaser>();
        health = GetComponent<EnemyHealth>();
        hitboxes = GetComponentsInChildren<DamageSource>(true);
    }

    private void OnEnable()
    {
        if (health != null) health.Died += OnDied;
        foreach (var h in hitboxes) h.DamageDealt += OnDamageDealt;
    }

    private void OnDisable()
    {
        if (health != null) health.Died -= OnDied;
        foreach (var h in hitboxes) h.DamageDealt -= OnDamageDealt;
    }

    private void Update()
    {
        if (chaser.CurrentState == EnemyChaser.State.Dead || !chaser.IsGrounded) return;
        float speed = chaser.GroundSpeed;
        if (speed < minStepSpeed) return;
        walked += speed * Time.deltaTime;
        if (walked < stepDistance) return;
        walked -= stepDistance;
        step.Play(source, Mathf.Clamp01(0.5f + speed / 5f));
    }

    private void OnDamageDealt(IDamageable target, DamageInfo info) => attack.Play(source);
    private void OnDied() => death.Play(source);
}
