using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Title screen menu: Play starts a new game in the first level (the lab, which opens with the Chapter 01 story),
/// Levels opens the level select (<see cref="LevelSelectMenu"/>: any level reached so far, started with its story),
/// Controls opens the controls reference, Settings opens the settings panel (graphics, audio, controls, gameplay),
/// Quit exits (stops Play mode in the Editor; hidden in a browser).
/// Works with mouse/touch and with keyboard/gamepad navigation (Play is selected on start). Escape / B / Start close
/// the controls, level select or settings panel. The menu fades in after a short delay, while the 3D set's camera pushes in.
/// </summary>
public class TitleScreen : MonoBehaviour
{
    [Tooltip("First level, loaded by Play. Must be in File > Build Profiles scene list.")]
    [SerializeField] private string gameScene = "SciFiFacility";
    [SerializeField] private Button playButton;
    [SerializeField] private Button levelsButton;
    [SerializeField] private Button controlsButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button quitButton;

    [Header("Controls panel (optional)")]
    [SerializeField] private UIPanel controlsPanel;
    [SerializeField] private Button controlsBackButton;

    [Header("Level select panel (optional)")]
    [SerializeField] private UIPanel levelsPanel;
    [SerializeField] private LevelSelectMenu levelSelect;
    [SerializeField] private Button levelsBackButton;

    [Header("Settings panel (optional)")]
    [SerializeField] private SettingsMenu settingsMenu;

    [Header("Intro")]
    [Tooltip("The main menu (title, buttons). Fades in after Intro Delay; not interactable while the controls panel is open.")]
    [SerializeField] private CanvasGroup menuGroup;
    [SerializeField, Range(0f, 5f)] private float introDelay = 1.2f;
    [SerializeField, Range(0.05f, 3f)] private float introFade = 1.2f;

    private InputAction back;
    private float shownAt;

    private void Awake()
    {
        // The game scene locks the cursor; make sure it is usable here.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Time.timeScale = 1f;

        // Quitting isn't possible in a browser tab.
        if (quitButton != null && Application.platform == RuntimePlatform.WebGLPlayer)
        {
            quitButton.gameObject.SetActive(false);
            var lastButton = settingsButton != null ? settingsButton : controlsButton;
            if (lastButton != null)
            {
                var nav = lastButton.navigation;
                nav.selectOnDown = null;
                lastButton.navigation = nav;
            }
        }

        back = new InputAction("TitleBack", InputActionType.Button, "<Keyboard>/escape");
        back.AddBinding("<Gamepad>/buttonEast");
        back.AddBinding("<Gamepad>/start");
        back.AddBinding("<Joystick>/button2");
        shownAt = Time.unscaledTime;
        if (menuGroup != null) menuGroup.alpha = introDelay > 0f ? 0f : 1f;
    }

    private void OnEnable()
    {
        back.Enable();
        if (playButton != null) playButton.onClick.AddListener(Play);
        if (levelsButton != null) levelsButton.onClick.AddListener(OpenLevels);
        if (levelsBackButton != null) levelsBackButton.onClick.AddListener(CloseLevels);
        if (controlsButton != null) controlsButton.onClick.AddListener(OpenControls);
        if (settingsButton != null) settingsButton.onClick.AddListener(OpenSettings);
        if (quitButton != null) quitButton.onClick.AddListener(Quit);
        if (controlsBackButton != null) controlsBackButton.onClick.AddListener(CloseControls);
        if (settingsMenu != null) settingsMenu.Closed += OnSettingsClosed;
    }

    private void OnDisable()
    {
        back.Disable();
        if (playButton != null) playButton.onClick.RemoveListener(Play);
        if (levelsButton != null) levelsButton.onClick.RemoveListener(OpenLevels);
        if (levelsBackButton != null) levelsBackButton.onClick.RemoveListener(CloseLevels);
        if (controlsButton != null) controlsButton.onClick.RemoveListener(OpenControls);
        if (settingsButton != null) settingsButton.onClick.RemoveListener(OpenSettings);
        if (quitButton != null) quitButton.onClick.RemoveListener(Quit);
        if (controlsBackButton != null) controlsBackButton.onClick.RemoveListener(CloseControls);
        if (settingsMenu != null) settingsMenu.Closed -= OnSettingsClosed;
    }

