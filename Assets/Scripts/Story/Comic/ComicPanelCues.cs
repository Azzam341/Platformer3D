using System;
using System.Collections.Generic;
using UnityEngine;

// Cues that place, move, reveal and remove panels and their layers.

/// <summary>A panel enters the page with one of the entrance moves (slide, snap, slam, unfold, wipe...).</summary>
[Serializable]
public class ComicPanelInCue : ComicCue
{
    public string panel;
    public ComicEntrance entrance = ComicEntrance.SnapFromRight;
    [Min(0f)] public float duration = 0.35f;
    [NonSerialized] private ComicPanelView view;

    public override float Duration => duration;

    public override void Bind(ComicRuntime rt) => view = rt.FindPanel(page, panel);

    public override void Apply(ComicRuntime rt, float t)
    {
        if (view == null) return;
        view.visible = true;
        view.lifeTime = t;
        float k = Progress(t, duration);
        Rect r = view.rect;
        float W = ComicLayout.PageWidth, H = ComicLayout.PageHeight, m = 140f;
        switch (entrance)
        {
            case ComicEntrance.Fade: view.alpha *= ComicEase.Apply(ComicEaseType.OutQuad, k); break;
            case ComicEntrance.FadeFromBlack: view.brightness *= ComicEase.Apply(ComicEaseType.InOutQuad, k); break;
            case ComicEntrance.SlideFromLeft: view.offset.x -= (r.xMax + m) * (1f - ComicEase.Apply(ComicEaseType.OutCubic, k)); break;
            case ComicEntrance.SlideFromRight: view.offset.x += (W - r.xMin + m) * (1f - ComicEase.Apply(ComicEaseType.OutCubic, k)); break;
            case ComicEntrance.SlideFromTop: view.offset.y -= (r.yMax + m) * (1f - ComicEase.Apply(ComicEaseType.OutCubic, k)); break;
            case ComicEntrance.SlideFromBottom: view.offset.y += (H - r.yMin + m) * (1f - ComicEase.Apply(ComicEaseType.OutCubic, k)); break;
            case ComicEntrance.SnapFromLeft: view.offset.x -= (r.xMax + m) * (1f - ComicEase.Apply(ComicEaseType.OutBack, k)); break;
            case ComicEntrance.SnapFromRight: view.offset.x += (W - r.xMin + m) * (1f - ComicEase.Apply(ComicEaseType.OutBack, k)); break;
            case ComicEntrance.SnapFromTop: view.offset.y -= (r.yMax + m) * (1f - ComicEase.Apply(ComicEaseType.OutBack, k)); break;
            case ComicEntrance.SnapFromBottom: view.offset.y += (H - r.yMin + m) * (1f - ComicEase.Apply(ComicEaseType.OutBack, k)); break;
            case ComicEntrance.Slam:
            {
                float e = ComicEase.Apply(ComicEaseType.OutCubic, k);
                view.scale *= Mathf.Lerp(1.7f, 1f, e);
                view.alpha *= Mathf.Clamp01(k * 4f);
                break;
            }
            case ComicEntrance.DropSlam:
                view.offset.y -= (r.yMax + m) * (1f - ComicEase.Apply(ComicEaseType.OutBounce, k));
                break;
            case ComicEntrance.SpinSlam:
            {
                float e = ComicEase.Apply(ComicEaseType.OutBack, k);
                view.extraRotation += 28f * (1f - e);
                view.scale *= Mathf.Lerp(1.45f, 1f, ComicEase.Apply(ComicEaseType.OutCubic, k));
                view.alpha *= Mathf.Clamp01(k * 4f);
                break;
            }
            case ComicEntrance.Pop: view.scale *= ComicEase.Apply(ComicEaseType.OutBackStrong, k); break;
            case ComicEntrance.UnfoldHorizontal: view.scale.x *= ComicEase.Apply(ComicEaseType.OutCubic, k); break;
            case ComicEntrance.UnfoldVertical: view.scale.y *= ComicEase.Apply(ComicEaseType.OutCubic, k); break;
            case ComicEntrance.WipeLeftToRight: view.reveal = new Rect(0f, 0f, ComicEase.Apply(ComicEaseType.InOutCubic, k), 1f); break;
            case ComicEntrance.WipeRightToLeft:
            {
                float e = ComicEase.Apply(ComicEaseType.InOutCubic, k);
                view.reveal = new Rect(1f - e, 0f, e, 1f);
                break;
            }
            case ComicEntrance.WipeTopToBottom:
            {
                float e = ComicEase.Apply(ComicEaseType.InOutCubic, k);
                view.reveal = new Rect(0f, 1f - e, 1f, e);
                break;
            }
            case ComicEntrance.WipeBottomToTop: view.reveal = new Rect(0f, 0f, 1f, ComicEase.Apply(ComicEaseType.InOutCubic, k)); break;
            case ComicEntrance.SplitHorizontal:
            {
                float e = ComicEase.Apply(ComicEaseType.OutCubic, k);
                view.reveal = new Rect(0.5f - e * 0.5f, 0f, e, 1f);
                break;
            }
            case ComicEntrance.SplitVertical:
            {
                float e = ComicEase.Apply(ComicEaseType.OutCubic, k);
                view.reveal = new Rect(0f, 0.5f - e * 0.5f, 1f, e);
                break;
            }
            case ComicEntrance.Flicker:
                if (k < 1f)
                {
                    int step = Mathf.FloorToInt(k * 7f);
                    view.alpha *= (step % 2 == 0) ? 1f : 0.15f;
                }
                break;
        }
    }
}

