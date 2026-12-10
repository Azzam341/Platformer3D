using System;
using UnityEngine;

// Cues that put words on the page: narration captions, onomatopoeia (with their sound) and labels.

/// <summary>A narration caption box, typed on letter by letter.</summary>
[Serializable]
public class ComicCaptionCue : ComicCue
{
    [TextArea(1, 3)] public string text = "...";
    [Tooltip("Top-left corner of the caption box on the page (pixels, y down).")]
    public Vector2 position = new Vector2(120f, 100f);
    [Min(100f)] public float maxWidth = 1100f;
    [Tooltip("Letters per second (0 = all at once).")]
    [Min(0f)] public float typeSpeed = 30f;
    [Tooltip("Seconds until the caption leaves on its own. 0 = it stays until the page is cleared.")]
    [Min(0f)] public float hold;
    [Tooltip("Font size in page pixels. 0 = the theme's caption size.")]
    [Min(0f)] public float size;
    public ComicSpace space = ComicSpace.Screen;
    [NonSerialized] private ComicCaptionView view;

    public override void Bind(ComicRuntime rt)
    {
        float s = size > 0f ? size : rt.theme.captionSize;
        view = rt.AddText(new ComicCaptionView(page, rt.Parent(space), rt.theme, text, s, maxWidth));
    }

    public override void Apply(ComicRuntime rt, float t)
    {
        view.visible = true;
        view.position = position;
        float e = ComicEase.Apply(ComicEaseType.OutCubic, Progress(t, 0.3f));
        view.boxReveal = e;
        view.offset.x = -30f * (1f - e);
        view.alpha = Mathf.Clamp01(0.3f + t / 0.15f);
        view.visibleChars = typeSpeed <= 0f ? -1 : Mathf.Clamp(Mathf.FloorToInt((t - 0.15f) * typeSpeed), 0, view.length);
        if (hold > 0f && t > hold)
        {
            float k = Progress(t - hold, 0.35f);
            view.alpha *= 1f - k;
            view.offset.x += 25f * k;
            if (k >= 1f) view.visible = false;
        }
    }
}

/// <summary>How a sound-effect word enters: matched to the kind of sound it shows.</summary>
public enum ComicWordStyle
{
    [Tooltip("Hits the page oversized and settles with a shudder (impacts, doors).")] Slam,
    [Tooltip("Bursts from small to huge, white-hot, shaking (explosions, shots).")] Explode,
    [Tooltip("Blinks on and off (switches, small mechanisms).")] Flicker,
    [Tooltip("Stretched wide, then snaps back elastically (motors, whirring).")] Stretch,
    [Tooltip("Pops in with an overshoot (small sounds).")] Pop,
    [Tooltip("Letters fly in from everywhere and keep trembling (breaking glass).")] Shatter,
    [Tooltip("Letters appear one after another (footsteps, running).")] Trail,
    [Tooltip("Fades in and trembles slowly (hums, drones).")] Rumble
}

public enum ComicWordExit { Fade, Burst, Drop, Scatter }

/// <summary>
/// An onomatopoeia and its sound, as one event: the word is drawn and the sound starts in the same frame, so the
/// two can never drift apart. Leave the clip empty for a silent word, or the text empty for a sound without a word.
/// </summary>
[Serializable]
public class ComicWordCue : ComicCue
{
    public string text = "BANG!";
    [Tooltip("Centre of the word on the page (pixels, y down).")]
    public Vector2 position = new Vector2(960f, 540f);
    [Tooltip("Tilt in degrees (positive = clockwise).")]
    public float rotation = -8f;
    [Min(10f)] public float size = 150f;
    public Color color = new Color(1f, 0.92f, 0.3f, 1f);
    public ComicWordStyle style = ComicWordStyle.Slam;
    [Tooltip("Seconds the word stays before its exit.")]
    [Min(0f)] public float hold = 0.9f;
    public ComicWordExit exit = ComicWordExit.Fade;
    [Min(0.01f)] public float exitDuration = 0.25f;
    public AudioClip sound;
    [Range(0f, 1f)] public float volume = 1f;
    [Range(0.5f, 2f)] public float pitch = 1f;
    public ComicSpace space = ComicSpace.Page;
    [NonSerialized] private ComicWordView view;

