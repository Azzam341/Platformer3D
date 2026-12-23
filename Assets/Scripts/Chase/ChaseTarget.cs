using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Marks a chase enemy the bike's blaster can shoot (walkers, bats, roadside turrets). Live targets are kept in one
/// list for the blaster's aim assist (no physics queries); the target tracks its own velocity so the blaster can lead
/// moving ones (a swooping bat). When its <see cref="EnemyHealth"/> runs out, <see cref="Defeated"/> reports who did it.
/// </summary>
public class ChaseTarget : MonoBehaviour
{
    /// <summary>Every enabled target (alive or dying).</summary>
    public static readonly List<ChaseTarget> All = new List<ChaseTarget>();
    /// <summary>Raised once per life when a target's health runs out, with the damage's source.</summary>
    public static event Action<ChaseTarget, GameObject> Defeated;

    [Tooltip("Height above the object's origin the blaster aims at (m).")]
    [SerializeField] private float aimHeight = 0.8f;

    private EnemyHealth health;
    private Vector3 lastPosition;
    private bool reported;

    public Vector3 AimPoint => transform.position + Vector3.up * aimHeight;
    /// <summary>Velocity measured from the last frames (m/s).</summary>
    public Vector3 Velocity { get; private set; }
    public bool Alive => isActiveAndEnabled && (health == null || !health.IsDead);
    public EnemyHealth Health => health;

    private void Awake() => health = GetComponent<EnemyHealth>();

    private void OnEnable()
    {
        All.Add(this);
        reported = false;
        lastPosition = transform.position;
        Velocity = Vector3.zero;
        if (health != null) health.Damaged += OnDamaged;
        ChaseWorld.Shifted += OnShift;
    }

    private void OnDisable()
    {
        All.Remove(this);
        if (health != null) health.Damaged -= OnDamaged;
        ChaseWorld.Shifted -= OnShift;
    }

    private void OnShift(float dz) => lastPosition.z += dz;

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 v = (transform.position - lastPosition) / dt;
        Velocity = Vector3.Lerp(Velocity, v, 1f - Mathf.Exp(-dt * 12f));
        lastPosition = transform.position;
    }

    /// <summary>Back to a fresh life (pooled reuse).</summary>
    public void ResetTarget()
    {
        reported = false;
        lastPosition = transform.position;
        Velocity = Vector3.zero;
    }

    // Damaged is raised before the health marks itself dead, so go by the health left, not by IsDead.
    private void OnDamaged(DamageInfo info, float healthLeft)
    {
        if (reported || healthLeft > 0f) return;
        reported = true;
        Defeated?.Invoke(this, info.Source);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        All.Clear();
        Defeated = null;
    }
}