/// <summary>Moves (and resizes or tilts) a placed panel, for example expanding the final panel to the full screen.</summary>
[Serializable]
public class ComicPanelMoveCue : ComicCue
{
    public string panel;
    [Tooltip("Target rect on the page (pixels from the top-left, y down).")]
    public Rect to = new Rect(0f, 0f, 1920f, 1080f);
    public float rotation;
    [Min(0f)] public float duration = 0.8f;
    public ComicEaseType ease = ComicEaseType.InOutCubic;
    [NonSerialized] private ComicPanelView view;
    [NonSerialized] private Rect from;
    [NonSerialized] private float fromRotation;

    public override float Duration => duration;

    public override void Bind(ComicRuntime rt)
    {
        view = rt.FindPanel(page, panel);
        if (view == null) return;
        from = view.bindRect;
        fromRotation = view.bindRotation;
        view.bindRect = to;
        view.bindRotation = rotation;
    }

    public override void Apply(ComicRuntime rt, float t)
    {
        if (view == null) return;
        float e = ComicEase.Apply(ease, Progress(t, duration));
        view.rect = new Rect(Vector2.LerpUnclamped(from.position, to.position, e), Vector2.LerpUnclamped(from.size, to.size, e));
        view.rotation = Mathf.LerpUnclamped(fromRotation, rotation, e);
    }
}

/// <summary>Changes the light on a panel's art: dim it, bring it up from darkness, or flicker it on.</summary>
[Serializable]
public class ComicPanelTintCue : ComicCue
{
    public string panel;
    public Color tint = Color.white;
    [Min(0f)] public float duration = 0.6f;
    [Tooltip("Flicker like a failing light before settling.")]
    public bool flicker;
    [NonSerialized] private ComicPanelView view;
    [NonSerialized] private Color from;

    public override float Duration => duration;

    public override void Bind(ComicRuntime rt)
    {
        view = rt.FindPanel(page, panel);
        if (view == null) return;
        from = view.bindTint;
        view.bindTint = tint;
    }

    public override void Apply(ComicRuntime rt, float t)
    {
        if (view == null) return;
        float k = Progress(t, duration);
        float e = ComicEase.Apply(ComicEaseType.InOutQuad, k);
        if (flicker && k < 1f)
        {
            int step = Mathf.FloorToInt(k * 9f);
            e = step % 3 == 1 ? 0.15f : step % 3 == 2 ? Mathf.Min(1f, e + 0.4f) : e;
        }
        view.tint = Color.LerpUnclamped(from, tint, e);
    }
}

public enum ComicLayerMode { Fade, Flicker, Pulse }

/// <summary>Fades, flickers or pulses one layer of a panel (eyes lighting up, an energy cell waking).</summary>
[Serializable]
public class ComicLayerCue : ComicCue
{
    public string panel;
    public string layer;
    [Range(0f, 1f)] public float alpha = 1f;
    [Min(0f)] public float duration = 0.5f;
    public ComicLayerMode mode = ComicLayerMode.Fade;
    [Tooltip("Pulse: seconds per pulse after the layer has reached its alpha.")]
    [Min(0.05f)] public float period = 0.8f;
    [NonSerialized] private ComicLayerView view;
    [NonSerialized] private float from;

    public override float Duration => duration;

    public override void Bind(ComicRuntime rt)
    {
        var p = rt.FindPanel(page, panel);
        view = p?.FindLayer(layer);
        if (view == null) { Debug.LogWarning($"Comic: panel '{panel}' has no layer '{layer}'."); return; }
        from = view.bindAlpha;
        view.bindAlpha = alpha;
    }

    public override void Apply(ComicRuntime rt, float t)
    {
        if (view == null) return;
        float k = Progress(t, duration);
        float a = Mathf.Lerp(from, alpha, ComicEase.Apply(ComicEaseType.InOutQuad, k));
        if (mode == ComicLayerMode.Flicker && k < 1f)
        {
            int step = Mathf.FloorToInt(k * 10f);
            if (step % 2 == 1) a *= 0.2f;
        }
        if (mode == ComicLayerMode.Pulse && k >= 1f)
            a *= 0.75f + 0.25f * Mathf.Cos((t - duration) / period * Mathf.PI * 2f);
        view.alpha = a;
    }
}

public enum ComicPanelExit { Cut, Fade, Fall, SlideLeft, SlideRight, SlideUp, SlideDown, Shrink }

/// <summary>One panel leaves the page on its own (the rest stays).</summary>
[Serializable]
public class ComicPanelOutCue : ComicCue
{
    public string panel;
    public ComicPanelExit exit = ComicPanelExit.Fade;
    [Min(0f)] public float duration = 0.4f;
    [NonSerialized] private ComicPanelView view;

