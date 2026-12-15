using UnityEngine;

/// <summary>
/// Anything the motorcycle must not run into: a fallen log, a boulder, a walker on the road, a swooping bat. Needs a
/// trigger collider on this object or a child; the bike's own trigger finds it (<see cref="BikeController"/>).
/// A hazard hits once: the bike takes <see cref="Damage"/>, slows to <see cref="Slowdown"/> of its speed for a moment
/// and the pursuer closes in. A walker is knocked flying and dies; a bat is swatted out of the air; logs and rocks stay;
/// a turret's shell bursts. An enemy shot down by the bike's blaster is no longer a hazard (2026-12-15).
/// </summary>
public class ChaseHazard : MonoBehaviour
{
    public enum Kind { Log, Rock, Walker, Bat, Shell }

    [SerializeField] private Kind kind = Kind.Log;
    [SerializeField, Min(0f)] private float damage = 20f;
    [Tooltip("Speed multiplier right after the hit (recovers over about a second and a half).")]
    [SerializeField, Range(0.1f, 1f)] private float slowdown = 0.55f;

    public Kind HazardKind => kind;
    public float Damage => damage;
    public float Slowdown => slowdown;
    private bool active = true;
    private EnemyHealth enemyHealth;

    private void Awake() => enemyHealth = GetComponent<EnemyHealth>();

    /// <summary>False once it has hit the bike, or once the enemy it belongs to is dead: it can't hit again.</summary>
    public bool Active
    {
        get => active && (enemyHealth == null || !enemyHealth.IsDead);
        set => active = value;
    }

    /// <summary>Called by the bike when it runs into this hazard.</summary>
    public void OnBikeHit(BikeController bike)
    {
        Active = false;
        switch (kind)
        {
            case Kind.Walker:
                if (TryGetComponent(out EnemyHealth health) && !health.IsDead)
                {
                    Vector3 away = transform.position - bike.transform.position;
                    away.y = 0f;
                    if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
                    var info = new DamageInfo(9999f, bike.gameObject, transform.position, 9f, (away.normalized + Vector3.forward).normalized, 6f);
                    health.TakeDamage(info);
                }
                break;
            case Kind.Bat:
                if (TryGetComponent(out ChaseBat bat)) bat.Swat();
                break;
        }
    }

    /// <summary>Back to its pooled starting state.</summary>
    public void ResetHazard() => active = true;
}
