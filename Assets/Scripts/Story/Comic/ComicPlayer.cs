using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Plays a <see cref="ComicSequence"/> as an animated comic over everything else on screen: builds the UI at runtime,
/// runs the timeline on unscaled time, raises the sequence's story events and handles Skip.
///
/// Skip: Escape / Start / B (through <see cref="PlayerInputHandler"/> when one is assigned), or clicking/tapping the
/// prompt in the corner. The first press asks for confirmation, the second skips: the screen dips to black, the
/// timeline jumps to the sequence's skip marker (every story event on the way still fires, flagged as skipped) and
/// playback continues from there.
/// </summary>
public class ComicPlayer : MonoBehaviour
{
    [SerializeField] private ComicSequence sequence;
    [Tooltip("Start playing on Start (preview scenes). Game scenes start it from a director instead.")]
    [SerializeField] private bool playOnStart;
    [Tooltip("Canvas sorting order: above the game's HUD and menus, below the scene-loading fade (1000).")]
    [SerializeField] private int sortingOrder = 900;

    [Header("Skip")]
    [SerializeField] private bool allowSkip = true;
    [Tooltip("Reads Escape / Start / B from here. Empty = keyboard Escape and gamepad Start/B are read directly.")]
    [SerializeField] private PlayerInputHandler input;
    [Tooltip("Seconds the 'press again to skip' confirmation stays up.")]
    [SerializeField, Range(0.5f, 5f)] private float skipConfirmWindow = 2.5f;
    [SerializeField, Range(0.05f, 1f)] private float skipFadeOut = 0.25f;
    [SerializeField, Range(0.05f, 1.5f)] private float skipFadeIn = 0.5f;

    [Header("Development")]
    [Tooltip("Editor only: start this many seconds into the sequence (jump straight to the page being worked on).")]
    [SerializeField, Min(0f)] private float editorStartTime;
    [Tooltip("Editor only: playback speed.")]
    [SerializeField, Range(0.1f, 3f)] private float editorSpeed = 1f;
    [Tooltip("Editor only: R replays the sequence (preview scenes).")]
    [SerializeField] private bool editorReplayKey = true;

    /// <summary>(event id, skipped): story events from the timeline.</summary>
    public event Action<string, bool> StoryEvent;
    /// <summary>Raised once when the sequence has played to the end (after a skip too).</summary>
    public event Action Finished;

    public bool IsPlaying { get; private set; }
    public float CurrentTime { get; private set; }
    public float Duration => runtime != null ? runtime.Duration : 0f;
    public ComicSequence Sequence => sequence;

    private ComicRuntime runtime;
    private bool skipping;
    private float confirmUntil = -1f;
    private GameObject skipRoot;
    private TextMeshProUGUI skipLabel;
    private Image skipBox;
    private Image fader;
    private Coroutine skipRoutine;

    private void Start()
    {
        if (playOnStart && sequence != null) Play(sequence);
    }

    /// <summary>Plays <paramref name="seq"/> (or the assigned sequence) from the start.</summary>
    public void Play(ComicSequence seq = null)
    {
        if (seq != null) sequence = seq;
        if (sequence == null) { Debug.LogError("ComicPlayer: no sequence to play.", this); return; }
        StopInternal(false);
        runtime = new ComicRuntime(sequence, transform, sortingOrder);
        runtime.EventRaised += OnRuntimeEvent;
        BuildSkipUI();
        CurrentTime = 0f;
#if UNITY_EDITOR
        if (editorStartTime > 0f) Seek(Mathf.Min(editorStartTime, runtime.Duration - 0.01f));
#endif
        IsPlaying = true;
        runtime.Evaluate(CurrentTime);
    }

    /// <summary>Plays the current sequence again from the beginning.</summary>
    public void Replay() => Play(sequence);

    /// <summary>Stops and removes the comic without raising <see cref="Finished"/>.</summary>
    public void Stop() => StopInternal(false);

