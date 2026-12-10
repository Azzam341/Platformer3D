using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Short, unobtrusive control prompts, one at a time. Each step can be tied to a room (<see cref="TutorialZone"/>):
/// it waits until the player enters that room, so every room teaches its own mechanic (e.g. Move / Look / Sprint
/// in the first room, Jump / Hover in the platforming room, Attack and Combo in the first combat rooms).
/// Each prompt shows the controls of the device the player is actually using (keyboard and mouse, gamepad or
/// touch, from <see cref="PlayerInputHandler.ActiveScheme"/>) and updates live if they switch.
/// A prompt leaves as soon as the action is performed (after a short minimum so it can be read), after a timeout,
/// or when the player moves on to a later room. Actions the player has already done are skipped unless the step
/// is marked Always Show (it then waits for the action to be done again). Prompts are not shown again in the
/// same session (optionally ever, through PlayerPrefs). Nothing pauses or blocks the game.
/// </summary>
public class TutorialPrompts : MonoBehaviour
{
    // New values are only ever appended: steps are serialized by index.
    public enum Action { Move, Look, Jump, Hover, Sprint, Attack, Combo, Hint }

    [Serializable]
    public class Step
    {
        public Action action;
        [Tooltip("Room the player must enter before this prompt shows. Empty = shows in order right away.")]
        public TutorialZone zone;
        [Tooltip("Show even if the action was already done earlier; the prompt then waits for it to be done again.")]
        public bool alwaysShow;
        [Tooltip("Seconds on screen (Hint steps, or a timeout other than Max Show). 0 = Max Show.")]
        [Min(0f)] public float duration;
        [TextArea(1, 2)] public string keyboardMouse;
        [TextArea(1, 2)] public string gamepad;
        [TextArea(1, 2)] public string touch;
    }

    [Header("References (found automatically if empty)")]
    [SerializeField] private PlayerInputHandler input;
    [SerializeField] private PlayerController player;

    [Header("Graphics")]
    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text label;

    [Header("Steps (in order)")]
    [SerializeField] private Step[] steps = Array.Empty<Step>();

    [Header("Timing (game time)")]
    [Tooltip("Seconds before the first prompt can show.")]
    [SerializeField, Range(0f, 15f)] private float startDelay = 3f;
    [Tooltip("Seconds a prompt stays at least, even if the action is done at once.")]
    [SerializeField, Range(0.2f, 5f)] private float minShow = 1.2f;
    [Tooltip("Seconds after which a prompt leaves on its own.")]
    [SerializeField, Range(2f, 20f)] private float maxShow = 7f;
    [SerializeField, Range(0f, 3f)] private float gapBetween = 0.8f;
    [SerializeField, Range(0.05f, 1f)] private float fadeDuration = 0.25f;

    [Header("What counts as done")]
    [SerializeField, Range(0.1f, 3f)] private float moveSeconds = 0.6f;
    [SerializeField, Range(5f, 180f)] private float lookDegrees = 45f;
    [SerializeField, Range(0.1f, 3f)] private float hoverSeconds = 0.35f;
    [SerializeField, Range(0.1f, 3f)] private float sprintSeconds = 0.6f;
    [Tooltip("Combo is done when this combo step starts (0-based: 2 = the third hit).")]
    [SerializeField, Range(1, 5)] private int comboStep = 2;

    [Header("Memory")]
    [Tooltip("Also remember finished prompts between game sessions (PlayerPrefs). Off: they come back after restarting the game, but not after a retry.")]
    [SerializeField] private bool rememberAcrossSessions = false;
    [SerializeField] private string prefsKey = "Tutorial.SciFiFacility";

    [Header("Sound (optional)")]
    [SerializeField] private AudioSource uiSource;
    [SerializeField] private AudioClip promptSound;

    private static readonly HashSet<string> sessionDone = new HashSet<string>();
    private readonly Dictionary<Action, float> progress = new Dictionary<Action, float>();
    private readonly HashSet<Action> performed = new HashSet<Action>();
    private Step current;
    private Coroutine fadeRoutine;

    private void Awake()
    {
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (group == null) group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;
    }

    private void OnEnable()
    {
        if (input != null) input.SchemeChanged += OnSchemeChanged;
        if (player != null)
        {
            var sm = player.GetComponent<PlayerStateMachine>();
            var combo = player.GetComponent<PlayerMeleeCombo>();
            if (sm != null) sm.StateChanged += OnStateChanged;
            if (combo != null) combo.AttackStarted += OnAttackStarted;
        }
    }

    private void OnDisable()
    {
        if (input != null) input.SchemeChanged -= OnSchemeChanged;
        if (player != null)
        {
            var sm = player.GetComponent<PlayerStateMachine>();
            var combo = player.GetComponent<PlayerMeleeCombo>();
            if (sm != null) sm.StateChanged -= OnStateChanged;
            if (combo != null) combo.AttackStarted -= OnAttackStarted;
        }
    }

