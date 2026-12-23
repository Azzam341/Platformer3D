using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Results screen shown by <see cref="GameStateManager"/>'s Victory state: completion time, enemies defeated,
/// damage taken and deaths in the run (<see cref="LevelStats"/>). Next Level appears only if the level names a
/// next scene; Replay starts the level again as a fresh run.
/// </summary>
public class VictoryScreen : MonoBehaviour
{
    [Tooltip("Found automatically if empty.")]
    [SerializeField] private GameStateManager game;
    [SerializeField] private UIPanel panel;
    [Tooltip("Title; its text comes from the level's GameStateManager (Results screen text).")]
    [SerializeField] private TMP_Text titleText;
    [Tooltip("Optional line under the title; hidden when the level gives none.")]
    [SerializeField] private TMP_Text subtitleText;
    [Tooltip("Left column: stat names.")]
    [SerializeField] private TMP_Text statLabels;
    [Tooltip("Right column: stat values, one per line in the same order.")]
    [SerializeField] private TMP_Text statValues;
    [SerializeField] private Button nextLevelButton;
    [SerializeField] private Button replayButton;
    [SerializeField] private Button mainMenuButton;

    private void Awake()
    {
        if (game == null) game = FindAnyObjectByType<GameStateManager>();
    }

    private void OnEnable()
    {
        if (game != null) game.StateChanged += OnStateChanged;
        if (nextLevelButton != null) nextLevelButton.onClick.AddListener(OnNextLevel);
        if (replayButton != null) replayButton.onClick.AddListener(OnReplay);
        if (mainMenuButton != null) mainMenuButton.onClick.AddListener(OnMainMenu);
    }

    private void OnDisable()
    {
        if (game != null) game.StateChanged -= OnStateChanged;
        if (nextLevelButton != null) nextLevelButton.onClick.RemoveListener(OnNextLevel);
        if (replayButton != null) replayButton.onClick.RemoveListener(OnReplay);
        if (mainMenuButton != null) mainMenuButton.onClick.RemoveListener(OnMainMenu);
    }

    private void Start()
    {
        if (panel != null) panel.Hide();
    }

    private void OnStateChanged(GameState previous, GameState next)
    {
        if (panel == null) return;
        if (next != GameState.Victory)
        {
            panel.Hide();
            return;
        }

        bool hasNext = game.HasNextLevel;
        if (nextLevelButton != null) nextLevelButton.gameObject.SetActive(hasNext);
        if (titleText != null && !string.IsNullOrEmpty(game.VictoryTitle)) titleText.text = game.VictoryTitle;
        if (subtitleText != null)
        {
            subtitleText.text = game.VictorySubtitle;
            subtitleText.gameObject.SetActive(!string.IsNullOrEmpty(game.VictorySubtitle));
        }
        FillStats(game.Stats);
        panel.Show(hasNext ? nextLevelButton : replayButton);
    }

    private void FillStats(LevelStats stats)
    {
        if (statLabels != null) statLabels.text = "Time\nEnemies defeated\nDamage taken\nDeaths";
        if (statValues == null) return;
        if (stats == null)
        {
            statValues.text = "-\n-\n-\n-";
            return;
        }
        statValues.text =
            $"{LevelStats.FormatTime(stats.ElapsedTime)}\n" +
            (stats.CountedDefeated >= 0 ? $"{stats.CountedDefeated}\n" : $"{stats.EnemiesDefeated} / {stats.EnemiesTotal}\n") +
            $"{Mathf.RoundToInt(stats.DamageTaken)}\n" +
            $"{stats.Deaths}";
    }

    private void OnNextLevel() => game.LoadNextLevel();
    private void OnReplay() => game.ReplayLevel();
    private void OnMainMenu() => game.LoadMainMenu();
}