    /// <summary>Asks to skip: the first call shows the confirmation, a second call within the window skips.</summary>
    public void RequestSkip()
    {
        if (!CanSkip) return;
        if (Time.unscaledTime <= confirmUntil) Skip();
        else confirmUntil = Time.unscaledTime + skipConfirmWindow;
    }

    /// <summary>Skips to the sequence's skip marker immediately (no confirmation).</summary>
    public void Skip()
    {
        if (!CanSkip) return;
        confirmUntil = -1f;
        skipRoutine = StartCoroutine(SkipRoutine());
    }

    public bool CanSkip => allowSkip && IsPlaying && !skipping && runtime != null && CurrentTime < runtime.SkipTime - 0.05f;

    /// <summary>Jumps to <paramref name="time"/>. Story events between the current time and the target fire as skipped.</summary>
    public void Seek(float time)
    {
        if (runtime == null) return;
        time = Mathf.Clamp(time, 0f, runtime.Duration);
        runtime.StopOneShots();
        if (time > CurrentTime) runtime.FireTriggers(CurrentTime, time, true);
        CurrentTime = time;
        runtime.Evaluate(CurrentTime);
    }

    private void Update()
    {
        if (!IsPlaying || runtime == null) return;
        ReadSkipInput();
#if UNITY_EDITOR
        if (editorReplayKey && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && playOnStart) { Replay(); return; }
#endif
        if (!skipping)
        {
            // Long frames (a loading hitch) slow the comic down instead of jumping it ahead: sound and picture stay together.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 20f);
#if UNITY_EDITOR
            dt *= editorSpeed;
#endif
            float prev = CurrentTime;
            CurrentTime = Mathf.Min(CurrentTime + dt, runtime.Duration);
            runtime.FireTriggers(prev, CurrentTime, false);
            if (runtime == null) return; // an event handler stopped the comic
            runtime.Evaluate(CurrentTime);
        }
        UpdateSkipUI();
        if (CurrentTime >= runtime.Duration && !skipping) Finish();
    }

    private void ReadSkipInput()
    {
        if (!CanSkip) return;
        bool pressed;
        if (input != null) pressed = input.PausePressed || input.MenuBackPressed;
        else
        {
            pressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            var pad = Gamepad.current;
            if (pad != null) pressed |= pad.startButton.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame;
        }
        if (pressed) RequestSkip();
    }

    private IEnumerator SkipRoutine()
    {
        skipping = true;
        fader.gameObject.SetActive(true);
        float startMaster = runtime.AudioMaster;
        for (float t = 0f; t < skipFadeOut; t += Time.unscaledDeltaTime)
        {
            float k = t / skipFadeOut;
            fader.color = new Color(0f, 0f, 0f, k);
            runtime.AudioMaster = startMaster * (1f - k);
            runtime.Evaluate(CurrentTime); // keep the picture (and ambience volume) alive under the fade
            yield return null;
        }
        fader.color = Color.black;
        runtime.AudioMaster = 0f;
        runtime.StopAudio();
        Seek(runtime.SkipTime);
        runtime.AudioMaster = 1f;
        runtime.Evaluate(CurrentTime);
        UpdateSkipUI();
        for (float t = 0f; t < skipFadeIn; t += Time.unscaledDeltaTime)
        {
            fader.color = new Color(0f, 0f, 0f, 1f - t / skipFadeIn);
            yield return null;
        }
        fader.gameObject.SetActive(false);
        skipping = false;
        skipRoutine = null;
    }

    private void Finish()
    {
        IsPlaying = false;
        StopInternal(true);
    }

    private void StopInternal(bool raiseFinished)
    {
        if (skipRoutine != null) { StopCoroutine(skipRoutine); skipRoutine = null; }
        skipping = false;
        bool hadRuntime = runtime != null;
        if (runtime != null)
        {
            runtime.EventRaised -= OnRuntimeEvent;
            runtime.Destroy();
            runtime = null;
        }
        if (skipRoot != null) Destroy(skipRoot.transform.parent.gameObject);
        skipRoot = null;
        IsPlaying = false;
        if (raiseFinished && hadRuntime) Finished?.Invoke();
    }

