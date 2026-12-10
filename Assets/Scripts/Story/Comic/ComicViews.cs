using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Runtime UI elements of a playing comic. Each view holds a plain "state" that the cues write every frame
// (Reset → cues Apply → Commit) and only touches the Unity objects in Commit, when a value actually changed.

/// <summary>Shared helpers for page coordinates (1920 x 1080, y down) and UI construction.</summary>
public static class ComicLayout
{
    public const float PageWidth = 1920f;
    public const float PageHeight = 1080f;

    /// <summary>Page pixels (top-left origin, y down) to a local position around the page centre (y up).</summary>
    public static Vector2 ToLocal(Vector2 page) => new Vector2(page.x - PageWidth * 0.5f, PageHeight * 0.5f - page.y);

    /// <summary>Corner offset authored y-down to local y-up.</summary>
    public static Vector2 Flip(Vector2 v) => new Vector2(v.x, -v.y);

    public static RectTransform Child(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    public static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    public static ComicShape Shape(string name, Transform parent, Color color)
    {
        var rt = Child(name, parent);
        Stretch(rt);
        var s = rt.gameObject.AddComponent<ComicShape>();
        s.color = color;
        s.raycastTarget = false;
        return s;
    }

    /// <summary>UV rect that shows <paramref name="tex"/> covering a panel of <paramref name="size"/> (no stretching).</summary>
    public static Rect Cover(Texture tex, Vector2 size, Vector2 focus, float zoom)
    {
        float a = tex != null && tex.height > 0 ? (float)tex.width / tex.height : 16f / 9f;
        float p = size.y > 0f ? size.x / size.y : 1f;
        float w, h;
        if (p >= a) { w = 1f; h = a / p; } else { h = 1f; w = p / a; }
        zoom = Mathf.Max(1f, zoom);
        w /= zoom; h /= zoom;
        float cx = Mathf.Clamp(focus.x, w * 0.5f, 1f - w * 0.5f);
        float cy = Mathf.Clamp(focus.y, h * 0.5f, 1f - h * 0.5f);
        return new Rect(cx - w * 0.5f, 1f - cy - h * 0.5f, w, h);
    }
}

/// <summary>A panel on the page: drop shadow, keyline, ink line, the art cut to the panel shape and its layers.</summary>
public class ComicPanelView
{
    public readonly ComicPanelDef def;
    public readonly int page;
    public readonly List<ComicLayerView> layers = new List<ComicLayerView>();

    // ---- state (written by cues every frame) ----
    public bool visible;
    public Rect rect;            // page pixels, y down
    public float rotation;       // degrees, clockwise
    public Vector2 offset;       // page pixels, y down
    public Vector2 scale;
    public float extraRotation;
    public float alpha;
    public Color tint;
    public float brightness;     // multiplies the tint (fade from black, flicker)
    public Rect reveal;          // 0..1 of the panel, y up
    public float lifeTime;       // seconds since the panel entered (drives the art drift)

    // ---- values used while binding cues (where a move or tint change starts from) ----
    public Rect bindRect;
    public float bindRotation;
    public Color bindTint;

    private readonly RectTransform root;
    private readonly CanvasGroup group;
    private readonly ComicShape[] shapes;
    private readonly RawImage art;
    private bool lastVisible = true;
    private Vector2 lastPos, lastSize, lastScale;
    private float lastRot = float.NaN, lastAlpha = -1f;