    public override float Duration => hold + exitDuration;

    public override void Bind(ComicRuntime rt)
    {
        if (string.IsNullOrEmpty(text)) return;
        view = rt.AddText(new ComicWordView(page, rt.Parent(space), rt.theme, text, size, color, Mathf.RoundToInt(start * 1000f)));
    }

    public override void Trigger(ComicRuntime rt) => rt.PlayOneShot(sound, volume, pitch);

    public override void Apply(ComicRuntime rt, float t)
    {
        if (view == null) return;
        if (t >= hold + exitDuration) { view.visible = false; return; }
        view.visible = true;
        view.position = position;
        view.rotation = rotation;
        view.color = color;
        switch (style)
        {
            case ComicWordStyle.Slam:
            {
                float e = ComicEase.Apply(ComicEaseType.OutCubic, Progress(t, 0.12f));
                view.scale = Vector2.one * Mathf.Lerp(2.6f, 1f, e);
                view.alpha = 0.4f + 0.6f * Progress(t, 0.04f);
                view.jitter = 12f * Decay(t, 0.4f);
                break;
            }
            case ComicWordStyle.Explode:
            {
                float s = t < 0.09f ? Mathf.Lerp(0.3f, 1.3f, ComicEase.Apply(ComicEaseType.OutQuad, t / 0.09f))
                                    : Mathf.Lerp(1.3f, 1.12f, ComicEase.Apply(ComicEaseType.OutCubic, Progress(t - 0.09f, 0.35f)));
                view.scale = Vector2.one * s;
                view.rotation += 7f * Mathf.Sin(t * 42f) * Decay(t, 0.6f);
                view.jitter = 20f * Decay(t, 0.7f) + 2f;
                view.color = Color.Lerp(Color.white, color, Progress(t, 0.22f));
                break;
            }
            case ComicWordStyle.Flicker:
            {
                if (t < 0.22f && Mathf.FloorToInt(t * 30f) % 2 == 1) view.alpha = 0.1f;
                view.jitter = 3f * Decay(t, 0.2f);
                break;
            }
            case ComicWordStyle.Stretch:
            {
                float e = ComicEase.Apply(ComicEaseType.OutElastic, Progress(t, 0.7f));
                view.scale = new Vector2(Mathf.LerpUnclamped(2.2f, 1f, e), Mathf.LerpUnclamped(0.45f, 1f, e));
                view.jitter = 4f;
                break;
            }
            case ComicWordStyle.Pop:
                view.scale = Vector2.one * Mathf.LerpUnclamped(0.15f, 1f, ComicEase.Apply(ComicEaseType.OutBackStrong, Progress(t, 0.22f)));
                break;
            case ComicWordStyle.Shatter:
                view.scatter = 1f - ComicEase.Apply(ComicEaseType.OutCubic, Progress(t, 0.18f));
                view.jitter = 8f * Decay(t, 0.7f) + 1.5f;
                break;
            case ComicWordStyle.Trail:
            {
                float rate = Mathf.Max(1f, text.Length / 0.7f);
                view.visibleChars = Mathf.Clamp(1 + Mathf.FloorToInt(t * rate), 1, text.Length);
                view.jitter = 2f;
                break;
            }
            case ComicWordStyle.Rumble:
                view.alpha = 0.35f + 0.65f * Progress(t, 0.3f);
                view.jitter = 3.5f;
                break;
        }
        if (t > hold)
        {
            float k = Progress(t - hold, exitDuration);
            switch (exit)
            {
                case ComicWordExit.Burst: view.scale *= 1f + 0.45f * k; break;
                case ComicWordExit.Drop: view.offset.y += 260f * k * k; view.rotation += 18f * k; break;
                case ComicWordExit.Scatter: view.scatter = Mathf.Max(view.scatter, k); break;
            }
            view.alpha *= 1f - k;
        }
    }

