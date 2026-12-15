using System;
using UnityEngine;

/// <summary>
/// A roadside turret's cannon shell on the motorcycle chase. It is a moving <see cref="ChaseHazard"/>: its trigger
/// meets the bike's trigger, so a hit works like running into anything else (damage, slowdown, the blink, the giant
/// gains). It bursts on the bike, on the ground or at the end of its flight, then goes back to the turret's pool.
/// </summary>
[RequireComponent(typeof(ChaseHazard))]
public class ChaseShell : MonoBehaviour
{
    [Tooltip("Visible parts (body and glowing tip), hidden when it bursts.")]
    [SerializeField] private Renderer[] body = Array.Empty<Renderer>();
    [SerializeField] private TrailRenderer trail;
    [Tooltip("Trail look (the turret shell's fiery trail).")]
    [SerializeField] private TrailStyle trailStyle = new TrailStyle();
    [SerializeField] private ImpactSettings burst = new ImpactSettings();
    [SerializeField] private AudioClip[] burstClips = Array.Empty<AudioClip>();
    [SerializeField, Range(0f, 2000f)] private float spin = 720f;

    private ChaseHazard hazard;
    private ChaseTrack track;
    private Vector3 velocity;
    private float lifeLeft;
    private bool live;
    private Action<ChaseShell> release;

    private void Awake()
    {
        hazard = GetComponent<ChaseHazard>();
        track = FindAnyObjectByType<ChaseTrack>();
        if (trail != null) PlayerAttackEffects.ApplyTrailStyle(trail, trailStyle, new MaterialPropertyBlock());
    }

    /// <summary>Fires the shell from <paramref name="position"/> with <paramref name="shellVelocity"/>.</summary>
    public void Launch(Vector3 position, Vector3 shellVelocity, float lifetime, Action<ChaseShell> onRelease)
    {
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(shellVelocity.sqrMagnitude > 1e-4f ? shellVelocity : Vector3.back));
        velocity = shellVelocity;
        lifeLeft = lifetime;
        release = onRelease;
        live = true;
        hazard.ResetHazard();
        foreach (var r in body) if (r != null) r.enabled = true;
        if (trail != null) { trail.Clear(); trail.emitting = true; }
    }

    private void Update()
    {
        if (!live) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (!hazard.Active) { Burst(true); return; } // it hit the bike (the bike made it inactive)
        transform.position += velocity * dt;
        transform.Rotate(0f, 0f, spin * dt, Space.Self);
        lifeLeft -= dt;
        Vector3 p = transform.position;
        float ground = track != null ? track.SurfaceHeight(p.x, p.z) : 0f;
        if (p.y <= ground + 0.1f) { Burst(true); return; }
        if (lifeLeft <= 0f) Burst(false);
    }

    private void Burst(bool loud)
    {
        live = false;
        hazard.Active = false;
        foreach (var r in body) if (r != null) r.enabled = false;
        if (trail != null) trail.emitting = false;
        var fx = ChaseEffects.Instance;
        if (fx != null && loud)
        {
            fx.Burst(burst, transform.position, Vector3.up);
            fx.Sound(burstClips, transform.position, 0.85f);
        }
        var r2 = release;
        release = null;
        r2?.Invoke(this);
    }

    /// <summary>Back in the pool: nothing visible, nothing live.</summary>
    public void ResetForPool()
    {
        live = false;
        if (trail != null) { trail.emitting = false; trail.Clear(); }
    }
}