    public ComicPanelView(ComicPanelDef def, int page, Transform parent, ComicTheme theme)
    {
        this.def = def;
        this.page = page;
        bindRect = def.rect;
        bindRotation = def.rotation;
        bindTint = def.tint;

        root = ComicLayout.Child($"P{page:00} {def.id}", parent);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        group = root.gameObject.AddComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;

        Vector2 tl = ComicLayout.Flip(def.skewTopLeft), tr = ComicLayout.Flip(def.skewTopRight);
        Vector2 br = ComicLayout.Flip(def.skewBottomRight), bl = ComicLayout.Flip(def.skewBottomLeft);
        var list = new List<ComicShape>();
        float keyline = def.frame ? theme.keylineWidth : 0f;
        float ink = def.frame ? theme.inkWidth : 0f;
        if (def.shadow)
        {
            var s = ComicLayout.Shape("Shadow", root, theme.shadowColor);
            var srt = (RectTransform)s.transform;
            srt.offsetMin = srt.offsetMax = ComicLayout.Flip(theme.shadowOffset);
            s.SetShape(tl, tr, br, bl, 0f);
            list.Add(s);
        }
        if (def.frame)
        {
            var outer = ComicLayout.Shape("Keyline", root, theme.keylineColor);
            outer.SetShape(tl, tr, br, bl, 0f);
            list.Add(outer);
            var inner = ComicLayout.Shape("Ink", root, theme.inkColor);
            inner.SetShape(tl, tr, br, bl, keyline);
            list.Add(inner);
        }
        var mask = ComicLayout.Shape("Mask", root, Color.white);
        mask.SetShape(tl, tr, br, bl, keyline + ink);
        mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        list.Add(mask);
        shapes = list.ToArray();

        var artRt = ComicLayout.Child("Art", mask.transform);
        ComicLayout.Stretch(artRt);
        art = artRt.gameObject.AddComponent<RawImage>();
        art.texture = def.art;
        art.raycastTarget = false;

        foreach (var l in def.layers)
            layers.Add(new ComicLayerView(l, l.breakout ? root : mask.transform, theme));
        root.gameObject.SetActive(false);
        lastVisible = false;
    }

    public RectTransform Root => root;

    public ComicLayerView FindLayer(string id)
    {
        foreach (var l in layers) if (l.def.id == id) return l;
        return null;
    }

    public void ResetState()
    {
        visible = false;
        rect = def.rect;
        rotation = def.rotation;
        offset = Vector2.zero;
        scale = Vector2.one;
        extraRotation = 0f;
        alpha = 1f;
        tint = def.tint;
        brightness = 1f;
        reveal = new Rect(0f, 0f, 1f, 1f);
        lifeTime = 0f;
        foreach (var l in layers) l.ResetState();
    }

    public void Commit(float time)
    {
        bool vis = visible && alpha > 0.002f && scale.x > 0.0005f && scale.y > 0.0005f;
        if (vis != lastVisible) { root.gameObject.SetActive(vis); lastVisible = vis; }
        if (!vis) return;

        Vector2 pos = ComicLayout.ToLocal(rect.center + offset);
        if (pos != lastPos) { root.anchoredPosition = pos; lastPos = pos; }
        if (rect.size != lastSize) { root.sizeDelta = rect.size; lastSize = rect.size; }
        float rot = -(rotation + extraRotation);
        if (!Mathf.Approximately(rot, lastRot)) { root.localRotation = Quaternion.Euler(0f, 0f, rot); lastRot = rot; }
        if (scale != lastScale) { root.localScale = new Vector3(scale.x, scale.y, 1f); lastScale = scale; }
        if (!Mathf.Approximately(alpha, lastAlpha)) { group.alpha = alpha; lastAlpha = alpha; }
        foreach (var s in shapes) s.Reveal = reveal;

        float k = def.driftDuration > 0f ? ComicEase.Apply(ComicEaseType.InOutQuad, lifeTime / def.driftDuration) : 0f;
        Vector2 focus = Vector2.Lerp(def.focus, def.focusEnd, k);
        float zoom = Mathf.Lerp(def.zoom, def.zoomEnd, k);
        if (def.driftDuration <= 0f) { focus = def.focus; zoom = def.zoom; }
        Rect uv = ComicLayout.Cover(def.art, rect.size, focus, zoom);
        art.uvRect = uv;
        float b = Mathf.Max(0f, brightness);
        art.color = new Color(tint.r * b, tint.g * b, tint.b * b, 1f);
        foreach (var l in layers) l.Commit(time, lifeTime, uv);
    }
}

/// <summary>An extra image inside a panel (glow, foreground foliage, speed lines) or breaking out of it.</summary>
public class ComicLayerView
{
    public readonly ComicLayerDef def;
    public float alpha;
    public float bindAlpha;
    private readonly RawImage image;
    private readonly RectTransform rt;
    private float lastAlpha = -1f;

