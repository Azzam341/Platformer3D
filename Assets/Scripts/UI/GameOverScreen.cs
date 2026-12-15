using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Game Over screen: shown by <see cref="GameStateManager"/>'s GameOver state (after the player's last life is lost,
/// or after any death in a level without lives). Restart Level reloads the level (full lives again) and keeps the
/// run's death count (the motorcycle chase resumes from its last checkpoint); Main Menu leaves the level.
/// Nothing is lost by leaving from here, so neither button asks for confirmation.
/// </summary>
public class GameOverScreen : MonoBehaviour
{
    [Tooltip("Found automatically if empty.")]
    [SerializeField] private GameStateManager game;
    [SerializeField] private UIPanel panel;
    [Tooltip("Optional: set to 'GAME OVER' when the level has lives, 'DEFEATED' otherwise.")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text detailText;
    [SerializeField] private Button retryButton;
    [SerializeField] private Button mainMenuButton;

    private void Awake()
    {
        if (game == null) game = FindAnyObjectByType<GameStateManager>();
    }

    private void OnEnable()
    {
        if (game != null) game.StateChanged += OnStateChanged;
        if (retryButton != null) retryButton.onClick.AddListener(OnRetry);
        if (mainMenuButton != null) mainMenuButton.onClick.AddListener(OnMainMenu);
    }

    private void OnDisable()
    {
        if (game != null) game.StateChanged -= OnStateChanged;
        if (retryButton != null) retryButton.onClick.RemoveListener(OnRetry);
        if (mainMenuButton != null) mainMenuButton.onClick.RemoveListener(OnMainMenu);
    }

    private void Start()
    {
        if (panel != null) panel.Hide();
    }

    private void OnStateChanged(GameState previous, GameState next)
    {
        if (panel == null) return;
        if (next != GameState.GameOver)
        {
            panel.Hide();
            return;
        }
        bool hasLives = game.Lives != null;
        if (titleText != null) titleText.text = hasLives ? "GAME OVER" : "DEFEATED";
        if (detailText != null)
        {
            int deaths = LevelSession.Deaths;
            string deathText = deaths == 1 ? "1 death this run" : $"{deaths} deaths this run";
            detailText.text = hasLives ? $"All {game.Lives.StartingLives} lives lost  ·  {deathText}" : deathText;
            // The motorcycle chase: Retry resumes at the last checkpoint passed.
            if (LevelSession.Checkpoint > 0f) detailText.text += $"  ·  Retry from the {LevelSession.Checkpoint:0} M checkpoint";
        }
        panel.Show(retryButton);
    }

    private void OnRetry() => game.RestartLevel();
    private void OnMainMenu() => game.LoadMainMenu();
}
