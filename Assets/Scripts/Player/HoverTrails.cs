using System;
using UnityEngine;

/// <summary>
/// Hover visual: glowing motion trails streaming from the feet while the state machine is in
/// <see cref="PlayerState.Hovering"/>. Uses the same trail renderer setup, styling and material as the
/// attack trails (<see cref="PlayerAttackEffects"/>), so both effects share one look.
/// Emission stops the moment the state is left; on landing the remaining trail is cleared.
/// </summary>
[DisallowMultipleComponent]
public class HoverTrails : MonoBehaviour
{
    [SerializeField] private PlayerStateMachine stateMachine;
    [Tooltip("Material for the trails. Use the same one as PlayerAttackEffects' Trail Material.")]
    [SerializeField] private Material trailMaterial;
    [Tooltip("One trail per entry, usually one per foot.")]
    [SerializeField] private TrailStyle[] trails = Array.Empty<TrailStyle>();

    [Header("Cleanup")]
    [Tooltip("Remove the trails instantly when hover ends by landing.")]
    [SerializeField] private bool clearOnLanding = true;

    private Transform vfxRoot;
    private TrailRenderer[] renderers = Array.Empty<TrailRenderer>();
    private float lastEmit = float.NegativeInfinity;
    private MaterialPropertyBlock block;

    private void Awake()
    {
        if (stateMachine == null) stateMachine = GetComponentInParent<PlayerStateMachine>();
        block = new MaterialPropertyBlock();

        // Own unscaled root so the rig's bone scale never affects the trails.
        vfxRoot = new GameObject($"{name}_HoverVFX").transform;
        renderers = new TrailRenderer[trails.Length];
        for (int i = 0; i < trails.Length; i++)
        {
            TrailStyle s = trails[i];
            if (s != null && s.enabled && s.bone != null)
                renderers[i] = PlayerAttackEffects.CreateTrail($"HoverTrail_{i}", vfxRoot, trailMaterial, s, block);
        }
    }

    private void OnDisable() => SetEmitting(false, clear: true);

    private void OnDestroy()
    {
        if (vfxRoot != null) Destroy(vfxRoot.gameObject);
    }

    // LateUpdate: after the Animator has posed the bones.
    private void LateUpdate()
    {
        bool hovering = stateMachine != null && stateMachine.CurrentState == PlayerState.Hovering;
        bool grounded = stateMachine != null && !stateMachine.IsAirborne;

        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i] != null) renderers[i].transform.position = trails[i].HeadPosition;

        if (hovering)
        {
            SetEmitting(true, clear: false);
            lastEmit = Time.time;
        }
        else
        {
            SetEmitting(false, clear: grounded && clearOnLanding);
            // Trails only expire points while rendered; clear explicitly once fully faded.
            if (Time.time > lastEmit + MaxDuration() + 0.05f) SetEmitting(false, clear: true);
        }
    }

    private void SetEmitting(bool emit, bool clear)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            TrailRenderer r = renderers[i];
            if (r == null) continue;
            if (emit && !r.emitting)
            {
                PlayerAttackEffects.ApplyTrailStyle(r, trails[i], block); // picks up Inspector tweaks
                r.Clear(); // a new hover never connects to the previous one
            }
            r.emitting = emit;
            if (clear && r.positionCount > 0) r.Clear();
        }
    }

    private float MaxDuration()
    {
        float max = 0f;
        foreach (var t in trails) if (t != null) max = Mathf.Max(max, t.duration);
        return max;
    }
}
