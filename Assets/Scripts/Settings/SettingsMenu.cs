using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The settings panel, shared by the title screen and the pause menu. Put it on a full-screen RectTransform under a
/// canvas; it builds its UI the first time it opens. Four tabs (Graphics, Audio, Controls, Gameplay) of rows that change
/// <see cref="GameSettings"/> live; closing saves. Mouse, touch (drag to scroll), keyboard and gamepad: up / down
/// between rows, left / right change a value, Q / E or LB / RB switch tabs. The owner calls <see cref="Back"/> for
/// Escape / B, and listens to <see cref="Closed"/>.
/// </summary>
public class SettingsMenu : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private TMP_FontAsset headingFont;

    public bool IsOpen => root != null && root.activeSelf;
    /// <summary>Raised when the player leaves the panel (Back button, Escape / B). Not raised by <see cref="Hide"/>.</summary>
    public event Action Closed;

    private static readonly string[] Tabs = { "GRAPHICS", "AUDIO", "CONTROLS", "GAMEPLAY" };
    private static readonly Color Accent = new Color(0.35f, 0.88f, 1f);
    private static readonly Color SubText = new Color(0.6f, 0.72f, 0.82f);
    private static readonly string[] OffOn = { "Off", "On" };

    private GameObject root;
    private RectTransform content, viewport;
    private ScrollRect scroll;
    private TextMeshProUGUI hintText;
    private Button resetButton, backButton;
    private readonly List<Button> tabButtons = new List<Button>();
    private readonly List<Selectable> rows = new List<Selectable>();
    private readonly List<Action> refreshers = new List<Action>();
    private readonly Dictionary<GameObject, string> tips = new Dictionary<GameObject, string>();
    private int tab;
    private GameObject lastSelected;

    private SettingsData D => GameSettings.Current;

    // ================================================================ open / close

    public void Open()
    {
        if (root == null) Build();
        root.SetActive(true);
        ShowTab(tab);
    }

    public void Back() => Close();

    public void Close()
    {
        if (!IsOpen) return;
        Hide();
        Closed?.Invoke();
    }

    /// <summary>Closes without raising <see cref="Closed"/> (the owner is closing everything, e.g. on resume).</summary>
    public void Hide()
    {
        if (!IsOpen) return;
        GameSettings.Save();
        var es = EventSystem.current;
        if (es != null && es.currentSelectedGameObject != null && es.currentSelectedGameObject.transform.IsChildOf(root.transform))
            es.SetSelectedGameObject(null);
        root.SetActive(false);
    }

    private void Update()
    {
        if (!IsOpen) return;
        bool prev = (Gamepad.current != null && Gamepad.current.leftShoulder.wasPressedThisFrame) || (Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame);
        bool next = (Gamepad.current != null && Gamepad.current.rightShoulder.wasPressedThisFrame) || (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame);
        if (prev) ShowTab((tab + Tabs.Length - 1) % Tabs.Length);
        else if (next) ShowTab((tab + 1) % Tabs.Length);

        var es = EventSystem.current;
        if (es == null) return;
        var sel = es.currentSelectedGameObject;
        if (sel == null || !sel.activeInHierarchy || !sel.transform.IsChildOf(root.transform))
        {
            // Keep a focus for keyboard / gamepad (a click on empty space clears it).
            if (lastSelected != null && lastSelected.activeInHierarchy) es.SetSelectedGameObject(lastSelected);
            else if (rows.Count > 0) es.SetSelectedGameObject(rows[0].gameObject);
            return;
        }
        if (sel != lastSelected)
        {
            lastSelected = sel;
            hintText.text = tips.TryGetValue(sel, out string tip) ? tip : DefaultHint();
            KeepVisible(sel.transform as RectTransform);
        }
    }

    private static string DefaultHint() =>
        Gamepad.current != null ? "Up / down: choose  -  left / right: change  -  LB / RB: tabs  -  B: back"
                                : "Arrows: choose and change  -  Q / E: tabs  -  Esc: back";

    // ================================================================ tabs and rows

    /// <summary>Shows tab <paramref name="t"/> (0 Graphics, 1 Audio, 2 Controls, 3 Gameplay) and selects its first row.</summary>
    public void ShowTab(int t)
    {
        if (root == null) Build();
        tab = t;
        for (int i = 0; i < tabButtons.Count; i++)
        {
            var img = tabButtons[i].GetComponent<Image>();
            img.color = i == tab ? new Color(0.12f, 0.5f, 0.7f, 1f) : new Color(0.06f, 0.1f, 0.14f, 0.9f);
        }
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            var child = content.GetChild(i);
            if (!Application.isPlaying) { DestroyImmediate(child.gameObject); continue; } // editor previews
            child.SetParent(null, false); // out of the layout now; destroyed at the end of the frame
            Destroy(child.gameObject);
        }
        rows.Clear();
        refreshers.Clear();
        tips.Clear();
        switch (tab)
        {
            case 0: GraphicsTab(); break;
            case 1: AudioTab(); break;
            case 2: ControlsTab(); break;
            default: GameplayTab(); break;
        }
        LinkNavigation();
        content.anchoredPosition = Vector2.zero;
        lastSelected = null;
        if (rows.Count > 0 && EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(rows[0].gameObject);
        }
    }

    private void GraphicsTab()
    {
        var d = D;
        Header("DISPLAY");
        if (GameSettings.HasWindowSettings)
        {
            var res = Resolutions();
            var labels = new string[res.Count];
            for (int i = 0; i < res.Count; i++) labels[i] = $"{res[i].x} x {res[i].y}";
            Choice("Resolution", labels, () => ResolutionIndex(res), i => { d.resolutionWidth = res[i].x; d.resolutionHeight = res[i].y; },
                   "Screen resolution. Lower is faster; use Render scale to keep the window size and render fewer pixels.");
            Choice("Display mode", new[] { "Borderless", "Full screen", "Windowed" }, () => d.displayMode, i => d.displayMode = i,
                   "Borderless fills the screen and switches windows instantly. Full screen can be slightly faster.");
            Toggle("V-Sync", () => d.vSync, v => d.vSync = v, "Syncs frames to the monitor: no tearing, frame rate capped at the refresh rate.");
        }
        int[] rates = GameSettings.IsMobile ? new[] { 30, 60, 90, 120 } : new[] { 30, 60, 90, 120, 144, 0 };
        var rateLabels = new string[rates.Length];
        for (int i = 0; i < rates.Length; i++) rateLabels[i] = rates[i] == 0 ? "Unlimited" : rates[i] + " FPS";
        Choice("Frame rate limit", rateLabels, () => Mathf.Max(0, Array.IndexOf(rates, d.frameRate)), i => d.frameRate = rates[i],
               GameSettings.IsMobile ? "Higher is smoother but uses more battery and heat. 90 / 120 need a fast-refresh screen." : "Caps the frame rate (ignored while V-Sync is on).");
        Toggle("Show FPS counter", () => d.showFps, v => d.showFps = v, "Shows frames per second in the top-right corner.");

        Header("QUALITY");
        Choice("Quality preset", new[] { "Low", "Medium", "High", "Ultra", "Custom" }, () => d.preset,
               i => { if (i == (int)QualityPreset.Custom) d.preset = i; else GameSettings.ApplyPreset(d, (QualityPreset)i); },
               "Sets every quality option below at once. Changing one of them switches to Custom.");
        Slider("Render scale", 50f, GameSettings.HasWindowSettings ? 150f : 100f, 5f, () => d.renderScale * 100f, v => d.renderScale = v / 100f, v => v.ToString("0") + "%",
               "Renders the 3D view at this share of the screen resolution and scales it up. The menus stay sharp.", true);
        Choice("Upscaling", new[] { "Bilinear", "FSR 1.0" }, () => d.upscaling, i => d.upscaling = i,
               "How a render scale below 100% is scaled up. FSR 1.0 is sharper and costs a little more.", true);
        Choice("Anti-aliasing", new[] { "Off", "FXAA", "SMAA", "MSAA 2x", "MSAA 4x" }, () => d.antiAliasing, i => d.antiAliasing = i,
               "Smooths jagged edges. FXAA is cheapest, SMAA is sharper, MSAA is best for geometry edges.", true);
        Choice("Shadows", new[] { "Off", "Low", "Medium", "High", "Ultra" }, () => d.shadows, i => d.shadows = i,
               "Shadow reach and detail. Off is the biggest saving on phones.", true);
        if (!GameSettings.IsMobile)
            Toggle("Soft shadows", () => d.softShadows, v => d.softShadows = v, "Softens shadow edges.", true);
        Choice("Texture quality", new[] { "Quarter", "Half", "Full" }, () => 2 - d.textures, i => d.textures = 2 - i,
               "Texture resolution. Lower uses less memory.", true);
        Choice("Anisotropic filtering", new[] { "Off", "On", "Forced" }, () => d.anisotropic, i => d.anisotropic = i,
               "Keeps floors and roads sharp at shallow angles.", true);
        Choice("Level of detail", new[] { "Low", "Medium", "High", "Ultra" }, () => d.detail, i => d.detail = i,
               "How far away models keep their full detail.", true);
        Choice("Draw distance", new[] { "Short", "Medium", "Long", "Max" }, () => d.drawDistance, i => d.drawDistance = i,
               "How far the camera draws the world.", true);
        Choice("Vegetation", new[] { "Low", "Medium", "High", "Ultra" }, () => d.vegetation, i => d.vegetation = i,
               "Grass density and how far grass is drawn in the forest.", true);

        Header("EFFECTS");
        Toggle("HDR", () => d.hdr, v => d.hdr = v, "High dynamic range lighting: brighter lights and glow. Off is faster on older phones.", true);
        Toggle("Post-processing", () => d.postProcessing, v => d.postProcessing = v, "Bloom, colour grading and vignette. Off is faster.", true);
        Toggle("Bloom", () => d.bloom, v => d.bloom = v, "Glow around bright lights and screens.", true);
        Toggle("Vignette", () => d.vignette, v => d.vignette = v, "Darkens the corners of the screen.");
        Slider("Brightness", -10f, 10f, 1f, () => d.brightness * 10f, v => d.brightness = v / 10f, v => (v > 0f ? "+" : "") + (v / 10f).ToString("0.0"),
               "Overall exposure. Raise it if dark areas are hard to see.");
    }

    private void AudioTab()
    {
        var d = D;
        Header("VOLUME");
        Slider("Master", 0f, 100f, 5f, () => d.masterVolume * 100f, v => d.masterVolume = v / 100f, Percent, "Everything.");
        Slider("Music", 0f, 100f, 5f, () => d.musicVolume * 100f, v => d.musicVolume = v / 100f, Percent, "The background music of each level.");
        Slider("Effects", 0f, 100f, 5f, () => d.effectsVolume * 100f, v => d.effectsVolume = v / 100f, Percent, "Footsteps, attacks, shots, enemies, impacts.");
        Slider("Ambience", 0f, 100f, 5f, () => d.ambienceVolume * 100f, v => d.ambienceVolume = v / 100f, Percent, "Room tone, wind, water, alarms, machines.");
        Slider("Story scenes", 0f, 100f, 5f, () => d.storyVolume * 100f, v => d.storyVolume = v / 100f, Percent, "Sounds of the comic story scenes.");
        Slider("Interface", 0f, 100f, 5f, () => d.interfaceVolume * 100f, v => d.interfaceVolume = v / 100f, Percent, "Menu and tutorial prompt sounds.");
    }

    private void ControlsTab()
    {
        var d = D;
        Header("CAMERA");
        Slider("Mouse sensitivity", 10f, 300f, 10f, () => d.mouseSensitivity * 100f, v => d.mouseSensitivity = v / 100f, Percent, "How far the camera turns per mouse movement.");
        Slider("Gamepad look speed", 10f, 300f, 10f, () => d.gamepadSensitivity * 100f, v => d.gamepadSensitivity = v / 100f, Percent, "How fast the right stick turns the camera.");
        Slider("Touch look sensitivity", 10f, 300f, 10f, () => d.touchSensitivity * 100f, v => d.touchSensitivity = v / 100f, Percent, "How far the camera turns per finger drag.");
        Toggle("Invert camera Y", () => d.invertY, v => d.invertY = v, "Pushing up looks down.");
        Header("SPRINT");
        Choice("Keyboard", new[] { "Hold", "Toggle" }, () => d.keyboardSprint, i => d.keyboardSprint = i,
               "Hold Left Shift to sprint, or press it once to switch sprint on. Toggled sprint stops when you stop moving.");
        Choice("Controller", new[] { "Hold", "Toggle" }, () => d.controllerSprint, i => d.controllerSprint = i,
               "Keep the left stick clicked in to sprint, or click it once to switch sprint on. Toggled sprint stops when you stop moving.");
        Choice("Touch", new[] { "Hold", "Toggle" }, () => d.touchSprint, i => d.touchSprint = i,
               "Hold the sprint button, or tap it once to switch sprint on. Toggled sprint stops when you let go of the joystick.");
        Header("TOUCH SCREEN");
        Choice("On-screen controls", new[] { "Auto", "Always on", "Off" }, () => d.touchControls, i => d.touchControls = i,
               "Auto shows the touch controls on touch screens only.");
        Slider("Controls opacity", 20f, 100f, 5f, () => d.touchOpacity * 100f, v => d.touchOpacity = v / 100f, Percent, "How visible the on-screen controls are.");
        Note("Button layouts are listed under Controls on the main menu. Rebinding buttons is not available yet.");
    }

    private void GameplayTab()
    {
        var d = D;
        Header("CAMERA");
        Slider("Field of view", 50f, 90f, 1f, () => d.fieldOfView, v => d.fieldOfView = v, v => v.ToString("0") + "°", "How wide the camera sees. Wider shows more but makes things smaller.");
        Choice("Camera distance", new[] { "Close", "Normal", "Far" }, () => d.cameraDistance, i => d.cameraDistance = i, "How far the camera follows behind the robot.");
        Slider("Camera shake", 0f, 100f, 10f, () => d.cameraShake * 100f, v => d.cameraShake = v / 100f, Percent, "Shake on hits and explosions. 0% turns it off.");
        Header("FEEL");
        Toggle("Hit stop", () => d.hitStop, v => d.hitStop = v, "The short freeze when a hit lands.");
        Header("STORY AND HELP");
        Toggle("Tutorial hints", () => d.tutorialHints, v => d.tutorialHints = v, "Control hints in the first rooms. Applies from the next level start.");
        Choice("Story scenes", new[] { "Play", "Skip" }, () => d.storyScenes, i => d.storyScenes = i, "Skip goes straight to gameplay when a level would open with its comic. You still get the gun.");
    }

    private static string Percent(float v) => v.ToString("0") + "%";

    private List<Vector2Int> Resolutions()
    {
        var list = new List<Vector2Int>();
        foreach (var r in Screen.resolutions)
        {
            var v = new Vector2Int(r.width, r.height);
            if (!list.Contains(v)) list.Add(v);
        }
        var native = new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);
        if (!list.Contains(native)) list.Add(native);
        list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        return list;
    }

    private int ResolutionIndex(List<Vector2Int> list)
    {
        var want = D.resolutionWidth > 0 ? new Vector2Int(D.resolutionWidth, D.resolutionHeight) : new Vector2Int(Screen.width, Screen.height);
        int i = list.IndexOf(want);
        return i >= 0 ? i : list.Count - 1;
    }

    // ================================================================ row builders

    private void Header(string text)
    {
        var rt = UI("Header", content);
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = le.minHeight = 54f;
        var t = Text(rt, text, 22f, Accent, TextAlignmentOptions.BottomLeft);
        t.fontStyle = FontStyles.Bold;
        t.characterSpacing = 8f;
        Stretch(t.rectTransform, 12f, 0f, 0f, 6f);
    }

    private void Note(string text)
    {
        var rt = UI("Note", content);
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = le.minHeight = 70f;
        var t = Text(rt, text, 22f, SubText, TextAlignmentOptions.MidlineLeft);
        t.textWrappingMode = TextWrappingModes.Normal;
        Stretch(t.rectTransform, 24f, 24f, 0f, 0f);
    }

    private RectTransform Row(string label, out Image background)
    {
        var rt = UI("Row " + label, content);
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = le.minHeight = 64f;
        background = rt.gameObject.AddComponent<Image>();
        background.color = Color.white;
        var t = Text(rt, label, 28f, Color.white, TextAlignmentOptions.MidlineLeft);
        t.rectTransform.anchorMin = new Vector2(0f, 0f);
        t.rectTransform.anchorMax = new Vector2(0.48f, 1f);
        t.rectTransform.offsetMin = new Vector2(24f, 0f);
        t.rectTransform.offsetMax = Vector2.zero;
        return rt;
    }

    private static ColorBlock RowColors()
    {
        var c = ColorBlock.defaultColorBlock;
        c.normalColor = new Color(0.06f, 0.1f, 0.14f, 0.55f);
        c.highlightedColor = new Color(0.09f, 0.26f, 0.36f, 0.85f);
        c.selectedColor = new Color(0.11f, 0.42f, 0.6f, 0.95f);
        c.pressedColor = new Color(0.1f, 0.36f, 0.52f, 1f);
        c.disabledColor = new Color(0.1f, 0.1f, 0.12f, 0.4f);
        c.fadeDuration = 0.06f;
        return c;
    }

    private void Choice(string label, string[] options, Func<int> get, Action<int> set, string tip, bool customizesPreset = false)
    {
        var row = Row(label, out var bg);
        var c = row.gameObject.AddComponent<SettingChoice>();
        c.targetGraphic = bg;
        c.colors = RowColors();
        c.options = options;
        c.wrap = options.Length == 2;

        var area = UI("Value", row);
        area.anchorMin = new Vector2(0.52f, 0f);
        area.anchorMax = new Vector2(0.97f, 1f);
        area.offsetMin = area.offsetMax = Vector2.zero;
        Arrow(area, "<", 0f, () => { c.Step(-1); Reselect(c); });
        Arrow(area, ">", 1f, () => { c.Step(1); Reselect(c); });
        var value = Text(area, "", 28f, Color.white, TextAlignmentOptions.Center);
        Stretch(value.rectTransform, 64f, 64f, 0f, 0f);
        c.valueLabel = value;
        c.SetIndex(get(), false);
        c.changed = i =>
        {
            set(i);
            if (customizesPreset) D.preset = (int)QualityPreset.Custom;
            Changed();
        };
        refreshers.Add(() => c.SetIndex(get(), false));
        Register(c, tip);
    }

    private void Toggle(string label, Func<bool> get, Action<bool> set, string tip, bool customizesPreset = false) =>
        Choice(label, OffOn, () => get() ? 1 : 0, i => set(i == 1), tip, customizesPreset);

    private void Slider(string label, float min, float max, float step, Func<float> get, Action<float> set, Func<float, string> format, string tip, bool customizesPreset = false)
    {
        var row = Row(label, out var bg);
        bg.raycastTarget = false; // a click on the label must not move the slider
        var area = UI("Slider", row);
        area.anchorMin = new Vector2(0.52f, 0.5f);
        area.anchorMax = new Vector2(0.84f, 0.5f);
        area.sizeDelta = new Vector2(0f, 44f);
        area.anchoredPosition = Vector2.zero;
        var hit = area.gameObject.AddComponent<Image>(); // invisible, easy-to-hit drag area
        hit.color = new Color(1f, 1f, 1f, 0f);

        var track = UI("Track", area);
        track.anchorMin = new Vector2(0f, 0.5f);
        track.anchorMax = new Vector2(1f, 0.5f);
        track.sizeDelta = new Vector2(0f, 8f);
        var trackImg = track.gameObject.AddComponent<Image>();
        trackImg.color = new Color(0.1f, 0.16f, 0.22f, 1f);
        trackImg.raycastTarget = false;

        var fillArea = UI("Fill Area", area);
        fillArea.anchorMin = new Vector2(0f, 0.5f);
        fillArea.anchorMax = new Vector2(1f, 0.5f);
        fillArea.sizeDelta = new Vector2(0f, 8f);
        var fill = UI("Fill", fillArea);
        fill.sizeDelta = Vector2.zero;
        var fillImg = fill.gameObject.AddComponent<Image>();
        fillImg.color = Accent;
        fillImg.raycastTarget = false;

        var handleArea = UI("Handle Slide Area", area);
        handleArea.anchorMin = Vector2.zero;
        handleArea.anchorMax = Vector2.one;
        handleArea.offsetMin = new Vector2(10f, 0f);
        handleArea.offsetMax = new Vector2(-10f, 0f);
        var handle = UI("Handle", handleArea);
        handle.sizeDelta = new Vector2(20f, 34f);
        var handleImg = handle.gameObject.AddComponent<Image>();
        handleImg.color = Color.white;
        handleImg.raycastTarget = false;

        var s = area.gameObject.AddComponent<SettingSlider>();
        s.targetGraphic = bg;
        s.colors = RowColors();
        s.fillRect = fill;
        s.handleRect = handle;
        s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        s.minValue = min;
        s.maxValue = max;
        s.wholeNumbers = false;
        s.step = step;

        var valueLabel = Text(row, "", 28f, Color.white, TextAlignmentOptions.MidlineRight);
        valueLabel.rectTransform.anchorMin = new Vector2(0.85f, 0f);
        valueLabel.rectTransform.anchorMax = new Vector2(0.97f, 1f);
        valueLabel.rectTransform.offsetMin = valueLabel.rectTransform.offsetMax = Vector2.zero;
        s.valueLabel = valueLabel;
        s.format = format;
        s.SetValueWithoutNotify(get());
        s.ShowValue();
        s.onValueChanged.AddListener(v =>
        {
            float snapped = Mathf.Clamp(Mathf.Round(v / step) * step, min, max);
            if (!Mathf.Approximately(snapped, v)) s.SetValueWithoutNotify(snapped);
            // The Editor's Slider re-sends its value on every canvas rebuild: only a real change counts.
            if (Mathf.Abs(snapped - get()) < step * 0.01f) { s.ShowValue(); return; }
            set(snapped);
            s.ShowValue();
            if (customizesPreset) D.preset = (int)QualityPreset.Custom;
            Changed();
        });
        refreshers.Add(() => { s.SetValueWithoutNotify(get()); s.ShowValue(); });
        Register(s, tip);
    }

    private void Arrow(RectTransform parent, string glyph, float side, Action click)
    {
        var rt = UI(glyph == "<" ? "Left" : "Right", parent);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(side, 0.5f);
        rt.sizeDelta = new Vector2(56f, 48f);
        rt.anchoredPosition = Vector2.zero;
        var img = rt.gameObject.AddComponent<Image>();
        img.color = new Color(1f, 1f, 1f, 0.06f);
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener(() => click());
        var t = Text(rt, glyph, 30f, Accent, TextAlignmentOptions.Center);
        t.fontStyle = FontStyles.Bold;
        Stretch(t.rectTransform, 0f, 0f, 0f, 0f);
    }

    private static void Reselect(Selectable s)
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(s.gameObject);
    }

    private void Register(Selectable s, string tip)
    {
        rows.Add(s);
        if (!string.IsNullOrEmpty(tip)) tips[s.gameObject] = tip;
    }

    /// <summary>A value changed: apply it live, and show presets / dependent values as they are now.</summary>
    private void Changed()
    {
        GameSettings.NotifyChanged();
        foreach (var r in refreshers) r();
    }

    private void LinkNavigation()
    {
        Selectable tabSel = tabButtons.Count > tab ? tabButtons[tab] : null;
        for (int i = 0; i < rows.Count; i++)
        {
            var nav = new Navigation { mode = Navigation.Mode.Explicit };
            nav.selectOnUp = i > 0 ? rows[i - 1] : tabSel;
            nav.selectOnDown = i < rows.Count - 1 ? rows[i + 1] : backButton;
            rows[i].navigation = nav;
        }
        Selectable first = rows.Count > 0 ? rows[0] : backButton, last = rows.Count > 0 ? rows[rows.Count - 1] : tabSel;
        for (int i = 0; i < tabButtons.Count; i++)
        {
            var nav = new Navigation { mode = Navigation.Mode.Explicit };
            nav.selectOnLeft = tabButtons[(i + tabButtons.Count - 1) % tabButtons.Count];
            nav.selectOnRight = tabButtons[(i + 1) % tabButtons.Count];
            nav.selectOnDown = first;
            tabButtons[i].navigation = nav;
        }
        backButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = resetButton, selectOnUp = last };
        resetButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = backButton, selectOnUp = last };
    }

    /// <summary>Scrolls so the selected row is fully visible (keyboard / gamepad navigation).</summary>
    private void KeepVisible(RectTransform target)
    {
        if (target == null || !target.IsChildOf(content)) return;
        while (target.parent != content && target.parent != null) target = (RectTransform)target.parent;
        var corners = new Vector3[4];
        target.GetWorldCorners(corners);
        float top = viewport.InverseTransformPoint(corners[1]).y, bottom = viewport.InverseTransformPoint(corners[0]).y;
        var vp = viewport.rect;
        const float margin = 12f;
        float shift = 0f;
        if (top > vp.yMax - margin) shift = top - (vp.yMax - margin);
        else if (bottom < vp.yMin + margin) shift = bottom - (vp.yMin + margin);
        if (Mathf.Abs(shift) > 0.5f)
        {
            scroll.StopMovement();
            content.anchoredPosition -= new Vector2(0f, shift);
        }
    }

    // ================================================================ panel

    private void Build()
    {
        if (font == null) font = TMP_Settings.defaultFontAsset;
        if (headingFont == null) headingFont = font;

        root = new GameObject("SettingsRoot", typeof(RectTransform));
        root.layer = gameObject.layer;
        root.transform.SetParent(transform, false);
        var rootRt = (RectTransform)root.transform;
        Stretch(rootRt, 0f, 0f, 0f, 0f);
        var dim = root.AddComponent<Image>();
        dim.color = new Color(0.005f, 0.012f, 0.02f, 0.86f);

        var window = UI("Window", rootRt);
        window.anchorMin = window.anchorMax = new Vector2(0.5f, 0.5f);
        window.sizeDelta = new Vector2(1600f, 940f);
        window.gameObject.AddComponent<Image>().color = new Color(0.03f, 0.06f, 0.09f, 1f);
        var edge = UI("TopEdge", window);
        edge.anchorMin = new Vector2(0f, 1f);
        edge.anchorMax = new Vector2(1f, 1f);
        edge.sizeDelta = new Vector2(0f, 4f);
        edge.anchoredPosition = new Vector2(0f, -2f);
        edge.gameObject.AddComponent<Image>().color = Accent;

        var title = Text(window, "SETTINGS", 58f, Color.white, TextAlignmentOptions.TopLeft);
        title.font = headingFont;
        title.rectTransform.anchorMin = title.rectTransform.anchorMax = title.rectTransform.pivot = new Vector2(0f, 1f);
        title.rectTransform.anchoredPosition = new Vector2(56f, -30f);
        title.rectTransform.sizeDelta = new Vector2(600f, 80f);

        // Tabs.
        tabButtons.Clear();
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            var rt = UI("Tab " + Tabs[i], window);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(56f + i * 262f, -126f);
            rt.sizeDelta = new Vector2(250f, 60f);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.white;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var colors = ColorBlock.defaultColorBlock;
            colors.highlightedColor = new Color(0.75f, 0.92f, 1f);
            colors.selectedColor = new Color(0.75f, 0.92f, 1f);
            b.colors = colors;
            b.onClick.AddListener(() => ShowTab(index));
            var t = Text(rt, Tabs[i], 26f, Color.white, TextAlignmentOptions.Center);
            t.fontStyle = FontStyles.Bold;
            t.characterSpacing = 6f;
            Stretch(t.rectTransform, 0f, 0f, 0f, 0f);
            tabButtons.Add(b);
        }
        var shoulder = Text(window, "Q / E  or  LB / RB", 20f, SubText, TextAlignmentOptions.MidlineRight);
        shoulder.rectTransform.anchorMin = shoulder.rectTransform.anchorMax = shoulder.rectTransform.pivot = new Vector2(1f, 1f);
        shoulder.rectTransform.anchoredPosition = new Vector2(-56f, -140f);
        shoulder.rectTransform.sizeDelta = new Vector2(400f, 32f);

        // Scroll view.
        var scrollRt = UI("Scroll", window);
        Stretch(scrollRt, 56f, 56f, 206f, 130f);
        scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
        viewport = UI("Viewport", scrollRt);
        Stretch(viewport, 0f, 24f, 0f, 0f);
        viewport.gameObject.AddComponent<RectMask2D>();
        var vpImg = viewport.gameObject.AddComponent<Image>(); // catches drags between rows
        vpImg.color = new Color(0f, 0f, 0f, 0f);
        content = UI("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.padding = new RectOffset(0, 0, 0, 12);
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 45f;
        scroll.inertia = true;
        scroll.decelerationRate = 0.12f;
        // A thin scrollbar on the right.
        var barRt = UI("Scrollbar", scrollRt);
        barRt.anchorMin = new Vector2(1f, 0f);
        barRt.anchorMax = new Vector2(1f, 1f);
        barRt.pivot = new Vector2(1f, 0.5f);
        barRt.sizeDelta = new Vector2(8f, 0f);
        barRt.gameObject.AddComponent<Image>().color = new Color(0.1f, 0.16f, 0.22f, 1f);
        var handleRt = UI("Handle", barRt);
        Stretch(handleRt, 0f, 0f, 0f, 0f);
        var handleImg = handleRt.gameObject.AddComponent<Image>();
        handleImg.color = new Color(0.35f, 0.88f, 1f, 0.7f);
        var bar = barRt.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handleRt;
        bar.targetGraphic = handleImg;
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.navigation = new Navigation { mode = Navigation.Mode.None };
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        // Footer: hint, Reset, Back.
        hintText = Text(window, DefaultHint(), 22f, SubText, TextAlignmentOptions.MidlineLeft);
        hintText.textWrappingMode = TextWrappingModes.Normal;
        hintText.rectTransform.anchorMin = hintText.rectTransform.anchorMax = hintText.rectTransform.pivot = new Vector2(0f, 0f);
        hintText.rectTransform.anchoredPosition = new Vector2(56f, 34f);
        hintText.rectTransform.sizeDelta = new Vector2(940f, 76f);
        resetButton = FooterButton(window, "RESET TO DEFAULTS", new Vector2(-380f, 40f), new Vector2(360f, 70f), () =>
        {
            GameSettings.ResetToDefaults();
            foreach (var r in refreshers) r();
        });
        backButton = FooterButton(window, "BACK", new Vector2(-56f, 40f), new Vector2(300f, 70f), Close);
    }

    private Button FooterButton(RectTransform parent, string label, Vector2 pos, Vector2 size, Action click)
    {
        var rt = UI(label, parent);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = rt.gameObject.AddComponent<Image>();
        img.color = Color.white;
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.colors = RowColors();
        b.onClick.AddListener(() => click());
        var bar = UI("Bar", rt);
        bar.anchorMin = new Vector2(0f, 0f);
        bar.anchorMax = new Vector2(0f, 1f);
        bar.pivot = new Vector2(0f, 0.5f);
        bar.sizeDelta = new Vector2(6f, 0f);
        bar.gameObject.AddComponent<Image>().color = Accent;
        var t = Text(rt, label, 28f, Color.white, TextAlignmentOptions.Center);
        t.fontStyle = FontStyles.Bold;
        t.characterSpacing = 6f;
        Stretch(t.rectTransform, 12f, 0f, 0f, 0f);
        return b;
    }

    private static RectTransform UI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private TextMeshProUGUI Text(Transform parent, string text, float size, Color color, TextAlignmentOptions align)
    {
        var rt = UI("Text", parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    /// <summary>Fills the parent with the given insets (left, right, top, bottom).</summary>
    private static void Stretch(RectTransform rt, float left, float right, float top, float bottom)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }
}