    public override float Duration => duration;

    public override void Bind(ComicRuntime rt) => view = rt.FindPanel(page, panel);

    public override void Apply(ComicRuntime rt, float t)
    {
        if (view == null) return;
        ComicClearPageCue.ApplyExit(view, ExitFor(exit), t, duration, 7);
    }

    private static ComicPageExit ExitFor(ComicPanelExit e)
    {
        switch (e)
        {
            case ComicPanelExit.Cut: return ComicPageExit.Cut;
            case ComicPanelExit.Fall: return ComicPageExit.FallAway;
            case ComicPanelExit.SlideLeft: return ComicPageExit.SlideLeft;
            case ComicPanelExit.SlideRight: return ComicPageExit.SlideRight;
            case ComicPanelExit.SlideUp: return ComicPageExit.SlideUp;
            case ComicPanelExit.SlideDown: return ComicPageExit.SlideDown;
            case ComicPanelExit.Shrink: return ComicPageExit.None;
            default: return ComicPageExit.FadeBlack;
        }
    }
}

/// <summary>
/// Clears the page: every panel (except the ones kept) and every text of the page leave together, staggered.
/// Added automatically at the end of each page from the page's Exit settings; can also be placed by hand.
/// </summary>
[Serializable]
public class ComicClearPageCue : ComicCue
{
    public ComicPageExit exit = ComicPageExit.FallAway;
    [Min(0f)] public float duration = 0.6f;
    [Tooltip("Panel ids that stay on the page.")]
    public List<string> keep = new List<string>();
    [NonSerialized] public bool implicitExit;
    [NonSerialized] private readonly List<ComicPanelView> targets = new List<ComicPanelView>();
    [NonSerialized] private readonly List<ComicTextView> textTargets = new List<ComicTextView>();

    public override float Duration => duration;

    public override void Bind(ComicRuntime rt)
    {
        targets.Clear();
        textTargets.Clear();
        var all = new List<ComicPanelView>();
        rt.PanelsOfPage(page, all);
        foreach (var p in all) if (keep == null || !keep.Contains(p.def.id)) targets.Add(p);
        rt.TextsOfPage(page, textTargets);
    }

    public override void Apply(ComicRuntime rt, float t)
    {
        float stagger = targets.Count > 1 ? Mathf.Min(0.06f, duration * 0.4f / (targets.Count - 1)) : 0f;
        for (int i = 0; i < targets.Count; i++)
        {
            // FallAway drops the last-placed panel first, like a stack collapsing.
            int order = exit == ComicPageExit.FallAway ? targets.Count - 1 - i : i;
            float local = t - order * stagger;
            if (local < 0f) continue;
            ApplyExit(targets[i], exit, local, Mathf.Max(0.01f, duration - (targets.Count - 1) * stagger), i * 7 + page * 131);
        }
        float k = Progress(t, duration * 0.6f);
        foreach (var tx in textTargets)
        {
            if (exit == ComicPageExit.Cut) { if (t >= duration) tx.visible = false; continue; }
            tx.alpha *= 1f - k;
            if (t >= duration) tx.visible = false;
        }
    }

    /// <summary>Exit motion of one panel, <paramref name="t"/> seconds into an exit lasting <paramref name="duration"/>.</summary>
    public static void ApplyExit(ComicPanelView v, ComicPageExit exit, float t, float duration, int seed)
    {
        if (t >= duration) { v.visible = false; return; }
        float k = Mathf.Clamp01(t / duration);
        switch (exit)
        {
            case ComicPageExit.Cut: break;
            case ComicPageExit.FadeBlack:
                v.alpha *= 1f - ComicEase.Apply(ComicEaseType.InQuad, k);
                v.brightness *= 1f - k;
                break;
            case ComicPageExit.FallAway:
            {
                float side = ComicEase.Hash(seed) >= 0f ? 1f : -1f;
                v.offset.y += -120f * t + 0.5f * 6200f * t * t; // a small hop, then gravity
                v.offset.x += side * 160f * t;
                v.extraRotation += side * (12f + 10f * Mathf.Abs(ComicEase.Hash(seed + 3))) * k * 2.2f;
                v.alpha *= 1f - Mathf.Clamp01((k - 0.65f) / 0.35f);
                break;
            }
            case ComicPageExit.SlideLeft: v.offset.x -= 2300f * ComicEase.Apply(ComicEaseType.InCubic, k); break;
            case ComicPageExit.SlideRight: v.offset.x += 2300f * ComicEase.Apply(ComicEaseType.InCubic, k); break;
            case ComicPageExit.SlideUp: v.offset.y -= 1500f * ComicEase.Apply(ComicEaseType.InCubic, k); break;
            case ComicPageExit.SlideDown: v.offset.y += 1500f * ComicEase.Apply(ComicEaseType.InCubic, k); break;
            default: // shrink away
                v.scale *= 1f - ComicEase.Apply(ComicEaseType.InCubic, k);
                break;
        }
    }
}
