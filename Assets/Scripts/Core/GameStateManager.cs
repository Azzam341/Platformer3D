using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Owns the state of a gameplay scene (Playing, Paused, GameOver, Victory) and everything that must change
/// with it: the time scale, audio pause, hitstop suspension and the player's menu input gate. Menus never
/// touch those directly; they listen to <see cref="StateChanged"/> and call the public commands below.
///
/// One per level scene. Every scene change goes through <see cref="SceneLoader"/>, which also resets the
/// global state, so the game can never stay paused or frozen after leaving a level.
/// </summary>
[DefaultExecutionOrder(-50)] // after PlayerInputHandler (-100) has read this frame's input
public class GameStateManager : MonoBehaviour
{
    [Header("References (found automatically if empty)")]
    [SerializeField] private PlayerInputHandler input;
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private LevelStats stats;

    [Header("Lives and checkpoints (optional; found automatically if empty)")]
    [Tooltip("With lives, a death costs one and the player respawns at the checkpoint; Game Over only when none are left. " +
             "Without, a death goes straight to Game Over.")]
    [SerializeField] private PlayerLives lives;
    [SerializeField] private CheckpointManager checkpoints;
    [SerializeField] private RespawnScreen respawnScreen;
    [Tooltip("Real-time seconds the death stays visible before the screen fades for a respawn.")]
    [SerializeField, Range(0f, 5f)] private float respawnDelay = 1.3f;
    [SerializeField, Range(0.05f, 2f)] private float respawnFadeOut = 0.4f;
    [Tooltip("Real-time seconds the screen stays dark while the player is moved.")]
    [SerializeField, Range(0f, 2f)] private float respawnHold = 0.5f;
    [SerializeField, Range(0.05f, 2f)] private float respawnFadeIn = 0.5f;

    [Header("Scenes")]
    [Tooltip("Scene loaded by 'Main Menu'. Must be in the Build Profiles scene list.")]
    [SerializeField] private string mainMenuScene = "TitleScreen";
    [Tooltip("Scene loaded by 'Next Level'. Empty = this is the last level and the button is hidden.")]
    [SerializeField] private string nextLevelScene = "";

    [Header("Timing")]
    [Tooltip("Real-time seconds between the player's death and the Game Over screen, so the death is visible.")]
    [SerializeField, Range(0f, 5f)] private float gameOverDelay = 1.5f;

    [Header("Results screen text")]
    [Tooltip("Title of the results screen for this level (for example ESCAPED for the final level).")]
    [SerializeField] private string victoryTitle = "LEVEL COMPLETE";
    [Tooltip("Optional line under the title. Empty = hidden.")]
    [SerializeField, TextArea(1, 3)] private string victorySubtitle = "";

    [Tooltip("The demo ends here: the results screen becomes a thank-you with Main Menu and Quit Game only.")]
    [SerializeField] private bool demoEnd;

    [Header("Focus")]
    [Tooltip("Pause when the game window loses focus or the app goes to the background. " +
             "Builds only: never in the Editor, where clicking the Inspector would pause the game.")]
    [SerializeField] private bool pauseOnFocusLoss = true;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private GameState state = GameState.Playing;
    [SerializeField, ReadOnly] private bool playerDead;

    public GameState State => state;
    public bool IsPlayerDead => playerDead;
    public bool HasNextLevel => !string.IsNullOrEmpty(nextLevelScene);
    public LevelStats Stats => stats;
    public PlayerLives Lives => lives;
    public string VictoryTitle => victoryTitle;
    public string VictorySubtitle => victorySubtitle;
    public bool DemoEnd => demoEnd;
    /// <summary>True while an ending cinematic runs (gameplay input off, no pausing).</summary>
    public bool InCinematic { get; private set; }

    /// <summary>True when a pause would be accepted right now.</summary>
    public bool CanPause => state == GameState.Playing && !playerDead && !InCinematic && !SceneLoader.IsLoading;

    /// <summary>(previous, next) — raised after the time scale and input gate have been updated.</summary>
    public event Action<GameState, GameState> StateChanged;

    /// <summary>
    /// Raised while paused when Escape, Start or B is pressed. The pause menu uses it to step back
    /// (close a sub-panel, cancel a confirmation, or resume). With no listener the game simply resumes.
    /// </summary>
    public event Action BackRequested;

    private Coroutine gameOverRoutine;
#if UNITY_WEBGL && !UNITY_EDITOR
    private bool cursorWasLocked;
#endif

