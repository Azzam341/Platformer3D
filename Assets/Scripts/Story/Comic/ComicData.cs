using System;
using System.Collections.Generic;
using UnityEngine;

// Serializable data that makes up a ComicSequence: pages, the panels laid out on them and their art layers.
// Positions are in page pixels on a 1920 x 1080 page, measured from the top-left corner (x right, y down), the way
// comic pages are drawn. The player scales the page to fit the screen.

/// <summary>How a whole page leaves the screen when its time is up.</summary>
public enum ComicPageExit { None, Cut, FadeBlack, FallAway, SlideLeft, SlideRight, SlideUp, SlideDown }

/// <summary>How a panel enters the page (each panel picks its own, so the page never repeats one move).</summary>
public enum ComicEntrance
{
    Cut, Fade, FadeFromBlack,
    SlideFromLeft, SlideFromRight, SlideFromTop, SlideFromBottom,
    SnapFromLeft, SnapFromRight, SnapFromTop, SnapFromBottom,
    Slam, DropSlam, SpinSlam, Pop,
    UnfoldHorizontal, UnfoldVertical,
    WipeLeftToRight, WipeRightToLeft, WipeTopToBottom, WipeBottomToTop,
    SplitHorizontal, SplitVertical, Flicker
}

/// <summary>Where a text element lives: on the page (moves and zooms with the comic camera) or fixed on the screen.</summary>
public enum ComicSpace { Page, Screen }

/// <summary>One page of a comic sequence: a composition that is assembled panel by panel, then cleared.</summary>
[Serializable]
public class ComicPage
{
    public string name = "Page";
    [Tooltip("Page colour behind the panels.")]
    public Color background = new Color(0.03f, 0.04f, 0.06f, 1f);
    [Tooltip("Strength of the halftone dot pattern on the page background.")]
    [Range(0f, 1f)] public float halftone = 0.12f;
    [Tooltip("Seconds from the page's start until its exit begins.")]
    [Min(0.1f)] public float duration = 6f;
    public ComicPageExit exit = ComicPageExit.FallAway;
    [Min(0f)] public float exitDuration = 0.6f;
    [Tooltip("Panels of this page, back to front.")]
    public List<ComicPanelDef> panels = new List<ComicPanelDef>();
    [Tooltip("The page's timeline. Each cue starts 'At' seconds after the page starts.")]
    [SerializeReference] public List<ComicCue> cues = new List<ComicCue>();
}

/// <summary>A panel: an illustration cut to a (possibly slanted) frame, placed on the page.</summary>
[Serializable]
public class ComicPanelDef
{
    public string id = "panel";
    public Texture2D art;
    [Tooltip("Position and size on the 1920 x 1080 page, from the top-left corner (pixels, y down).")]
    public Rect rect = new Rect(160f, 90f, 1600f, 900f);
    [Tooltip("Tilt in degrees (positive = clockwise).")]
    public float rotation;
    [Tooltip("Corner offsets in pixels (y down) for slanted edges.")]
    public Vector2 skewTopLeft, skewTopRight, skewBottomRight, skewBottomLeft;
    [Tooltip("Centre of the art shown in the panel (0..1 of the image, y down) at the panel's entrance.")]
    public Vector2 focus = new Vector2(0.5f, 0.5f);
    [Tooltip("1 = the image just covers the panel; 2 = a close-up of half that area.")]
    [Min(1f)] public float zoom = 1f;
    [Tooltip("Slow camera drift inside the panel: the focus and zoom reached after Drift Duration seconds. 0 = no drift.")]
    public Vector2 focusEnd = new Vector2(0.5f, 0.5f);
    [Min(1f)] public float zoomEnd = 1f;
    [Min(0f)] public float driftDuration;
    [Tooltip("Colour multiplied into the art (darker = a dimly lit panel).")]
    public Color tint = Color.white;
    public bool frame = true;
    public bool shadow = true;
    [Tooltip("Extra illustrations on top of the art: glows, foreground foliage, speed lines.")]
    public List<ComicLayerDef> layers = new List<ComicLayerDef>();
}

/// <summary>An extra image inside (or breaking out of) a panel.</summary>
[Serializable]
public class ComicLayerDef
{
    public string id = "layer";
    public Texture2D texture;
    [Tooltip("Rect from the top-left, 0..1 of the panel (or of the art image, with Follow Art).")]
    public Rect rect = new Rect(0f, 0f, 1f, 1f);
    [Tooltip("Rect is in the art image's coordinates and moves with the art's zoom and drift (glows on details of the illustration).")]
    public bool followArt;
    public Color color = Color.white;
    [Tooltip("Opacity before any layer cue changes it.")]
    [Range(0f, 1f)] public float alpha = 1f;
    [Tooltip("Adds light instead of covering (glows, flashes).")]
    public bool additive;
    [Tooltip("Drawn above the panel frame and not clipped by it: the image breaks out of the panel border.")]
    public bool breakout;
    [Tooltip("Pixels the layer drifts over Drift Duration (parallax against the art).")]
    public Vector2 drift;
    [Min(0f)] public float driftDuration;
    [Tooltip("Texture scroll per second (speed lines).")]
    public Vector2 uvScroll;
    public Vector2 uvTiling = Vector2.one;
    [Tooltip("Degrees per second (focus lines).")]
    public float spin;
    [Tooltip("Random brightness flicker per second (0 = steady).")]
    [Min(0f)] public float flicker;
}
