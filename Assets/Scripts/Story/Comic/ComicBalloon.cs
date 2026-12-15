using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Speech balloons: a line of dialogue in a balloon whose tail points at the speaker.

/// <summary>Balloon outlines: a plain round balloon, or a jagged one for a machine voice.</summary>
public enum ComicBalloonStyle
{
    [Tooltip("Smooth oval (ordinary speech).")] Round,
    [Tooltip("Squared oval with a saw-tooth edge (a mechanical, threatening voice).")] Machine
}

/// <summary>
/// A speech balloon graphic: an ink outline and a fill, each an oval (or a jagged machine-voice outline) plus a tail
/// towards <see cref="TailTip"/>, in one mesh. Local pixels, y up, around the RectTransform's centre.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class ComicBalloonShape : MaskableGraphic
{
    [SerializeField] private ComicBalloonStyle style;
    [SerializeField] private Vector2 radii = new Vector2(300f, 120f);
    [SerializeField] private Vector2 tailTip = new Vector2(-260f, -260f);
    [SerializeField, Min(0f)] private float inkWidth = 7f;
    [SerializeField] private Color fillColor = Color.white;
    [SerializeField] private Color inkColor = Color.black;
    [SerializeField, Range(0.05f, 0.6f)] private float tailWidth = 0.22f;

    private static readonly List<Vector2> outline = new List<Vector2>(128);

    public void Configure(ComicBalloonStyle s, Vector2 r, Vector2 tip, float ink, Color fill, Color line)
    {
        style = s; radii = r; tailTip = tip; inkWidth = ink; fillColor = fill; inkColor = line;
        SetVerticesDirty();
    }

    public Vector2 TailTip
    {
        get => tailTip;
        set { if (tailTip == value) return; tailTip = value; SetVerticesDirty(); }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (radii.x <= 1f || radii.y <= 1f) return;
        Color32 tint = color;
        AddBalloon(vh, inkWidth, Multiply(inkColor, tint));
        AddBalloon(vh, 0f, Multiply(fillColor, tint));
    }

    private static Color32 Multiply(Color a, Color32 b) =>
        new Color(a.r * b.r / 255f, a.g * b.g / 255f, a.b * b.b / 255f, a.a * b.a / 255f);

    /// <summary>The balloon grown by <paramref name="grow"/> pixels: a fan for the body, a triangle for the tail.</summary>
    private void AddBalloon(VertexHelper vh, float grow, Color32 c)
    {
        outline.Clear();
        const int steps = 72;
        for (int i = 0; i < steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            float cx = Mathf.Cos(a), cy = Mathf.Sin(a);
            float rx = radii.x, ry = radii.y;
            if (style == ComicBalloonStyle.Machine)
            {
                // Squarer than an oval (superellipse), with a saw-tooth edge.
                float p = 0.6f;
                cx = Mathf.Sign(cx) * Mathf.Pow(Mathf.Abs(cx), p);
                cy = Mathf.Sign(cy) * Mathf.Pow(Mathf.Abs(cy), p);
                float tooth = (i % 2 == 0) ? 1f : 0.9f;
                rx *= tooth; ry *= tooth;
            }
            outline.Add(new Vector2(cx * (rx + grow), cy * (ry + grow)));
        }
        int centre = vh.currentVertCount;
        vh.AddVert(Vector3.zero, c, Vector2.zero);
        for (int i = 0; i < outline.Count; i++) vh.AddVert(outline[i], c, Vector2.zero);
        for (int i = 0; i < outline.Count; i++) vh.AddTriangle(centre, centre + 1 + i, centre + 1 + (i + 1) % outline.Count);

        // Tail: from a base on the body towards the tip (the tip extends by the ink width on the outline layer).
        Vector2 dir = tailTip.sqrMagnitude > 1f ? tailTip.normalized : Vector2.down;
        Vector2 side = new Vector2(-dir.y, dir.x);
        float baseHalf = Mathf.Min(radii.x, radii.y) * tailWidth + grow;
        Vector2 baseCentre = new Vector2(dir.x * radii.x, dir.y * radii.y) * 0.6f;
        Vector2 tip = tailTip + dir * grow * 1.6f;
        // A slight hook: the tail leans towards the side it sweeps from, like a hand-drawn one.
        Vector2 b0 = baseCentre + side * baseHalf, b1 = baseCentre - side * baseHalf * 0.55f;
        int k = vh.currentVertCount;
        vh.AddVert(b0, c, Vector2.zero);
        vh.AddVert(b1, c, Vector2.zero);
        vh.AddVert(tip, c, Vector2.zero);
        vh.AddTriangle(k, k + 1, k + 2);
    }
}

/// <summary>A speech balloon on the page: the balloon shape and its typed line of dialogue.</summary>
public class ComicBalloonView : ComicTextView
{
    public int visibleChars = -1;
    public float jitter;          // page pixels of letter tremble (machine voice)
    public readonly int length;
    public readonly int seed;
    private readonly ComicBalloonShape shape;
    private readonly TextMeshProUGUI text;
    private bool meshModified;

    public ComicBalloonView(int page, Transform parent, ComicTheme theme, string line, float fontSize, float maxWidth,
                            ComicBalloonStyle style, Vector2 tailFromCentre, Color fill, Color ink, Color textColor, int seed)
        : base(page, parent, "Balloon")
    {
        this.seed = seed;
        var srt = ComicLayout.Child("Shape", root);
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0.5f);
        srt.sizeDelta = Vector2.one;
        shape = srt.gameObject.AddComponent<ComicBalloonShape>();
        shape.raycastTarget = false;