    private void Start()
    {
        if (!GameSettings.Current.tutorialHints) return; // Settings > Gameplay > Tutorial hints
        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        if (startDelay > 0f) yield return new WaitForSeconds(startDelay);
        for (int i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            if (IsDone(step, i)) continue;
            // Wait for the step's room; give up on it if the player has already reached a later room.
            while (step.zone != null && !ZoneReached(step.zone) && !Superseded(i)) yield return null;
            if (Superseded(i) || IsDone(step, i)) continue;
            yield return ShowStep(step, i);
            if (gapBetween > 0f) yield return new WaitForSeconds(gapBetween);
        }
    }

    private IEnumerator ShowStep(Step step, int index)
    {
        if (step.alwaysShow)
        {
            // Teach it here even if it was done earlier: wait for a fresh performance.
            performed.Remove(step.action);
            progress.Remove(step.action);
        }
        current = step;
        label.text = TextFor(step);
        FadeTo(1f);
        if (uiSource != null && promptSound != null) uiSource.PlayOneShot(promptSound);
        float timeout = step.duration > 0f ? step.duration : maxShow;
        float shown = 0f;
        while (shown < timeout && !(performed.Contains(step.action) && shown >= minShow) && !Superseded(index))
        {
            shown += Time.deltaTime;
            yield return null;
        }
        MarkDone(step, index); // done, timed out or left behind: either way it is not shown again
        current = null;
        FadeTo(0f);
        yield return new WaitForSeconds(fadeDuration);
    }

    private void Update()
    {
        if (input == null || player == null || !input.InputEnabled || input.IsPaused) return;
        float dt = Time.deltaTime;
        if (input.MoveInput.magnitude > 0.5f) Accumulate(Action.Move, dt, moveSeconds);
        Accumulate(Action.Look, input.CameraInput.magnitude, lookDegrees);
        if (player.StateMachine != null && player.StateMachine.CurrentState == PlayerState.Hovering) Accumulate(Action.Hover, dt, hoverSeconds);
        if (player.Movement != null && player.Movement.IsSprinting) Accumulate(Action.Sprint, dt, sprintSeconds);
    }

    private void Accumulate(Action a, float amount, float needed)
    {
        if (amount <= 0f || performed.Contains(a)) return;
        progress.TryGetValue(a, out float p);
        p += amount;
        progress[a] = p;
        if (p >= needed) performed.Add(a);
    }

    private void OnStateChanged(PlayerState previous, PlayerState next)
    {
        if (next == PlayerState.Jumping) performed.Add(Action.Jump);
    }

    private void OnAttackStarted(int index)
    {
        performed.Add(Action.Attack);
        if (index >= comboStep) performed.Add(Action.Combo);
    }

    private void OnSchemeChanged(PlayerInputHandler.InputScheme scheme)
    {
        if (current != null) label.text = TextFor(current);
    }

    private bool ZoneReached(TutorialZone zone) => zone.Check(player != null ? player.transform.position : Vector3.zero);

    /// <summary>True if a later step belongs to a different room the player has already entered.</summary>
    private bool Superseded(int index)
    {
        var zone = steps[index].zone;
        for (int j = index + 1; j < steps.Length; j++)
        {
            var later = steps[j].zone;
            if (later != null && later != zone && ZoneReached(later)) return true;
        }
        return false;
    }

    private string TextFor(Step step)
    {
        var scheme = input != null ? input.ActiveScheme : PlayerInputHandler.InputScheme.KeyboardMouse;
        string text = scheme == PlayerInputHandler.InputScheme.Gamepad ? step.gamepad
                    : scheme == PlayerInputHandler.InputScheme.Touch ? step.touch : step.keyboardMouse;
        return string.IsNullOrEmpty(text) ? step.keyboardMouse : text;
    }

    private string Key(Step step, int index) => $"{prefsKey}.{index}.{step.action}";

    private bool IsDone(Step step, int index)
    {
        string key = Key(step, index);
        return (!step.alwaysShow && performed.Contains(step.action)) || sessionDone.Contains(key)
               || (rememberAcrossSessions && PlayerPrefs.GetInt(key, 0) == 1);
    }

    private void MarkDone(Step step, int index)
    {
        string key = Key(step, index);
        sessionDone.Add(key);
        if (rememberAcrossSessions) PlayerPrefs.SetInt(key, 1);
    }

    private void FadeTo(float target)
    {
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        fadeRoutine = StartCoroutine(Fade(target));
    }

    private IEnumerator Fade(float target)
    {
        float from = group.alpha;
        for (float t = 0f; t < fadeDuration; t += Time.deltaTime)
        {
            group.alpha = Mathf.Lerp(from, target, t / fadeDuration);
            yield return null;
        }
        group.alpha = target;
    }

    /// <summary>Clears the remembered prompts (this session and PlayerPrefs) so the tutorial shows again.</summary>
    [ContextMenu("Reset tutorial progress")]
    public void ResetProgress()
    {
        sessionDone.Clear();
        for (int i = 0; i < steps.Length; i++) PlayerPrefs.DeleteKey(Key(steps[i], i));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => sessionDone.Clear();
}
