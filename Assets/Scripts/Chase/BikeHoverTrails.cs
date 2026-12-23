using System;
using UnityEngine;

/// <summary>
/// The robot's hover effect, reused for the motorcycle's jumps: the same glowing trails (same <see cref="TrailStyle"/>
/// look and VFX trail material as <see cref="HoverTrails"/>, copied by the builder) stream from points under the bike
/// while it is in the air, with the hover hum fading in and out. The bike still jumps physically
/// (<see cref="BikeJump"/>); this is only the visual and sound, and it stops the moment the bike lands.
/// </summary>
public class BikeHoverTrails : MonoBehaviour
{
    [SerializeField] private BikeController bike;
    [SerializeField] private Material trailMaterial;
    [Tooltip("One trail per point under the bike (TrailStyle.bone = the point).")]
    [SerializeField] private TrailStyle[] trails = Array.Empty<TrailStyle>();
    [SerializeField] private AudioSource hoverLoop;
    [SerializeField, Range(0f, 1f)] private float hoverVolume = 0.45f;
    [SerializeField, Range(1f, 20f)] private float volumeFade = 8f;

    private TrailRenderer[] renderers = Array.Empty<TrailRenderer>();
    private MaterialPropertyBlock block;
    private Transform vfxRoot;
    private bool emitting;

    private void Awake()
    {
        if (bike == null) bike = GetComponentInParent<BikeController>();
        block = new MaterialPropertyBlock();
        vfxRoot = new GameObject($"{name}_BikeHoverVFX").transform;
        renderers = new TrailRenderer[trails.Length];
        for (int i = 0; i < trails.Length; i++)
            if (trails[i] != null && trails[i].enabled && trails[i].bone != null)
                renderers[i] = PlayerAttackEffects.CreateTrail($"BikeHoverTrail_{i}", vfxRoot, trailMaterial, trails[i], block);
        if (hoverLoop != null) { hoverLoop.loop = true; hoverLoop.volume = 0f; }
    }

    private void OnDestroy()
    {
        if (vfxRoot != null) Destroy(vfxRoot.gameObject);
    }

    private void LateUpdate()
    {
        if (bike == null) return;
        bool air = bike.Jump.Airborne && (bike.CurrentMode == BikeController.Mode.Riding || bike.CurrentMode == BikeController.Mode.Cinematic);
        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i] != null) renderers[i].transform.position = trails[i].HeadPosition;
        if (air != emitting)
        {
            emitting = air;
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                if (air) { PlayerAttackEffects.ApplyTrailStyle(r, trails[i], block); r.Clear(); }
                r.emitting = air;
                if (!air) r.Clear(); // landed: the effect ends at once
            }
        }
        if (hoverLoop != null)
        {
            float target = air ? hoverVolume : 0f;
            hoverLoop.volume = Mathf.MoveTowards(hoverLoop.volume, target, volumeFade * Time.deltaTime);
            if (hoverLoop.volume > 0.001f && !hoverLoop.isPlaying) hoverLoop.Play();
            else if (hoverLoop.volume <= 0.001f && hoverLoop.isPlaying) hoverLoop.Stop();
        }
    }
}
