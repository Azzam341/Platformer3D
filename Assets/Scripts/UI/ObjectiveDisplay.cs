using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Top-centre objective banner. Follows every <see cref="EncounterController"/> it is given:
/// encounter start → "ELIMINATE ALL HOSTILES" + "HOSTILES REMAINING: n" (stays up, count updates the moment an enemy
/// dies, with a small pulse); encounter complete → "AREA SECURED" for a few seconds, then fades away.
/// Other scripts can show short messages too (<see cref="ShowTimed"/>), e.g. the intro text or a locked exit.
/// Timers use game time, so a message waits while the game is paused.
/// </summary>
public class ObjectiveDisplay : MonoBehaviour
{
    [Tooltip("Encounters to follow. Empty = every EncounterController in the scene.")]
    [SerializeField] private EncounterController[] encounters = System.Array.Empty<EncounterController>();

    [Header("Graphics")]
    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text subtitle;
    [Tooltip("Scaled briefly when the count changes.")]
    [SerializeField] private RectTransform pulseTarget;

    [Header("Timing")]
    [SerializeField, Range(0.05f, 1f)] private float fadeDuration = 0.25f;
    [SerializeField, Range(0.5f, 10f)] private float securedDuration = 3f;
    [SerializeField, Range(1f, 1.5f)] private float pulseScale = 1.12f;

    [Header("Colours")]
    [SerializeField] private Color hostileColor = new Color(1f, 0.45f, 0.35f, 1f);
    [SerializeField] private Color securedColor = new Color(0.45f, 1f, 0.75f, 1f);
    [SerializeField] private Color infoColor = new Color(0.55f, 0.88f, 1f, 1f);

    [Header("Intro message (optional)")]
    [SerializeField] private string introTitle = "";
    [SerializeField] private string introSubtitle = "";
    [SerializeField, Range(0f, 10f)] private float introDuration = 5f;

    private Coroutine fadeRoutine, hideRoutine, pulseRoutine;
    private EncounterController activeEncounter;

    private void Awake()
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        if (encounters == null || encounters.Length == 0)
            encounters = FindObjectsByType<EncounterController>(FindObjectsInactive.Include);
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;
    }

    private void OnEnable()
    {
        foreach (var e in encounters)
        {
            if (e == null) continue;
            e.Started += OnStarted;
            e.RemainingChanged += OnRemainingChanged;
            e.Completed += OnCompleted;
            e.WasReset += OnReset;
        }
    }

    private void OnDisable()
    {
        foreach (var e in encounters)
        {
            if (e == null) continue;
            e.Started -= OnStarted;
            e.RemainingChanged -= OnRemainingChanged;
            e.Completed -= OnCompleted;
            e.WasReset -= OnReset;
        }
    }

    private void Start()
    {
        if (!string.IsNullOrEmpty(introTitle) && introDuration > 0f)
            ShowTimed(introTitle, introSubtitle, introDuration, infoColor);
    }

    private void OnStarted(EncounterController e)
    {
        activeEncounter = e;
        ShowPersistent(e.ObjectiveTitle, e.RemainingText, hostileColor);
    }

    private void OnRemainingChanged(EncounterController e, int remaining)
    {
        if (e != activeEncounter) return;
        if (subtitle != null) subtitle.text = e.RemainingText;
        Pulse();
    }

    private void OnCompleted(EncounterController e)
    {
        if (e == activeEncounter) activeEncounter = null;
        ShowTimed(e.SecuredTitle, e.DisplayName, securedDuration, securedColor);
    }

    private void OnReset(EncounterController e)
    {
        if (e != activeEncounter) return;
        activeEncounter = null;
        if (hideRoutine != null) { StopCoroutine(hideRoutine); hideRoutine = null; }
        FadeTo(0f);
    }

    /// <summary>Shows a message that stays until replaced.</summary>
    public void ShowPersistent(string titleText, string subtitleText, Color color)
    {
        SetText(titleText, subtitleText, color);
        if (hideRoutine != null) { StopCoroutine(hideRoutine); hideRoutine = null; }
        FadeTo(1f);
        Pulse();
    }

    /// <summary>Shows a message for <paramref name="seconds"/>, then fades it out (unless an encounter is running).</summary>
    public void ShowTimed(string titleText, string subtitleText, float seconds, Color color)
    {
        SetText(titleText, subtitleText, color);
        if (hideRoutine != null) StopCoroutine(hideRoutine);
        FadeTo(1f);
        Pulse();
        hideRoutine = StartCoroutine(HideAfter(seconds));
    }

    /// <summary>Same as <see cref="ShowTimed(string,string,float,Color)"/> in the information colour.</summary>
    public void ShowTimed(string titleText, string subtitleText, float seconds) =>
        ShowTimed(titleText, subtitleText, seconds, infoColor);

    private IEnumerator HideAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        hideRoutine = null;
        if (activeEncounter != null) ShowPersistent(activeEncounter.ObjectiveTitle, activeEncounter.RemainingText, hostileColor);
        else FadeTo(0f);
    }

    private void SetText(string titleText, string subtitleText, Color color)
    {
        if (title != null)
        {
            title.text = titleText;
            title.color = color;
        }
        if (subtitle != null)
        {
            subtitle.text = subtitleText;
            subtitle.gameObject.SetActive(!string.IsNullOrEmpty(subtitleText));
        }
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
        fadeRoutine = null;
    }

    private void Pulse()
    {
        if (pulseTarget == null) return;
        if (pulseRoutine != null) StopCoroutine(pulseRoutine);
        pulseRoutine = StartCoroutine(PulseRoutine());
    }

    private IEnumerator PulseRoutine()
    {
        const float duration = 0.25f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = t / duration;
            pulseTarget.localScale = Vector3.one * Mathf.Lerp(pulseScale, 1f, k * k);
            yield return null;
        }
        pulseTarget.localScale = Vector3.one;
        pulseRoutine = null;
    }
}
