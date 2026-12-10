using System;
using UnityEngine;

// Cues that move or disturb the comic camera (the view onto the page) and flash the screen.

/// <summary>Moves the comic camera: focus on a point of the page, zoom in or out, tilt.</summary>
[Serializable]
public class ComicCameraCue : ComicCue
{
    [Tooltip("Page point to centre on (pixels, y down). (960, 540) = the page centre.")]
    public Vector2 focus = new Vector2(960f, 540f);
    [Min(0.2f)] public float zoom = 1f;
    [Tooltip("Degrees, positive = clockwise.")]
    public float rotation;
    [Min(0f)] public float duration = 1.2f;
    public ComicEaseType ease = ComicEaseType.InOutCubic;
    [NonSerialized] private Vector2 fromFocus;
    [NonSerialized] private float fromZoom, fromRotation;

    public override float Duration => duration;

    public override void Bind(ComicRuntime rt)
    {
        // Each page starts from the neutral view; within a page a move starts where the previous one ended.
        fromFocus = rt.bindCameraFocus;
        fromZoom = rt.bindCameraZoom <= 0f ? 1f : rt.bindCameraZoom;
        fromRotation = rt.bindCameraRotation;
        rt.bindCameraFocus = focus;
        rt.bindCameraZoom = zoom;
        rt.bindCameraRotation = rotation;
    }

    public override void Apply(ComicRuntime rt, float t)
    {
        float e = ComicEase.Apply(ease, Progress(t, duration));
        rt.cameraFocus = Vector2.LerpUnclamped(fromFocus, focus, e);
        // Zoom interpolates in log space, so zooming in and out feel equally fast.
        rt.cameraZoom = Mathf.Exp(Mathf.LerpUnclamped(Mathf.Log(fromZoom), Mathf.Log(zoom), e));
        rt.cameraRotation = Mathf.LerpUnclamped(fromRotation, rotation, e);
    }
}

/// <summary>Shakes the page (impacts, explosions). Decays to nothing over Duration.</summary>
[Serializable]
public class ComicShakeCue : ComicCue
{
    [Tooltip("Peak offset in page pixels.")]
    [Min(0f)] public float amplitude = 20f;
    [Min(0.01f)] public float duration = 0.4f;
    [Min(1f)] public float frequency = 26f;

    public override float Duration => duration;

    public override void Apply(ComicRuntime rt, float t)
    {
        if (t >= duration) return;
        float d = 1f - t / duration;
        d *= d;
        float seed = start * 13.7f;
        float x = Mathf.PerlinNoise(seed, t * frequency) * 2f - 1f;
        float y = Mathf.PerlinNoise(seed + 41.3f, t * frequency) * 2f - 1f;
        float r = Mathf.PerlinNoise(seed + 77.9f, t * frequency) * 2f - 1f;
        rt.shakeOffset += new Vector2(x, y) * amplitude * d;
        rt.shakeRotation += r * amplitude * 0.04f * d;
    }
}

/// <summary>A short squash-and-stretch distortion of the whole page on a powerful impact.</summary>
[Serializable]
public class ComicJoltCue : ComicCue
{
    [Range(0f, 0.3f)] public float strength = 0.06f;
    [Min(0.01f)] public float duration = 0.35f;

    public override float Duration => duration;

    public override void Apply(ComicRuntime rt, float t)
    {
        if (t >= duration) return;
        float d = 1f - t / duration;
        d *= d;
        float osc = Mathf.Cos(t * 48f);
        rt.joltScale = new Vector2(rt.joltScale.x * (1f + strength * d * (0.6f + osc)), rt.joltScale.y * (1f - strength * d * osc * 0.8f));
        rt.joltRotation += strength * 25f * d * Mathf.Sin(t * 37f);
    }
}

/// <summary>A full-screen flash (muzzle flash, explosion, warning light). Repeat for pulsing alarm light.</summary>
[Serializable]
public class ComicFlashCue : ComicCue
{
    public Color color = Color.white;
    [Range(0f, 1f)] public float peak = 0.8f;
    [Min(0f)] public float attack = 0.03f;
    [Min(0.01f)] public float release = 0.3f;
    [Min(1)] public int repeat = 1;
    [Tooltip("Seconds between repeats.")]
    [Min(0.05f)] public float period = 0.8f;

    public override float Duration => (repeat - 1) * period + attack + release;

    public override void Apply(ComicRuntime rt, float t)
    {
        for (int i = 0; i < repeat; i++)
        {
            float local = t - i * period;
            if (local < 0f) break;
            float a = local < attack ? (attack > 0f ? local / attack : 1f) : 1f - (local - attack) / release;
            if (a > 0f) rt.AddFlash(color, peak * Mathf.Clamp01(a));
        }
    }
}
