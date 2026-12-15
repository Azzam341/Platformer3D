using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The title screen's level select (2026-12-15): one card per level (thumbnail, chapter, name, objective, status).
/// Choosing an open card starts that level as a new run, so its part of the Chapter 01 story plays first (the
/// forest's part also hands over the blaster) exactly as when the level is reached in the story.
///
/// A level opens once it has been reached in the story (<see cref="GameProgress.HasReached"/>, recorded by
/// GameStateManager), when the level before it has been finished, or, for a level marked
/// <see cref="LevelCard.openWhenGunFound"/>, once the blaster has been found (the forest: progress from before the
/// level select existed). The first level is always open. Turn off <see cref="lockUnreached"/> to open every level.
/// Finished levels show CLEARED and their best time.
/// </summary>
public class LevelSelectMenu : MonoBehaviour
{
    [Serializable]
    public class LevelCard
    {
        [Tooltip("Scene loaded by this card (must be in the build's scene list).")]
        public string scene;
        public Button button;
        [Tooltip("Status line: CLEARED / best time, NOT CLEARED YET, or LOCKED.")]
        public TMP_Text status;
        [Tooltip("Shown over the card while the level is locked.")]
        public GameObject lockOverlay;
        [Tooltip("Open from the start (the first level).")]
        public bool alwaysOpen;
        [Tooltip("Also open once the blaster has been found (GameProgress.GunUnlocked).")]
        public bool openWhenGunFound;
        [Tooltip("An endless level: the status shows the best distance instead of CLEARED / time.")]
        public bool showBestDistance;
    }

    [SerializeField] private LevelCard[] cards = Array.Empty<LevelCard>();
    [Tooltip("Locked levels can't be chosen until they have been reached. Off = every level is open.")]
    [SerializeField] private bool lockUnreached = true;
    [SerializeField] private Color clearedColor = new Color(0.45f, 1f, 0.6f);
    [SerializeField] private Color openColor = new Color(0.62f, 0.78f, 0.9f);
    [SerializeField] private Color lockedColor = new Color(1f, 0.55f, 0.45f);

    /// <summary>The card to select when the menu opens: the furthest open level.</summary>
    public Selectable DefaultSelection { get; private set; }

    private void Awake()
    {
        foreach (var card in cards)
        {
            if (card == null || card.button == null) continue;
            string scene = card.scene;
            card.button.onClick.AddListener(() => Play(scene));
        }
    }

    private void OnEnable() => Refresh();

    /// <summary>Reads the saved progress and updates every card (open / locked, status line).</summary>
    public void Refresh()
    {
        DefaultSelection = null;
        bool previousCleared = false;
        foreach (var card in cards)
        {
            if (card == null || card.button == null) continue;
            bool open = !lockUnreached || card.alwaysOpen || GameProgress.HasReached(card.scene) || previousCleared
                        || (card.openWhenGunFound && GameProgress.GunUnlocked);
            bool cleared = GameProgress.HasCleared(card.scene);
            card.button.interactable = open;
            if (card.lockOverlay != null) card.lockOverlay.SetActive(!open);
            if (card.status != null)
            {
                float best = GameProgress.BestTime(card.scene);
                float bestDistance = GameProgress.BestDistance(card.scene);
                if (!open) { card.status.text = "LOCKED   REACH IT IN THE STORY"; card.status.color = lockedColor; }
                else if (card.showBestDistance) { card.status.text = bestDistance > 0f ? $"BEST {Mathf.FloorToInt(bestDistance)} M" : "NO RIDE YET"; card.status.color = bestDistance > 0f ? clearedColor : openColor; }
                else if (cleared) { card.status.text = best > 0f ? $"CLEARED   BEST {FormatTime(best)}" : "CLEARED"; card.status.color = clearedColor; }
                else { card.status.text = "NOT CLEARED YET"; card.status.color = openColor; }
            }
            if (open) DefaultSelection = card.button;
            previousCleared = cleared;
        }
    }

    /// <summary>Starts <paramref name="scene"/> as a new run (with its story intro), loaded with a fade.</summary>
    public void Play(string scene)
    {
        if (string.IsNullOrEmpty(scene) || SceneLoader.IsLoading) return;
        LevelSession.Reset();
        SceneLoader.Load(scene);
    }

    private static string FormatTime(float seconds)
    {
        int s = Mathf.FloorToInt(seconds);
        return $"{s / 60:00}:{s % 60:00}";
    }
}
