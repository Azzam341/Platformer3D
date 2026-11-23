using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Pause menu for the game scene: Resume, Main Menu and Quit. The whole UI is built at runtime in
/// <see cref="Awake"/>, so the scene only needs this one component on one GameObject.
///
/// Pause = <c>Time.timeScale 0</c> + <c>AudioListener.pause</c>; <see cref="HitStop"/> is cancelled and suspended
/// so it can neither un-freeze the pause nor leave the scale at 0 afterwards. Gameplay input is gated through
/// <see cref="PlayerInputHandler.SetPaused"/> (separate from the death gate, so a dead player stays
/// input-disabled after Resume). Opens with Escape / Android back, gamepad Start or joystick Start (all read
/// by <see cref="PlayerInputHandler.PausePressed"/>) and, on touch devices, an on-screen button.
/// While paused, Escape / Start / UI Cancel (gamepad B) resume. Works with mouse, touch, keyboard,
/// gamepad and generic HID / SDL joysticks (see <see cref="JoystickUIBindings"/>).
/// </summary>
[DisallowMultipleComponent]
public class PauseMenu : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Source of the pause input and the gameplay input gate. Found automatically if left empty.")]
    [SerializeField] private PlayerInputHandler input;
    [Tooltip("Scene loaded by Main Menu. Must be in File > Build Profiles scene list.")]
    [SerializeField] private string titleScene = "TitleScreen";
    [Tooltip("TextMeshPro font for every label. Empty = the TMP default font.")]
    [SerializeField] private TMP_FontAsset font;

    [Header("Style")]
    [SerializeField] private Color overlayColor = new Color(0f, 0f, 0f, 0.6f);
    [SerializeField] private Color buttonNormal = new Color(0.18f, 0.52f, 0.78f, 1f);
    [Tooltip("Used for both highlighted and selected.")]
    [SerializeField] private Color buttonHighlighted = new Color(0.26f, 0.66f, 0.95f, 1f);
    [SerializeField] private Color buttonPressed = new Color(0.12f, 0.38f, 0.6f, 1f);
    [SerializeField] private float titleSize = 96f;
    [SerializeField] private float buttonLabelSize = 48f;
    [SerializeField] private Vector2 buttonSize = new Vector2(420f, 96f);
    [SerializeField] private float buttonGap = 24f;
    [Tooltip("Above the touch controls canvas (sorting order 100).")]
    [SerializeField] private int canvasSortingOrder = 200;

    [Header("Touch")]
    [Tooltip("Size of the on-screen pause button (canvas units). Only shown while touch controls are active.")]
    [SerializeField] private float touchButtonSize = 110f;
    [Tooltip("Distance of the pause button from the top-left corner of the safe area (canvas units).")]
    [SerializeField] private float touchButtonMargin = 40f;

    private const float TouchButtonAlpha = 0.8f;

    private bool paused;
    private bool loading;
    private float savedTimeScale = 1f;
    private int lastToggleFrame = -1;

    private InputSystemUIInputModule uiModule;
    private IDisposable joystickUI;

    private Canvas canvas;
    private GameObject overlay;
    private GameObject pauseButtonObject;
    private RectTransform pauseButtonRect;
    private Button resumeButton;
    private Button menuButton;
    private Button quitButton;

    private Rect lastSafeArea;
    private Vector2Int lastScreenSize;
    private float lastCanvasScale;
    private int uiLayer;

    /// <summary>True while the game is paused.</summary>
    public bool IsPaused => paused;

    private void Awake()
    {
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();

        // Lets generic HID / SDL joysticks drive the menu (clone of the module's UI actions).
        uiModule = FindAnyObjectByType<InputSystemUIInputModule>();
        joystickUI = JoystickUIBindings.Apply(uiModule);

        BuildUI();
    }

    private void OnDisable()
    {
        // Never leak a frozen state (scene change, disabled component, stopping Play mode).
        if (!paused) return;
        paused = false;
        HitStop.Suspended = false;
        Time.timeScale = savedTimeScale;
        AudioListener.pause = false;
    }

    private void OnDestroy()
    {
        joystickUI?.Dispose();
        joystickUI = null;
    }

    private void Update()
    {
        bool pausePressed = input != null && input.PausePressed;

        if (!paused)
        {
            if (pausePressed) Pause();
        }
        else if (Time.frameCount != lastToggleFrame && (pausePressed || CancelPressed()))
        {
            // Evaluated against the state at the start of the frame: the press that opened the menu
            // (Escape also fires UI Cancel) cannot close it again in the same frame.
            Resume();
        }

        UpdateTouchButton();
    }

    // ------------------------------------------------------------------ pause / resume

    /// <summary>Freezes the game and shows the menu.</summary>
    public void Pause()
    {
        if (paused || loading) return;
        paused = true;
        lastToggleFrame = Time.frameCount;

        HitStop.Cancel(); // restores the pre-hitstop scale so the saved scale is clean
        savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        HitStop.Suspended = true;

        if (input != null) input.SetPaused(true);

        overlay.SetActive(true);
        if (pauseButtonObject != null) pauseButtonObject.SetActive(false);
        Select(null);
        Select(resumeButton.gameObject);
    }

    /// <summary>Hides the menu and returns to the game. Never re-enables input of a dead player.</summary>
    public void Resume()
    {
        if (!paused || lastToggleFrame == Time.frameCount) return;
        paused = false;
        lastToggleFrame = Time.frameCount;

        overlay.SetActive(false);
        HitStop.Suspended = false;
        Time.timeScale = savedTimeScale;
        AudioListener.pause = false;
        Select(null);

        // Re-locks the cursor / shows touch controls only if gameplay input is enabled.
        if (input != null) input.SetPaused(false);
    }

    private void MainMenu()
    {
        if (loading) return;
        loading = true;
        paused = false; // the cleanup below replaces OnDisable's

        HitStop.Cancel();
        HitStop.Suspended = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;

        SceneManager.LoadScene(titleScene);
    }

    private void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private bool CancelPressed()
    {
        if (uiModule == null) return false;
        InputActionReference reference = uiModule.cancel;
        InputAction action = reference != null ? reference.action : null;
        return action != null && action.WasPressedThisFrame();
    }

    private static void Select(GameObject go)
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go);
    }

    // ------------------------------------------------------------------ touch button

    private void UpdateTouchButton()
    {
        if (pauseButtonObject == null) return;

        // Unlike the touch controls it stays reachable when the player is dead.
        bool show = !paused && !loading && input != null && input.MobileControlsActive;
        if (pauseButtonObject.activeSelf != show) pauseButtonObject.SetActive(show);
        if (show) ApplySafeArea();
    }

    // Same idea as MobileInputUI.ApplySafeArea: keep the button clear of notches and rounded corners.
    private void ApplySafeArea()
    {
        Rect safe = Screen.safeArea;
        var screenSize = new Vector2Int(Screen.width, Screen.height);
        float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        if (safe == lastSafeArea && screenSize == lastScreenSize && Mathf.Approximately(scale, lastCanvasScale)) return;
        if (screenSize.x <= 0 || screenSize.y <= 0) return;

        lastSafeArea = safe;
        lastScreenSize = screenSize;
        lastCanvasScale = scale;

        // Safe area is in pixels (origin bottom-left); the canvas is in scaled units.
        float left = safe.xMin / scale;
        float top = (screenSize.y - safe.yMax) / scale;
        pauseButtonRect.anchoredPosition = new Vector2(touchButtonMargin + left, -(touchButtonMargin + top));
    }

    // ------------------------------------------------------------------ UI construction

    private void BuildUI()
    {
        int layer = LayerMask.NameToLayer("UI");
        uiLayer = layer >= 0 ? layer : 0;

        RectTransform canvasRect = NewRect("PauseCanvas", transform,
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvas = canvasRect.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortingOrder;

        var scaler = canvasRect.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Touch-only pause button, top-left (HUD health bar is top-right, touch controls bottom / right).
        Button pauseButton = NewButton(canvasRect, "PauseButton", "II",
            new Vector2(touchButtonMargin, -touchButtonMargin), new Vector2(touchButtonSize, touchButtonSize),
            new Vector2(0f, 1f), TouchButtonAlpha);
        pauseButtonObject = pauseButton.gameObject;
        pauseButtonRect = (RectTransform)pauseButton.transform;
        pauseButton.onClick.AddListener(Pause);
        pauseButtonObject.SetActive(false);

        // Full-screen dim overlay, active only while paused.
        RectTransform overlayRect = NewRect("Overlay", canvasRect, typeof(Image));
        Stretch(overlayRect);
        Image overlayImage = overlayRect.GetComponent<Image>();
        overlayImage.color = overlayColor;
        overlayImage.raycastTarget = true; // swallow clicks so nothing behind the menu is hit
        overlay = overlayRect.gameObject;

        RectTransform title = NewRect("Title", overlayRect, typeof(TextMeshProUGUI));
        Center(title, new Vector2(0f, 200f), new Vector2(800f, 120f));
        ConfigureLabel(title.GetComponent<TextMeshProUGUI>(), "PAUSED", titleSize);

        float step = buttonSize.y + buttonGap;
        resumeButton = NewButton(overlayRect, "ResumeBtn", "Resume", new Vector2(0f, 60f), buttonSize);
        menuButton = NewButton(overlayRect, "MenuBtn", "Main Menu", new Vector2(0f, 60f - step), buttonSize);
        quitButton = NewButton(overlayRect, "QuitBtn", "Quit", new Vector2(0f, 60f - 2f * step), buttonSize);

        resumeButton.onClick.AddListener(Resume);
        menuButton.onClick.AddListener(MainMenu);
        quitButton.onClick.AddListener(Quit);

        // Quitting isn't possible in a browser tab. Navigation is Automatic, so the rest still works.
        if (Application.platform == RuntimePlatform.WebGLPlayer)
            quitButton.gameObject.SetActive(false);

        overlay.SetActive(false);
    }

    private Button NewButton(RectTransform parent, string name, string text, Vector2 position, Vector2 size,
        Vector2? anchorPivot = null, float alpha = 1f)
    {
        Vector2 anchor = anchorPivot ?? new Vector2(0.5f, 0.5f);
        RectTransform rect = NewRect(name, parent, typeof(Image), typeof(Button));
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        var image = rect.GetComponent<Image>();
        image.color = Color.white; // tinted by the button's color block
        var button = rect.GetComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = MakeColors(alpha);

        RectTransform label = NewRect("Label", rect, typeof(TextMeshProUGUI));
        Stretch(label);
        ConfigureLabel(label.GetComponent<TextMeshProUGUI>(), text, buttonLabelSize);
        return button;
    }

    private ColorBlock MakeColors(float alpha)
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = WithAlpha(buttonNormal, alpha);
        colors.highlightedColor = WithAlpha(buttonHighlighted, alpha);
        colors.selectedColor = WithAlpha(buttonHighlighted, alpha);
        colors.pressedColor = WithAlpha(buttonPressed, alpha);
        colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        return colors;
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        color.a *= alpha;
        return color;
    }

    private void ConfigureLabel(TextMeshProUGUI label, string text, float size)
    {
        if (font != null) label.font = font;
        label.text = text;
        label.fontSize = size;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
    }

    private RectTransform NewRect(string name, Transform parent, params Type[] components)
    {
        var types = new Type[components.Length + 1];
        types[0] = typeof(RectTransform);
        Array.Copy(components, 0, types, 1, components.Length);

        var go = new GameObject(name, types) { layer = uiLayer };
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void Center(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }
}
