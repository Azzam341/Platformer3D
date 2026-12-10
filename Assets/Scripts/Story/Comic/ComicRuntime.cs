using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The live state of one playing <see cref="ComicSequence"/>: builds the UI (backdrop, page, comic camera, panels,
/// text, flash), lays out the cue timeline and evaluates it. <see cref="Evaluate"/> rebuilds the whole picture from the
/// sequence time, so playback, seeking and skipping share one code path. Owned by <see cref="ComicPlayer"/>.
/// </summary>
public class ComicRuntime
{
    public readonly ComicSequence sequence;
    public readonly ComicTheme theme;

    /// <summary>Total length in seconds.</summary>
    public float Duration { get; private set; }
    /// <summary>Time Skip jumps to (the skip marker, or the end).</summary>
    public float SkipTime { get; private set; }
    /// <summary>True while a Skip is applying events (cues can tell a skipped event from a played one).</summary>
    public bool Skipping { get; set; }

    /// <summary>(event id, skipped) for every <see cref="ComicEventCue"/> that fires.</summary>
    public event Action<string, bool> EventRaised;

    // ---- per-frame state written by cues ----
    public Vector2 cameraFocus;     // page pixels, y down
    public float cameraZoom;
    public float cameraRotation;
    public Vector2 shakeOffset;
    public float shakeRotation;
    public Vector2 joltScale;
    public float joltRotation;
    public float worldCover;        // 1 = the comic covers the screen, 0 = the game world is visible
    private Color flashColor;
    private float flashAlpha;

    // ---- binding state ----
    public Vector2 bindCameraFocus;
    public float bindCameraZoom;
    public float bindCameraRotation;

    private readonly List<PageInfo> pages = new List<PageInfo>();
    private readonly List<ComicCue> cues = new List<ComicCue>();
    private readonly List<ComicPanelView> panels = new List<ComicPanelView>();
    private readonly List<ComicTextView> texts = new List<ComicTextView>();
    private readonly Dictionary<string, float> markers = new Dictionary<string, float>();
    private readonly List<ComicAmbienceCue>[] ambience = { new List<ComicAmbienceCue>(), new List<ComicAmbienceCue>() };
    private readonly AudioSource[][] ambienceSources = new AudioSource[2][];
    private readonly AudioSource[] oneShots = new AudioSource[4];
    private int nextOneShot;
    private float audioMaster = 1f;

    private readonly GameObject root;
    private readonly RectTransform canvasRect, stage, content, screenLayer;
    private readonly CanvasGroup cover;
    private readonly Image backdrop, flash;
    private readonly RawImage halftone;

    private struct PageInfo { public float start, end, exitEnd; public ComicPage page; }

    public ComicRuntime(ComicSequence sequence, Transform parent, int sortingOrder)
    {
        this.sequence = sequence;
        theme = sequence.theme != null ? sequence.theme : ScriptableObject.CreateInstance<ComicTheme>();

        // ---- canvas ----
        root = new GameObject("ComicCanvas " + sequence.sequenceId, typeof(RectTransform));
        root.layer = LayerMask.NameToLayer("UI");
        root.transform.SetParent(parent, false);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(ComicLayout.PageWidth, ComicLayout.PageHeight);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();
        canvasRect = (RectTransform)root.transform;

        // ---- world cover: backdrop + halftone + page (fades away to reveal the game world) ----
        var coverRt = ComicLayout.Child("Cover", root.transform);
        ComicLayout.Stretch(coverRt);
        cover = coverRt.gameObject.AddComponent<CanvasGroup>();
        cover.blocksRaycasts = cover.interactable = false;
        var bd = ComicLayout.Child("Backdrop", coverRt);
        ComicLayout.Stretch(bd);
        backdrop = bd.gameObject.AddComponent<Image>();
        backdrop.color = sequence.backdrop;
        backdrop.raycastTarget = true; // swallows clicks meant for the hidden game while the comic covers it
        var ht = ComicLayout.Child("Halftone", coverRt);
        ComicLayout.Stretch(ht);
        halftone = ht.gameObject.AddComponent<RawImage>();
        halftone.texture = theme.halftone;
        halftone.raycastTarget = false;
        halftone.color = new Color(1f, 1f, 1f, 0f);

        stage = ComicLayout.Child("Page", coverRt);
        stage.anchorMin = stage.anchorMax = stage.pivot = new Vector2(0.5f, 0.5f);
        stage.sizeDelta = new Vector2(ComicLayout.PageWidth, ComicLayout.PageHeight);
        content = ComicLayout.Child("ComicCamera", stage);
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(0.5f, 0.5f);
        content.sizeDelta = stage.sizeDelta;

        // ---- screen layer (captions, titles): not moved by the comic camera, survives the world reveal ----
        screenLayer = ComicLayout.Child("Screen", root.transform);
        screenLayer.anchorMin = screenLayer.anchorMax = screenLayer.pivot = new Vector2(0.5f, 0.5f);
        screenLayer.sizeDelta = stage.sizeDelta;

        var fl = ComicLayout.Child("Flash", root.transform);
        ComicLayout.Stretch(fl);
        flash = fl.gameObject.AddComponent<Image>();
        flash.raycastTarget = false;
        flash.color = Color.clear;

        // ---- audio ----
        for (int c = 0; c < 2; c++)
        {
            ambienceSources[c] = new AudioSource[2];
            for (int i = 0; i < 2; i++) ambienceSources[c][i] = MakeSource($"Ambience {c}{(char)('A' + i)}", true);
        }
        for (int i = 0; i < oneShots.Length; i++) oneShots[i] = MakeSource("Sfx " + i, false);

        BuildTimeline();
    }

    private AudioSource MakeSource(string name, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = loop;
        s.spatialBlend = 0f;
        s.volume = 0f;
        s.priority = 32;
        return s;
    }

    // ---------------------------------------------------------------- building

    private void BuildTimeline()
    {
        float t = sequence.startDelay;
        for (int p = 0; p < sequence.pages.Count; p++)
        {
            var page = sequence.pages[p];
            float exit = page.exit == ComicPageExit.None ? 0f : page.exitDuration;
            pages.Add(new PageInfo { start = t, end = t + page.duration, exitEnd = t + page.duration + exit, page = page });
            foreach (var def in page.panels) panels.Add(new ComicPanelView(def, p, content, theme));
            t += page.duration + exit;
        }
        Duration = t;

        // Cue order: per page an implicit camera reset first, the page's own cues, then the implicit page exit.
        for (int p = 0; p < pages.Count; p++)
        {
            var info = pages[p];
            var reset = new ComicCameraCue { at = 0f, duration = 0f, focus = new Vector2(ComicLayout.PageWidth * 0.5f, ComicLayout.PageHeight * 0.5f), zoom = 1f };
            Add(reset, p, info.start);
            var own = new List<ComicCue>();
            StableSortByAt(own, info.page.cues); // same 'At': authoring order
            foreach (var c in own) Add(c, p, info.start + c.at);
            if (info.page.exit != ComicPageExit.None)
                Add(new ComicClearPageCue { at = info.page.duration, exit = info.page.exit, duration = info.page.exitDuration, implicitExit = true }, p, info.end);
        }

        // Whole timeline in start order (stable), so Evaluate can stop at the first cue that has not started.
        var order = new List<KeyValuePair<int, ComicCue>>();
        for (int i = 0; i < cues.Count; i++) order.Add(new KeyValuePair<int, ComicCue>(i, cues[i]));
        order.Sort((a, b) => { int c = a.Value.start.CompareTo(b.Value.start); return c != 0 ? c : a.Key.CompareTo(b.Key); });
        cues.Clear();
        foreach (var kv in order) cues.Add(kv.Value);

        foreach (var c in cues) c.Bind(this);
        SkipTime = Duration;
        if (!string.IsNullOrEmpty(sequence.skipMarker) && markers.TryGetValue(sequence.skipMarker, out float m)) SkipTime = m;
    }

    private static void StableSortByAt(List<ComicCue> list, List<ComicCue> authored)
    {
        list.Clear();
        var indexed = new List<KeyValuePair<int, ComicCue>>();
        for (int i = 0; i < authored.Count; i++) if (authored[i] != null) indexed.Add(new KeyValuePair<int, ComicCue>(i, authored[i]));
        indexed.Sort((a, b) => { int c = a.Value.at.CompareTo(b.Value.at); return c != 0 ? c : a.Key.CompareTo(b.Key); });
        foreach (var kv in indexed) list.Add(kv.Value);
    }

    private void Add(ComicCue cue, int page, float start)
    {
        cue.page = page;
        cue.start = start;
        cues.Add(cue);
    }

    // ---------------------------------------------------------------- services for cues

    public ComicPanelView FindPanel(int page, string id)
    {
        foreach (var p in panels) if (p.page == page && p.def.id == id) return p;
        Debug.LogWarning($"Comic '{sequence.sequenceId}': page {page} has no panel '{id}'.");
        return null;
    }

    public void PanelsOfPage(int page, List<ComicPanelView> result)
    {
        foreach (var p in panels) if (p.page == page) result.Add(p);
    }

    public void TextsOfPage(int page, List<ComicTextView> result)
    {
        foreach (var t in texts) if (t.page == page) result.Add(t);
    }

    public Transform Parent(ComicSpace space) => space == ComicSpace.Screen ? screenLayer : content;

    public T AddText<T>(T view) where T : ComicTextView
    {
        texts.Add(view);
        return view;
    }

    public void SetMarker(string name, float time)
    {
        if (!string.IsNullOrEmpty(name)) markers[name] = time;
    }

    public void AddFlash(Color color, float alpha)
    {
        if (alpha <= flashAlpha) return;
        flashAlpha = alpha;
        flashColor = color;
    }

    public void RegisterAmbience(ComicAmbienceCue cue)
    {
        int c = Mathf.Clamp(cue.channel, 0, 1);
        var list = ambience[c];
        // Consecutive cues with the same clip keep playing it on the same source (a volume change, no restart).
        if (list.Count == 0) cue.sourceIndex = 0;
        else
        {
            var prev = list[list.Count - 1];
            cue.sourceIndex = prev.clip == cue.clip ? prev.sourceIndex : 1 - prev.sourceIndex;
        }
        list.Add(cue);
    }

    public void PlayOneShot(AudioClip clip, float volume, float pitch)
    {
        if (clip == null || Skipping) return;
        var s = oneShots[nextOneShot];
        nextOneShot = (nextOneShot + 1) % oneShots.Length;
        s.pitch = Mathf.Clamp(pitch, 0.1f, 3f);
        s.volume = 1f;
        s.PlayOneShot(clip, Mathf.Clamp01(volume) * audioMaster);
    }

    public void RaiseEvent(string id, bool skipped) => EventRaised?.Invoke(id, skipped);

    // ---------------------------------------------------------------- playback

    /// <summary>Runs Trigger on every cue that starts in (from, to]. When skipped, only story events run.</summary>
    public void FireTriggers(float from, float to, bool skipped)
    {
        Skipping = skipped;
        foreach (var c in cues)
        {
            if (c.start <= from || c.start > to) continue;
            if (!skipped || c.TriggersWhenSkipped) c.Trigger(this);
        }
        Skipping = false;
    }

    /// <summary>Stops every one-shot sound (used when skipping).</summary>
    public void StopOneShots()
    {
        foreach (var s in oneShots) s.Stop();
    }

    /// <summary>Volume of all comic audio (0 during the skip fade).</summary>
    public float AudioMaster
    {
        get => audioMaster;
        set => audioMaster = Mathf.Clamp01(value);
    }

    /// <summary>Rebuilds the whole picture for <paramref name="time"/> seconds into the sequence.</summary>
    public void Evaluate(float time)
    {
        // Fit the 1920 x 1080 page into the screen (letterboxed by the backdrop on other aspect ratios).
        Vector2 canvasSize = canvasRect.rect.size;
        float fit = Mathf.Min(canvasSize.x / ComicLayout.PageWidth, canvasSize.y / ComicLayout.PageHeight);
        stage.localScale = screenLayer.localScale = new Vector3(fit, fit, 1f);

        // Reset.
        cameraFocus = new Vector2(ComicLayout.PageWidth * 0.5f, ComicLayout.PageHeight * 0.5f);
        cameraZoom = 1f;
        cameraRotation = 0f;
        shakeOffset = Vector2.zero;
        shakeRotation = 0f;
        joltScale = Vector2.one;
        joltRotation = 0f;
        worldCover = 1f;
        flashAlpha = 0f;
        flashColor = Color.white;
        foreach (var p in panels) p.ResetState();
        foreach (var t in texts) t.ResetState();

        // Page background.
        int current = 0;
        for (int i = 0; i < pages.Count; i++) if (time >= pages[i].start) current = i;
        if (pages.Count > 0)
        {
            var page = pages[current].page;
            backdrop.color = time < sequence.startDelay ? sequence.backdrop : page.background;
            halftone.color = new Color(1f, 1f, 1f, page.halftone * 0.35f);
            float tile = Mathf.Max(8f, theme.halftoneTile);
            halftone.uvRect = new Rect(0f, 0f, canvasSize.x / tile, canvasSize.y / tile);
        }

        // Cues.
        foreach (var c in cues)
        {
            if (c.start > time) break;
            c.Apply(this, time - c.start);
        }

        // Commit.
        foreach (var p in panels) p.Commit(time);
        foreach (var t in texts) t.Commit(time);

        Vector2 focus = ComicLayout.ToLocal(cameraFocus);
        float rot = cameraRotation + shakeRotation + joltRotation;
        Quaternion q = Quaternion.Euler(0f, 0f, -rot);
        content.localRotation = q;
        content.localScale = new Vector3(cameraZoom * joltScale.x, cameraZoom * joltScale.y, 1f);
        Vector2 shifted = q * (focus * cameraZoom);
        content.anchoredPosition = -shifted + ComicLayout.Flip(shakeOffset);
        screenLayer.anchoredPosition = ComicLayout.Flip(shakeOffset * 0.35f);

        cover.alpha = Mathf.Clamp01(worldCover);
        backdrop.raycastTarget = worldCover > 0.5f;
        flash.color = new Color(flashColor.r, flashColor.g, flashColor.b, Mathf.Clamp01(flashAlpha));
        flash.enabled = flashAlpha > 0.002f;

        EvaluateAmbience(time);
    }

    private void EvaluateAmbience(float time)
    {
        for (int c = 0; c < 2; c++)
        {
            float[] vol = { 0f, 0f };
            AudioClip[] clip = { null, null };
            var list = ambience[c];
            int last = -1;
            for (int i = 0; i < list.Count; i++) if (list[i].start <= time) last = i;
            if (last >= 0)
            {
                var cur = list[last];
                float k = cur.fade > 0f ? Mathf.Clamp01((time - cur.start) / cur.fade) : 1f;
                var prev = last > 0 ? list[last - 1] : null;
                if (prev != null && prev.clip != null && prev.sourceIndex == cur.sourceIndex)
                {
                    clip[cur.sourceIndex] = cur.clip;
                    vol[cur.sourceIndex] = Mathf.Lerp(prev.volume, cur.clip != null ? cur.volume : 0f, k);
                }
                else
                {
                    if (cur.clip != null) { clip[cur.sourceIndex] = cur.clip; vol[cur.sourceIndex] = cur.volume * k; }
                    if (prev != null && prev.clip != null) { clip[prev.sourceIndex] = prev.clip; vol[prev.sourceIndex] = prev.volume * (1f - k); }
                }
            }
            for (int s = 0; s < 2; s++)
            {
                var src = ambienceSources[c][s];
                float v = vol[s] * audioMaster;
                if (clip[s] == null || v <= 0.0005f)
                {
                    if (src.isPlaying) src.Stop();
                    continue;
                }
                if (src.clip != clip[s]) { src.Stop(); src.clip = clip[s]; }
                src.volume = v;
                if (!src.isPlaying) src.Play();
            }
        }
    }

    /// <summary>Stops every sound of the comic.</summary>
    public void StopAudio()
    {
        StopOneShots();
        foreach (var pair in ambienceSources) foreach (var s in pair) s.Stop();
    }

    public void Destroy()
    {
        StopAudio();
        if (root != null) UnityEngine.Object.Destroy(root);
    }

    public GameObject Root => root;
}
