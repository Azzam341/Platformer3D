using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Pause menu: Resume, Restart Level, Controls, Settings and Main Menu. Opens and closes with
/// <see cref="GameStateManager"/>'s Paused state; it never changes time or input itself.
/// Escape / Start / B step back: confirmation → pause menu, controls / settings → pause menu, pause menu → resume.
/// Restart and Main Menu ask for confirmation because they discard progress in the level.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    [Tooltip("Found automatically if empty.")]
    [SerializeField] private GameStateManager game;

    [Header("Panels")]
    [SerializeField] private UIPanel pausePanel;
    [SerializeField] private UIPanel controlsPanel;
    [SerializeField] private ConfirmDialog confirmDialog;

    [Header("Buttons")]
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button restartButton;
    [SerializeField] private Button controlsButton;
    [SerializeField] private Button mainMenuButton;
    [SerializeField] private Button controlsBackButton;

    [Header("Settings (optional)")]
    [SerializeField] private Button settingsButton;
    [SerializeField] private SettingsMenu settingsMenu;

    [Header("Text")]
    [SerializeField] private string restartQuestion = "Restart this level?\nYour progress in this level will be lost.";
    [SerializeField] private string mainMenuQuestion = "Return to the main menu?\nYour progress in this level will be lost.";

    private void Awake()
    {
        if (game == null) game = FindAnyObjectByType<GameStateManager>();
    }

    private void OnEnable()
    {
        if (game != null)
        {
            game.StateChanged += OnStateChanged;
            game.BackRequested += Back;
        }
        AddListener(resumeButton, OnResume);
        AddListener(restartButton, OnRestart);
        AddListener(controlsButton, OpenControls);
        AddListener(mainMenuButton, OnMainMenu);
        AddListener(controlsBackButton, CloseControls);
        AddListener(settingsButton, OpenSettings);
        if (settingsMenu != null) settingsMenu.Closed += OnSettingsClosed;
    }

    private void OnDisable()
    {
        if (game != null)
        {
            game.StateChanged -= OnStateChanged;
            game.BackRequested -= Back;
        }
        RemoveListener(resumeButton, OnResume);
        RemoveListener(restartButton, OnRestart);
        RemoveListener(controlsButton, OpenControls);
        RemoveListener(mainMenuButton, OnMainMenu);
        RemoveListener(controlsBackButton, CloseControls);
        RemoveListener(settingsButton, OpenSettings);
        if (settingsMenu != null) settingsMenu.Closed -= OnSettingsClosed;
    }

    private void Start() => HideAll();

    private void OnStateChanged(GameState previous, GameState next)
    {
        if (next == GameState.Paused) pausePanel.Show(resumeButton);
        else HideAll();
    }

    private void HideAll()
    {
        if (confirmDialog != null) confirmDialog.Close();
        if (controlsPanel != null) controlsPanel.Hide();
        if (settingsMenu != null) settingsMenu.Hide();
        if (pausePanel != null) pausePanel.Hide();
    }

    /// <summary>Escape / Start / B while paused.</summary>
    private void Back()
    {
        if (confirmDialog != null && confirmDialog.IsOpen) confirmDialog.Cancel();
        else if (controlsPanel != null && controlsPanel.IsVisible) CloseControls();
        else if (settingsMenu != null && settingsMenu.IsOpen) settingsMenu.Back();
        else game.Resume();
    }

    private void OnResume() => game.Resume();

    private void OnRestart()
    {
        pausePanel.Hide();
        confirmDialog.Open(restartQuestion, "Restart", game.RestartFromStart, () => pausePanel.Show(restartButton));
    }

    private void OnMainMenu()
    {
        pausePanel.Hide();
        confirmDialog.Open(mainMenuQuestion, "Main Menu", game.LoadMainMenu, () => pausePanel.Show(mainMenuButton));
    }

    private void OpenControls()
    {
        pausePanel.Hide();
        controlsPanel.Show(controlsBackButton);
    }

    private void CloseControls()
    {
        controlsPanel.Hide();
        pausePanel.Show(controlsButton);
    }

    private void OpenSettings()
    {
        if (settingsMenu == null) return;
        pausePanel.Hide();
        settingsMenu.Open();
    }

    private void OnSettingsClosed()
    {
        if (game != null && game.State == GameState.Paused) pausePanel.Show(settingsButton);
    }

    private static void AddListener(Button b, UnityEngine.Events.UnityAction a)
    {
        if (b != null) b.onClick.AddListener(a);
    }

    private static void RemoveListener(Button b, UnityEngine.Events.UnityAction a)
    {
        if (b != null) b.onClick.RemoveListener(a);
    }
}