    private void OnDestroy() => back?.Dispose();

    private void Start()
    {
        if (controlsPanel != null) controlsPanel.Hide();
        if (levelsPanel != null) levelsPanel.Hide();
        Select(playButton);
    }

    private void Update()
    {
        if (menuGroup != null && menuGroup.alpha < 1f && !PanelOpen)
        {
            float k = Mathf.Clamp01((Time.unscaledTime - shownAt - introDelay) / introFade);
            menuGroup.alpha = k * k * (3f - 2f * k);
        }
        if (back.WasPressedThisFrame())
        {
            if (ControlsOpen) CloseControls();
            else if (LevelsOpen) CloseLevels();
            else if (SettingsOpen) settingsMenu.Back();
        }
        // Keep a button selected for keyboard and gamepad (a mouse click on empty space clears the selection).
        // A generic Bluetooth controller is a Joystick, not a Gamepad.
        if (!PanelOpen && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null &&
            (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame || Gamepad.current != null && Gamepad.current.wasUpdatedThisFrame ||
             Joystick.current != null && Joystick.current.wasUpdatedThisFrame))
            Select(playButton);
    }

    private bool ControlsOpen => controlsPanel != null && controlsPanel.IsVisible;
    private bool LevelsOpen => levelsPanel != null && levelsPanel.IsVisible;
    private bool SettingsOpen => settingsMenu != null && settingsMenu.IsOpen;
    private bool PanelOpen => ControlsOpen || LevelsOpen || SettingsOpen;

    /// <summary>New game: a fresh run of the game scene, loaded with a fade.</summary>
    public void Play()
    {
        if (SceneLoader.IsLoading) return;
        LevelSession.Reset();
        SceneLoader.Load(gameScene);
    }

    /// <summary>Opens the level select with the furthest open level selected.</summary>
    public void OpenLevels()
    {
        if (levelsPanel == null || SceneLoader.IsLoading) return;
        if (menuGroup != null) { menuGroup.alpha = 0f; menuGroup.interactable = false; }
        Selectable first = levelsBackButton;
        if (levelSelect != null)
        {
            levelSelect.Refresh();
            if (levelSelect.DefaultSelection != null) first = levelSelect.DefaultSelection;
        }
        levelsPanel.Show(first);
    }

    public void CloseLevels()
    {
        if (levelsPanel == null) return;
        levelsPanel.Hide();
        if (menuGroup != null) { menuGroup.alpha = 1f; menuGroup.interactable = true; }
        Select(levelsButton);
    }

    public void OpenControls()
    {
        if (controlsPanel == null || SceneLoader.IsLoading) return;
        // The menu steps aside while the panel is open (the set stays visible behind the panel's dim).
        if (menuGroup != null) { menuGroup.alpha = 0f; menuGroup.interactable = false; }
        controlsPanel.Show(controlsBackButton);
    }

    public void CloseControls()
    {
        if (controlsPanel == null) return;
        controlsPanel.Hide();
        if (menuGroup != null) { menuGroup.alpha = 1f; menuGroup.interactable = true; }
        Select(controlsButton);
    }

    public void OpenSettings()
    {
        if (settingsMenu == null || SceneLoader.IsLoading) return;
        if (menuGroup != null) { menuGroup.alpha = 0f; menuGroup.interactable = false; }
        settingsMenu.Open();
    }

    private void OnSettingsClosed()
    {
        if (menuGroup != null) { menuGroup.alpha = 1f; menuGroup.interactable = true; }
        Select(settingsButton);
    }

    public void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private static void Select(Selectable s)
    {
        if (s == null || EventSystem.current == null || !s.isActiveAndEnabled) return;
        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(s.gameObject);
    }
}