    public ComicLayerView(ComicLayerDef def, Transform parent, ComicTheme theme)
    {
        this.def = def;
        bindAlpha = def.alpha;
        rt = ComicLayout.Child("Layer " + def.id, parent);
        image = rt.gameObject.AddComponent<RawImage>();
        image.texture = def.texture;
        image.raycastTarget = false;
        if (def.additive && theme.additiveMaterial != null) image.material = theme.additiveMaterial;
        rt.pivot = new Vector2(0.5f, 0.5f);
        if (!def.followArt) SetAnchors(new Rect(def.rect.x, 1f - def.rect.y - def.rect.height, def.rect.width, def.rect.height));
    }

    public void ResetState() => alpha = def.alpha;

    private void SetAnchors(Rect r)
    {
        rt.anchorMin = new Vector2(r.xMin, r.yMin);
        rt.anchorMax = new Vector2(r.xMax, r.yMax);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    public void Commit(float time, float lifeTime, Rect artUv)
    {
        float a = Mathf.Clamp01(alpha);
        if (def.flicker > 0f)
        {
            int step = Mathf.FloorToInt(time * def.flicker);
            a *= 0.72f + 0.28f * (ComicEase.Hash(step * 31 + def.id.Length) * 0.5f + 0.5f);
        }
        bool vis = a > 0.002f;
        if (rt.gameObject.activeSelf != vis) rt.gameObject.SetActive(vis);
        if (!vis) { lastAlpha = 0f; return; }

        if (def.followArt)
        {
            // Image rect (y down) → y up → position inside the visible part of the art.
            var r = def.rect;
            float yUp = 1f - r.y - r.height;
            SetAnchors(new Rect((r.x - artUv.x) / artUv.width, (yUp - artUv.y) / artUv.height, r.width / artUv.width, r.height / artUv.height));
        }
        Vector2 drift = def.driftDuration > 0f ? def.drift * ComicEase.Apply(ComicEaseType.InOutQuad, lifeTime / def.driftDuration) : Vector2.zero;
        rt.anchoredPosition = ComicLayout.Flip(drift);
        if (def.spin != 0f) rt.localRotation = Quaternion.Euler(0f, 0f, -def.spin * time);
        if (def.uvScroll != Vector2.zero || def.uvTiling != Vector2.one)
        {
            Vector2 o = def.uvScroll * time;
            image.uvRect = new Rect(o.x - Mathf.Floor(o.x), o.y - Mathf.Floor(o.y), def.uvTiling.x, def.uvTiling.y);
        }
        if (!Mathf.Approximately(a, lastAlpha))
        {
            var c = def.color;
            image.color = new Color(c.r, c.g, c.b, c.a * a);
            lastAlpha = a;
        }
    }
}

/// <summary>Base of the text elements (captions, sound-effect words, labels).</summary>
public abstract class ComicTextView
{
    public readonly int page;
    public bool visible;
    public float alpha;
    public Vector2 position;   // page pixels, y down
    public Vector2 offset;
    public float rotation;
    public Vector2 scale;
    protected readonly RectTransform root;
    private readonly CanvasGroup group;
    private bool lastVisible = true;

    protected ComicTextView(int page, Transform parent, string name)
    {
        this.page = page;
        root = ComicLayout.Child(name, parent);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0.5f);
        group = root.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = group.interactable = false;
    }

    public virtual void ResetState()
    {
        visible = false;
        alpha = 1f;
        offset = Vector2.zero;
        rotation = 0f;
        scale = Vector2.one;
    }

    public void Commit(float time)
    {
        bool vis = visible && alpha > 0.002f;
        if (vis != lastVisible) { root.gameObject.SetActive(vis); lastVisible = vis; }
        if (!vis) return;
        root.anchoredPosition = ComicLayout.ToLocal(position + offset);
        root.localRotation = Quaternion.Euler(0f, 0f, -rotation);
        root.localScale = new Vector3(scale.x, scale.y, 1f);
        group.alpha = alpha;
        CommitContent(time);
    }

    protected abstract void CommitContent(float time);