    private void OnRuntimeEvent(string id, bool skipped) => StoryEvent?.Invoke(id, skipped);

    private void OnDestroy()
    {
        if (runtime != null) { runtime.EventRaised -= OnRuntimeEvent; runtime.Destroy(); runtime = null; }
    }

    // ---------------------------------------------------------------- skip prompt

    private void BuildSkipUI()
    {
        var theme = sequence.theme;
        var go = new GameObject("ComicSkip", typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(transform, false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder + 1;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();

        var fadeRt = ComicLayout.Child("SkipFade", go.transform);
        ComicLayout.Stretch(fadeRt);
        fader = fadeRt.gameObject.AddComponent<Image>();
        fader.color = Color.clear;
        fader.raycastTarget = false;
        fadeRt.gameObject.SetActive(false);

        var btnRt = ComicLayout.Child("SkipPrompt", go.transform);
        btnRt.anchorMin = btnRt.anchorMax = btnRt.pivot = new Vector2(1f, 0f);
        btnRt.anchoredPosition = new Vector2(-48f, 40f);
        btnRt.sizeDelta = new Vector2(420f, 70f);
        skipBox = btnRt.gameObject.AddComponent<Image>();
        skipBox.color = theme != null ? theme.skipBoxColor : new Color(0f, 0f, 0f, 0.6f);
        var button = btnRt.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        var nav = button.navigation;
        nav.mode = Navigation.Mode.None; // never selected by gamepad navigation: Start/B skip instead
        button.navigation = nav;
        button.onClick.AddListener(RequestSkip);

        var labelRt = ComicLayout.Child("Label", btnRt);
        ComicLayout.Stretch(labelRt);
        labelRt.offsetMin = new Vector2(20f, 0f);
        labelRt.offsetMax = new Vector2(-20f, 0f);
        skipLabel = labelRt.gameObject.AddComponent<TextMeshProUGUI>();
        if (theme != null && theme.captionFont != null) skipLabel.font = theme.captionFont;
        skipLabel.fontSize = 30f;
        skipLabel.characterSpacing = 6f;
        skipLabel.alignment = TextAlignmentOptions.Center;
        skipLabel.color = theme != null ? theme.skipTextColor : Color.white;
        skipLabel.raycastTarget = false;
        skipRoot = btnRt.gameObject;
        if (EventSystem.current == null) Debug.LogWarning("ComicPlayer: no EventSystem in the scene; the skip prompt can't be clicked (keys still work).", this);
        UpdateSkipUI();
    }

    private void UpdateSkipUI()
    {
        if (skipRoot == null) return;
        bool show = allowSkip && CanSkip;
        if (skipRoot.activeSelf != show) skipRoot.SetActive(show);
        if (!show) return;
        bool confirming = Time.unscaledTime <= confirmUntil;
        var scheme = input != null ? input.ActiveScheme
            : Application.isMobilePlatform ? PlayerInputHandler.InputScheme.Touch : PlayerInputHandler.InputScheme.KeyboardMouse;
        string key = scheme == PlayerInputHandler.InputScheme.Gamepad ? "START" : scheme == PlayerInputHandler.InputScheme.Touch ? "" : "ESC";
        string text;
        if (confirming) text = scheme == PlayerInputHandler.InputScheme.Touch ? "TAP AGAIN TO SKIP" : $"[{key}] AGAIN TO SKIP";
        else text = string.IsNullOrEmpty(key) ? "SKIP  >>" : $"[{key}]  SKIP  >>";
        if (skipLabel.text != text) skipLabel.text = text;
        float a = confirming ? 1f : 0.55f;
        var c = skipLabel.color;
        if (!Mathf.Approximately(c.a, a)) { c.a = a; skipLabel.color = c; }
    }
}