    private static float Decay(float t, float d)
    {
        float k = Mathf.Clamp01(1f - t / d);
        return k * k;
    }
}

/// <summary>A label: a blinking alarm banner, text on a monitor, or a line of the chapter title card.</summary>
[Serializable]
public class ComicLabelCue : ComicCue
{
    public string text = "WARNING";
    public ComicLabelStyle style = ComicLabelStyle.Alert;
    [Tooltip("Centre of the label (pixels, y down).")]
    public Vector2 position = new Vector2(960f, 540f);
    public float rotation;
    [Min(8f)] public float size = 56f;
    [Tooltip("Text colour (alpha 0 = the theme's colour for the style).")]
    public Color color = new Color(0f, 0f, 0f, 0f);
    [Tooltip("Seconds the label stays. 0 = until the page is cleared.")]
    [Min(0f)] public float hold;
    [Tooltip("Seconds per blink (0 = steady).")]
    [Min(0f)] public float blinkPeriod;
    public ComicSpace space = ComicSpace.Page;
    [NonSerialized] private ComicLabelView view;

    public override void Bind(ComicRuntime rt)
    {
        Color c = color;
        if (c.a <= 0f)
            c = style == ComicLabelStyle.Alert ? rt.theme.alertTextColor
              : style == ComicLabelStyle.Monitor ? new Color(1f, 0.25f, 0.2f, 1f)
              : style == ComicLabelStyle.Title ? rt.theme.titleColor
              : style == ComicLabelStyle.Kicker ? rt.theme.titleAccentColor
              : rt.theme.captionTextColor;
        view = rt.AddText(new ComicLabelView(page, rt.Parent(space), rt.theme, style, text, size, c));
    }

    public override void Apply(ComicRuntime rt, float t)
    {
        view.visible = true;
        view.position = position;
        view.rotation = rotation;
        bool blinkOff = blinkPeriod > 0f && Mathf.FloorToInt(t / blinkPeriod) % 2 == 1;
        switch (style)
        {
            case ComicLabelStyle.Alert:
                view.boxReveal = ComicEase.Apply(ComicEaseType.OutCubic, Progress(t, 0.2f));
                view.scale = Vector2.one * Mathf.Lerp(1.15f, 1f, Progress(t, 0.15f));
                view.textAlpha = t < 0.08f ? 0f : 1f;
                view.boxAlpha = blinkOff ? 0.35f : 0.96f;
                break;
            case ComicLabelStyle.Monitor:
                view.visibleChars = Mathf.Clamp(Mathf.FloorToInt(t * 45f), 0, view.length);
                view.textAlpha = (t < 0.25f && Mathf.FloorToInt(t * 24f) % 2 == 1) || blinkOff ? 0.25f : 1f;
                break;
            case ComicLabelStyle.Kicker:
                view.visibleChars = Mathf.Clamp(Mathf.FloorToInt(t * 28f) + 1, 0, view.length);
                view.alpha = Progress(t, 0.2f);
                view.offset.x = -40f * (1f - ComicEase.Apply(ComicEaseType.OutCubic, Progress(t, 0.4f)));
                break;
            case ComicLabelStyle.Title:
            {
                float e = ComicEase.Apply(ComicEaseType.OutCubic, Progress(t, 0.3f));
                view.scale = Vector2.one * Mathf.Lerp(1.25f, 1f, e);
                view.alpha = e;
                view.offset.x = 60f * (1f - e);
                view.boxReveal = ComicEase.Apply(ComicEaseType.OutCubic, Progress(t - 0.15f, 0.35f));
                break;
            }
            case ComicLabelStyle.Subtitle:
                view.alpha = Progress(t, 0.45f);
                view.offset.y = 14f * (1f - ComicEase.Apply(ComicEaseType.OutCubic, Progress(t, 0.45f)));
                break;
        }
        if (hold > 0f && t > hold)
        {
            float k = Progress(t - hold, 0.45f);
            view.alpha *= 1f - k;
            if (k >= 1f) view.visible = false;
        }
    }
}