    protected static TextMeshProUGUI MakeText(Transform parent, TMP_FontAsset font, Material mat, float size, Color color)
    {
        var rt = ComicLayout.Child("Text", parent);
        ComicLayout.Stretch(rt);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        if (mat != null) t.fontSharedMaterial = mat;
        t.fontSize = size;
        t.color = color;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.alignment = TextAlignmentOptions.Center;
        return t;
    }
}

/// <summary>An onomatopoeia: a big inked word whose letters can shake, scatter and flicker.</summary>
public class ComicWordView : ComicTextView
{
    public Color color;
    public float jitter;         // page pixels of per-letter shake
    public float scatter;        // 0..1: letters thrown apart
    public int visibleChars = -1;
    public readonly int seed;
    private readonly TextMeshProUGUI text;
    private bool meshModified;

    public ComicWordView(int page, Transform parent, ComicTheme theme, string word, float size, Color color, int seed)
        : base(page, parent, "Word " + word)
    {
        this.seed = seed;
        root.sizeDelta = new Vector2(size * Mathf.Max(4, word.Length) * 0.9f, size * 1.6f);
        text = MakeText(root, theme.sfxFont, theme.sfxMaterial, size, color);
        text.text = word;
        text.characterSpacing = 4f;
        this.color = color;
        root.gameObject.SetActive(false);
    }

    public override void ResetState()
    {
        base.ResetState();
        jitter = 0f;
        scatter = 0f;
        visibleChars = -1;
    }

    protected override void CommitContent(float time)
    {
        text.color = color;
        text.maxVisibleCharacters = visibleChars < 0 ? 99999 : visibleChars;
        bool effects = jitter > 0.01f || scatter > 0.001f;
        if (!effects && !meshModified) return;
        text.ForceMeshUpdate();
        meshModified = effects;
        if (!effects) return;

        var info = text.textInfo;
        int frame = Mathf.FloorToInt(time * 24f); // comic "boil": letters jump 24 times a second
        for (int i = 0; i < info.characterCount; i++)
        {
            var ch = info.characterInfo[i];
            if (!ch.isVisible) continue;
            var verts = info.meshInfo[ch.materialReferenceIndex].vertices;
            int v = ch.vertexIndex;
            Vector3 centre = (verts[v] + verts[v + 2]) * 0.5f;
            Vector3 shake = new Vector3(ComicEase.Hash(seed + i * 13 + frame * 101), ComicEase.Hash(seed + i * 29 + frame * 57), 0f) * jitter;
            Vector3 dir = new Vector3(ComicEase.Hash(seed + i * 7), ComicEase.Hash(seed + i * 11) * 0.7f + 0.3f, 0f);
            Vector3 throwOff = dir * 260f * scatter;
            float spin = ComicEase.Hash(seed + i * 17) * 50f * scatter;
            Quaternion q = Quaternion.Euler(0f, 0f, spin);
            for (int k = 0; k < 4; k++)
                verts[v + k] = centre + q * (verts[v + k] - centre) + shake + throwOff;
        }
        text.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
    }
}

/// <summary>A narration caption: a slanted dark box with an accent bar, typed on letter by letter.</summary>
public class ComicCaptionView : ComicTextView
{
    public float boxReveal;      // 0..1, left to right
    public int visibleChars = -1;
    public readonly int length;
    private readonly ComicShape box, accent;
    private readonly TextMeshProUGUI text;
    public readonly Vector2 size;

    public ComicCaptionView(int page, Transform parent, ComicTheme theme, string caption, float fontSize, float maxWidth)
        : base(page, parent, "Caption")
    {
        root.pivot = new Vector2(0f, 1f); // positioned by its top-left corner
        box = ComicLayout.Shape("Box", root, theme.captionBoxColor);
        accent = ComicLayout.Shape("Accent", root, theme.captionAccentColor);
        var art = (RectTransform)accent.transform;
        art.anchorMin = new Vector2(0f, 0f);
        art.anchorMax = new Vector2(0f, 1f);
        art.sizeDelta = new Vector2(12f, 0f);
        art.anchoredPosition = new Vector2(6f, 0f);
        text = MakeText(root, theme.captionFont, theme.captionMaterial, fontSize, theme.captionTextColor);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.characterSpacing = 2f;
        text.text = caption;
        length = caption.Length;
        Vector2 pref = text.GetPreferredValues(caption, maxWidth, 0f);
        if (pref.x > maxWidth)
        {
            text.textWrappingMode = TextWrappingModes.Normal;
            pref = text.GetPreferredValues(caption, maxWidth, 0f);
            pref.x = maxWidth;
        }
        size = new Vector2(pref.x + 84f, pref.y + 34f);
        root.sizeDelta = size;
        var trt = (RectTransform)text.transform;
        trt.offsetMin = new Vector2(46f, 0f);
        trt.offsetMax = new Vector2(-30f, 0f);
        box.SetShape(Vector2.zero, new Vector2(18f, 0f), new Vector2(-6f, 0f), Vector2.zero, 0f);
        root.gameObject.SetActive(false);
    }

