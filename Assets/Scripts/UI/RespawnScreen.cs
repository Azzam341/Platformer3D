using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Full-screen fade used when the player loses a life: fades to black with a short message ("LIFE LOST",
/// lives left), holds while <see cref="CheckpointManager"/> moves the player, then fades back in. Driven by
/// <see cref="GameStateManager"/>; uses unscaled time so it works whatever the time scale.
/// </summary>
public class RespawnScreen : MonoBehaviour
{
    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text subtitle;

    private void Awake()
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = group.interactable = false;
    }

    public IEnumerator FadeOut(float duration, string titleText, string subtitleText)
    {
        if (title != null) title.text = titleText;
        if (subtitle != null) subtitle.text = subtitleText;
        group.blocksRaycasts = true; // no touch input reaches the game while the screen is dark
        yield return Fade(1f, duration);
    }

    public IEnumerator FadeIn(float duration)
    {
        yield return Fade(0f, duration);
        group.blocksRaycasts = false;
    }

    private IEnumerator Fade(float target, float duration)
    {
        float from = group.alpha;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Lerp(from, target, t / duration);
            yield return null;
        }
        group.alpha = target;
    }
}