        text = MakeText(root, theme.captionFont, theme.captionMaterial, fontSize, textColor);
        text.characterSpacing = style == ComicBalloonStyle.Machine ? 6f : 2f;
        text.text = line;
        length = line.Length;
        Vector2 pref = text.GetPreferredValues(line, maxWidth, 0f);
        if (pref.x > maxWidth)
        {
            text.textWrappingMode = TextWrappingModes.Normal;
            pref = text.GetPreferredValues(line, maxWidth, 0f);
            pref.x = maxWidth;
        }
        var trt = (RectTransform)text.transform;
        trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.5f);
        trt.sizeDelta = new Vector2(pref.x + 8f, pref.y + 4f);
        root.sizeDelta = pref;
        // The oval that holds a w x h text box with some air: radii = half size x 1.42 (an inscribed rectangle).
        Vector2 radii = new Vector2(pref.x * 0.5f * 1.38f + 26f, pref.y * 0.5f * 1.45f + 24f);
        shape.Configure(style, radii, ComicLayout.Flip(tailFromCentre), style == ComicBalloonStyle.Machine ? 9f : 7f, fill, ink);
        root.gameObject.SetActive(false);
    }

    public override void ResetState()
    {
        base.ResetState();
        visibleChars = -1;
        jitter = 0f;
    }

    protected override void CommitContent(float time)
    {
        text.maxVisibleCharacters = visibleChars < 0 ? 99999 : visibleChars;
        bool effects = jitter > 0.01f;
        if (!effects && !meshModified) return;
        text.ForceMeshUpdate();
        meshModified = effects;
        if (!effects) return;
        var info = text.textInfo;
        int frame = Mathf.FloorToInt(time * 18f);
        for (int i = 0; i < info.characterCount; i++)
        {
            var ch = info.characterInfo[i];
            if (!ch.isVisible) continue;
            var verts = info.meshInfo[ch.materialReferenceIndex].vertices;
            int v = ch.vertexIndex;
            Vector3 shake = new Vector3(ComicEase.Hash(seed + i * 13 + frame * 101), ComicEase.Hash(seed + i * 29 + frame * 57), 0f) * jitter;
            for (int k = 0; k < 4; k++) verts[v + k] += shake;
        }
        text.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
    }
}

/// <summary>
/// A line of dialogue in a speech balloon whose tail points at the speaker. The balloon pops out of the tail's tip,
/// the line types on (the voice clip, if any, starts in the same frame), then it holds and leaves.
/// </summary>
[Serializable]
public class ComicSpeechCue : ComicCue
{
    [TextArea(1, 3)] public string text = "...";
    [Tooltip("Centre of the balloon on the page (pixels, y down).")]
    public Vector2 position = new Vector2(960f, 300f);
    [Tooltip("Point the tail points at, the speaker's mouth or head (page pixels, y down).")]
    public Vector2 tailTip = new Vector2(760f, 560f);
    public ComicBalloonStyle style = ComicBalloonStyle.Round;
    [Min(10f)] public float size = 54f;
    [Min(100f)] public float maxWidth = 640f;
    public Color fill = new Color(0.98f, 0.98f, 0.97f, 1f);
    public Color ink = new Color(0.02f, 0.02f, 0.03f, 1f);
    public Color textColor = new Color(0.04f, 0.04f, 0.05f, 1f);
    [Tooltip("Letters per second (0 = the whole line at once).")]
    [Min(0f)] public float typeSpeed = 16f;
    [Tooltip("Page pixels of letter tremble (a machine voice). 0 = steady.")]
    [Min(0f)] public float tremble;
    [Tooltip("Seconds until the balloon leaves. 0 = it stays until the page is cleared.")]
    [Min(0f)] public float hold = 3f;
    public float rotation;
    [Tooltip("The spoken line (starts when the balloon appears).")]
    public AudioClip voice;
    [Range(0f, 1f)] public float volume = 1f;
    public ComicSpace space = ComicSpace.Page;
    [NonSerialized] private ComicBalloonView view;

    public override float Duration => hold + 0.3f;

    public override void Bind(ComicRuntime rt)
    {
        view = rt.AddText(new ComicBalloonView(page, rt.Parent(space), rt.theme, text, size, maxWidth, style, tailTip - position,
                                               fill, ink, textColor, Mathf.RoundToInt(start * 1000f)));
    }

    public override void Trigger(ComicRuntime rt) => rt.PlayOneShot(voice, volume, 1f);

    public override void Apply(ComicRuntime rt, float t)
    {
        view.visible = true;
        view.rotation = rotation;
        // Pops out from the tail tip towards its place.
        float e = ComicEase.Apply(ComicEaseType.OutBackStrong, Progress(t, 0.28f));
        view.scale = Vector2.one * Mathf.LerpUnclamped(0.2f, 1f, e);
        view.position = Vector2.LerpUnclamped(tailTip, position, Mathf.Clamp01(e));
        view.alpha = Progress(t, 0.08f);
        view.visibleChars = typeSpeed <= 0f ? -1 : Mathf.Clamp(Mathf.FloorToInt((t - 0.18f) * typeSpeed), 0, view.length);
        view.jitter = tremble;
        if (hold > 0f && t > hold)
        {
            float k = Progress(t - hold, 0.3f);
            view.alpha *= 1f - k;
            view.scale *= 1f + 0.08f * k;
            if (k >= 1f) view.visible = false;
        }
    }
}