    private void Awake()
    {
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
        if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
        if (stats == null) stats = GetComponent<LevelStats>();
        if (lives == null) lives = FindAnyObjectByType<PlayerLives>();
        if (checkpoints == null) checkpoints = FindAnyObjectByType<CheckpointManager>();
        if (respawnScreen == null) respawnScreen = FindAnyObjectByType<RespawnScreen>(FindObjectsInactive.Include);

        LevelSession.Enter(gameObject.scene.name);
        GameProgress.MarkReached(gameObject.scene.name); // opens it in the title's level select
        // A level always starts running, whatever state the previous scene was left in.
        SceneLoader.ResetGlobalState();
    }

    private void OnEnable()
    {
        if (playerHealth != null) playerHealth.Died += OnPlayerDied;
    }

    private void OnDisable()
    {
        if (playerHealth != null) playerHealth.Died -= OnPlayerDied;
    }

    private void OnDestroy()
    {
        // Leaving the scene by any route (including stopping Play mode) must not leave time frozen.
        if (state != GameState.Playing) SceneLoader.ResetGlobalState();
    }

    private void Update()
    {
        if (input == null) return;

        switch (state)
        {
            case GameState.Playing:
                if (input.PausePressed && CanPause) Pause();
                else WatchBrowserPointerLock();
                break;

            case GameState.Paused:
                if ((input.PausePressed || input.MenuBackPressed) && !SceneLoader.IsLoading) RequestBack();
                break;
        }
    }

    // ---- Commands (called by menus and level objects) -----------------------------------------------

    /// <summary>Opens the pause menu. Ignored while dead, in another menu or during a scene change.</summary>
    public void Pause()
    {
        if (CanPause) SetState(GameState.Paused);
    }

    /// <summary>Closes the pause menu and gives control back to the player.</summary>
    public void Resume()
    {
        // Not during a scene change: a confirmed Restart / Main Menu must not un-pause the level while it fades out.
        if (state == GameState.Paused && !SceneLoader.IsLoading) SetState(GameState.Playing);
    }

    /// <summary>
    /// Starts an ending cinematic (for example walking into the light): gameplay input is switched off, the
    /// level timer stops and pausing is disabled, while the game keeps running so effects can play. Finish it
    /// with <see cref="CompleteLevel"/>. Returns false if not allowed (dead, menu open, already running).
    /// </summary>
    public bool BeginCinematic()
    {
        if (state != GameState.Playing || playerDead || InCinematic) return false;
        InCinematic = true;
        if (stats != null) stats.Stop();
        if (input != null) input.SetPaused(true);
        return true;
    }

    /// <summary>
    /// Ends a cinematic that hands control back to the player (a story intro before gameplay): gameplay input
    /// returns, pausing is allowed again and the level timer resumes. Ending cinematics (<see cref="EscapeEnding"/>)
    /// never call this; they finish with <see cref="CompleteLevel"/>.
    /// </summary>
    public void EndCinematic()
    {
        if (!InCinematic) return;
        InCinematic = false;
        if (state != GameState.Playing) return;
        if (stats != null) stats.Resume();
        if (input != null) input.SetPaused(false);
    }

    /// <summary>
    /// Ends the level as a win (called by <see cref="LevelGoal"/>). Ignored if the player is dead or a
    /// menu is open. Returns true if the level was completed.
    /// </summary>
    public bool CompleteLevel()
    {
        if (state != GameState.Playing || playerDead) return false;
        if (stats != null) stats.Stop();
        RecordCleared();
        SetState(GameState.Victory);
        return true;
    }

    /// <summary>Level select progress: this level is finished (best time kept) and the next one is open.</summary>
    private void RecordCleared()
    {
        GameProgress.MarkCleared(gameObject.scene.name, stats != null ? stats.ElapsedTime : -1f);
        if (HasNextLevel) GameProgress.MarkReached(nextLevelScene);
    }

    /// <summary>
    /// Reloads this level. The run continues: the death count is kept, and the motorcycle chase resumes from its last
    /// checkpoint (<see cref="LevelSession.Checkpoint"/>). Used by Game Over's Retry.
    /// </summary>
    public void RestartLevel() => SceneLoader.Load(gameObject.scene.name);

    /// <summary>Reloads this level from its very beginning (pause menu Restart): a chase checkpoint is forgotten too.</summary>
    public void RestartFromStart()
    {
        if (SceneLoader.IsLoading) return;
        LevelSession.ClearCheckpoint();
        RestartLevel();
    }

