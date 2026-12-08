using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD lives counter: one icon per life (lit = remaining, dim = lost) and a number. A lost life briefly flashes
/// the row. Reads <see cref="PlayerLives"/>; hidden if the level has no lives system.
/// </summary>
public class LivesDisplay : MonoBehaviour
{
    [Tooltip("Found automatically if empty.")]
    [SerializeField] private PlayerLives lives;
    [SerializeField] private CanvasGroup group;
    [Tooltip("Icons, left to right; extra icons beyond the starting lives are hidden.")]
    [SerializeField] private Image[] icons = System.Array.Empty<Image>();
    [SerializeField] private TMP_Text countText;
    [SerializeField] private Color litColor = new Color(0.35f, 1f, 0.8f, 1f);
    [SerializeField] private Color lostColor = new Color(1f, 1f, 1f, 0.18f);
    [SerializeField] private Color flashColor = new Color(1f, 0.35f, 0.3f, 1f);

    private Coroutine flash;

    private void Awake()
    {
        if (lives == null) lives = FindAnyObjectByType<PlayerLives>();
        if (group == null) group = GetComponent<CanvasGroup>();
    }

    private void OnEnable()
    {
        if (lives != null) lives.LivesChanged += OnLivesChanged;
    }

    private void OnDisable()
    {
        if (lives != null) lives.LivesChanged -= OnLivesChanged;
    }

    private void Start()
    {
        if (group != null) group.alpha = lives != null ? 1f : 0f;
        Refresh();
    }

    private void OnLivesChanged(int now, int before)
    {
        Refresh();
        if (now < before && isActiveAndEnabled)
        {
            if (flash != null) StopCoroutine(flash);
            flash = StartCoroutine(Flash(now));
        }
    }

    private void Refresh()
    {
        if (lives == null) return;
        for (int i = 0; i < icons.Length; i++)
        {
            if (icons[i] == null) continue;
            icons[i].gameObject.SetActive(i < lives.StartingLives);
            icons[i].color = i < lives.Lives ? litColor : lostColor;
        }
        if (countText != null) countText.text = "x" + lives.Lives;
    }

    private IEnumerator Flash(int lostIndex)
    {
        // The icon that just went out blinks red a few times (unscaled: also visible if the game is frozen).
        Image icon = lostIndex >= 0 && lostIndex < icons.Length ? icons[lostIndex] : null;
        for (int i = 0; i < 4; i++)
        {
            if (icon != null) icon.color = flashColor;
            if (countText != null) countText.color = flashColor;
            yield return new WaitForSecondsRealtime(0.15f);
            if (icon != null) icon.color = lostColor;
            if (countText != null) countText.color = Color.white;
            yield return new WaitForSecondsRealtime(0.15f);
        }
        flash = null;
        Refresh();
    }
}