    public override void ResetState()
    {
        base.ResetState();
        boxReveal = 1f;
        visibleChars = -1;
    }

    protected override void CommitContent(float time)
    {
        var r = new Rect(0f, 0f, Mathf.Clamp01(boxReveal), 1f);
        box.Reveal = r;
        accent.Reveal = new Rect(0f, 0f, 1f, Mathf.Clamp01(boxReveal * 3f));
        text.maxVisibleCharacters = visibleChars < 0 ? 99999 : visibleChars;
    }
}

/// <summary>Label styles: an alarm banner, glowing monitor text, and the chapter title card lines.</summary>
public enum ComicLabelStyle { Alert, Monitor, Kicker, Title, Subtitle }

/// <summary>A label: alarm banner, text on a monitor, or a line of the chapter title card.</summary>
public class ComicLabelView : ComicTextView
{
    public float boxAlpha;
    public float boxReveal;
    public float textAlpha;
    public int visibleChars = -1;
    public readonly int length;
    public readonly ComicLabelStyle style;
    private readonly ComicShape box;
    private readonly TextMeshProUGUI text;

    public ComicLabelView(int page, Transform parent, ComicTheme theme, ComicLabelStyle style, string label, float fontSize, Color color)
        : base(page, parent, "Label " + style)
    {
        this.style = style;
        var font = theme.captionFont;
        Color boxColor = theme.alertBoxColor;
        if (style == ComicLabelStyle.Title) boxColor = theme.titleAccentColor;
        if (style == ComicLabelStyle.Alert || style == ComicLabelStyle.Title)
            box = ComicLayout.Shape("Box", root, boxColor);
        text = MakeText(root, font, theme.captionMaterial, fontSize, color);
        text.text = label;
        length = label.Length;
        if (style == ComicLabelStyle.Kicker) text.characterSpacing = 30f;
        if (style == ComicLabelStyle.Alert) text.characterSpacing = 8f;
        if (style == ComicLabelStyle.Title) text.characterSpacing = 6f;
        if (style == ComicLabelStyle.Subtitle) text.fontStyle = FontStyles.Italic;
        Vector2 pref = text.GetPreferredValues(label);
        root.sizeDelta = new Vector2(pref.x + 120f, pref.y + 36f);
        if (box != null)
        {
            var brt = (RectTransform)box.transform;
            if (style == ComicLabelStyle.Title)
            {
                // A slash of accent colour under the title.
                brt.anchorMin = new Vector2(0f, 0f);
                brt.anchorMax = new Vector2(1f, 0f);
                brt.sizeDelta = new Vector2(0f, 14f);
                brt.anchoredPosition = new Vector2(0f, -4f);
                box.SetShape(new Vector2(22f, 0f), Vector2.zero, new Vector2(-22f, 0f), Vector2.zero, 0f);
            }
            else box.SetShape(new Vector2(24f, 0f), Vector2.zero, new Vector2(-24f, 0f), Vector2.zero, 0f);
        }
        root.gameObject.SetActive(false);
    }

    public override void ResetState()
    {
        base.ResetState();
        boxAlpha = 1f;
        boxReveal = 1f;
        textAlpha = 1f;
        visibleChars = -1;
    }

    protected override void CommitContent(float time)
    {
        if (box != null)
        {
            box.Reveal = new Rect(0.5f - boxReveal * 0.5f, 0f, Mathf.Clamp01(boxReveal), 1f);
            var c = box.color;
            if (!Mathf.Approximately(c.a, boxAlpha)) { c.a = boxAlpha; box.color = c; }
        }
        var tc = text.color;
        if (!Mathf.Approximately(tc.a, textAlpha)) { tc.a = textAlpha; text.color = tc; }
        text.maxVisibleCharacters = visibleChars < 0 ? 99999 : visibleChars;
    }
}