    /// <summary>Plays this level again as a fresh run (death count reset).</summary>
    public void ReplayLevel()
    {
        if (SceneLoader.IsLoading) return;
        LevelSession.Reset();
        SceneLoader.Load(gameObject.scene.name);
    }

    /// <summary>Loads the next level as a fresh run. Does nothing if this is the last level.</summary>
    public void LoadNextLevel()
    {
        if (!HasNextLevel || SceneLoader.IsLoading) return;
        // A level that hands straight over to the next one (the lab's exit) has finished too.
        if (state != GameState.Victory) RecordCleared();
        LevelSession.Reset();
        SceneLoader.Load(nextLevelScene);
    }

    /// <summary>Returns to the main menu.</summary>
    public void LoadMainMenu() => SceneLoader.Load(mainMenuScene);

    // ---- Internals ----------------------------------------------------------------------------------

    private void RequestBack()
    {
        if (BackRequested != null) BackRequested.Invoke();
        else Resume();
    }

    private void SetState(GameState next)
    {
        if (next == state) return;
        GameState previous = state;
        state = next;

        bool menuOpen = next != GameState.Playing;
        if (menuOpen)
        {
            HitStop.Cancel();        // end a running hitstop first so it can't restore time later
            HitStop.Suspended = true;
            Time.timeScale = 0f;     // freezes players, enemies, animation and physics
        }
        else
        {
            HitStop.Suspended = false;
            Time.timeScale = 1f;
        }
        AudioListener.pause = next == GameState.Paused;
        if (input != null) input.SetPaused(menuOpen);
#if UNITY_WEBGL && !UNITY_EDITOR
        cursorWasLocked = false; // the cursor is re-locked by the player's next click, not immediately
#endif

        StateChanged?.Invoke(previous, next);
    }

    private void OnPlayerDied()
    {
        // One death = one life: ignored while a death is already being handled.
        if (playerDead || state == GameState.Victory) return;
        playerDead = true;
        LevelSession.RecordDeath();
        if (gameOverRoutine != null) StopCoroutine(gameOverRoutine);
        bool respawn = lives != null && checkpoints != null && lives.LoseLife();
        gameOverRoutine = StartCoroutine(respawn ? RespawnAfterDelay() : GameOverAfterDelay());
    }

    private IEnumerator RespawnAfterDelay()
    {
        if (respawnDelay > 0f) yield return new WaitForSecondsRealtime(respawnDelay);
        if (state != GameState.Playing) { gameOverRoutine = null; yield break; } // left the level meanwhile
        int left = lives.Lives;
        if (respawnScreen != null)
            yield return respawnScreen.FadeOut(respawnFadeOut, "LIFE LOST", left == 1 ? "1 life left" : $"{left} lives left");
        checkpoints.RespawnPlayer();
        lives.NotifyRespawned();
        playerDead = false;
        if (respawnHold > 0f) yield return new WaitForSecondsRealtime(respawnHold);
        if (respawnScreen != null) yield return respawnScreen.FadeIn(respawnFadeIn);
        gameOverRoutine = null;
    }

    private IEnumerator GameOverAfterDelay()
    {
        if (gameOverDelay > 0f) yield return new WaitForSecondsRealtime(gameOverDelay);
        gameOverRoutine = null;
        // Can't be paused while dead, so the state is still Playing here.
        if (state == GameState.Playing) SetState(GameState.GameOver);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) AutoPause();
    }

    private void OnApplicationPause(bool pausedByOS)
    {
        if (pausedByOS) AutoPause();
    }

    private void AutoPause()
    {
        if (pauseOnFocusLoss && !Application.isEditor) Pause();
    }

    /// <summary>
    /// WebGL: the browser takes Escape to release the mouse pointer and may never pass the key to the game.
    /// If the pointer lock is lost during play, open the pause menu instead.
    /// </summary>
    private void WatchBrowserPointerLock()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        if (cursorWasLocked && !locked && !input.MobileControlsActive && CanPause)
        {
            Pause();
            return;
        }
        cursorWasLocked = locked;
#endif
    }

    private void OnValidate()
    {
        if (mainMenuScene != null) mainMenuScene = mainMenuScene.Trim();
        if (nextLevelScene != null) nextLevelScene = nextLevelScene.Trim();
    }
}
