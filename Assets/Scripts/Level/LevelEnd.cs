using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// End of the level. When the player enters the trigger on this object it waits <see cref="showDelay"/>, then
/// freezes the game the same way <see cref="PauseMenu"/> does (timeScale 0, AudioListener paused, HitStop
/// cancelled and suspended, gameplay input gated with <see cref="PlayerInputHandler.SetPaused"/>) and shows a
/// "LEVEL COMPLETE" overlay with "Main Menu" and "Play Again". The scene's PauseMenu is disabled while the
/// overlay is up so Escape cannot overlap it. Every frozen setting is restored before a scene is loaded.
/// The overlay is built at runtime (same approach and colours as PauseMenu), so the scene needs only this
/// component, a trigger collider and an EventSystem.
/// </summary>
[DisallowMultipleComponent]
public class LevelEnd : MonoBehaviour
{
    [Header("Trigger")]
    [Tooltip("Tag of the player (the trigger only reacts to this tag, on the collider or its root).")]
    [SerializeField] private string playerTag = "Player";
    [Tooltip("Seconds between touching the trigger and the overlay appearing.")]
    [SerializeField, Min(0f)] private float showDelay = 0.8f;

    [Header("Scenes")]
    [Tooltip("Scene loaded by Main Menu. Must be in File > Build Profiles scene list.")]
    [SerializeField] private string titleScene = "TitleScreen";

    [Header("UI")]
    [SerializeField] private string message = "LEVEL COMPLETE";
    [Tooltip("TextMeshPro font for every label. Empty = the TMP default font.")]
    [SerializeField] private TMP_FontAsset font;
    [Tooltip("Above the touch controls (100) and the pause menu canvas (200).")]
    [SerializeField] private int canvasSortingOrder = 210;
    [SerializeField] private Color overlayColor = new Color(0f, 0f, 0f, 0.6f);
    [SerializeField] private Color buttonNormal = new Color(0.18f, 0.52f, 0.78f, 1f);
    [Tooltip("Used for both highlighted and selected.")]
    [SerializeField] private Color buttonHighlighted = new Color(0.26f, 0.66f, 0.95f, 1f);
    [SerializeField] private Color buttonPressed = new Color(0.12f, 0.38f, 0.6f, 1f);
    [SerializeField] private float titleSize = 96f;
    [SerializeField] private float buttonLabelSize = 48f;
    [SerializeField] private Vector2 buttonSize = new Vector2(420f, 96f);
    [SerializeField] private float buttonGap = 24f;

    [Header("Audio (optional)")]
    [Tooltip("Played once when the overlay appears. Plays through the pause.")]
    [SerializeField] private AudioClip completeClip;
    [SerializeField, Range(0f, 1f)] private float completeVolume = 0.8f;

    private PlayerInputHandler input;
    private PauseMenu pauseMenu;
    private AudioSource audioSource;
    private Coroutine showRoutine;
    private GameObject overlay;
    private Button menuButton;
    private Button againButton;
    private bool triggered;
    private bool shown;
    private bool loading;
    private float savedTimeScale = 1f;
    private int uiLayer;

    /// <summary>True once the player reached the end (the overlay appears after the delay).</summary>
    public bool Triggered => triggered;
    /// <summary>True while the overlay is visible and the game is frozen.</summary>
    public bool IsShown => shown;

    private void Awake()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        audioSource.ignoreListenerPause = true; // the jingle must play while the game is frozen
    }

    private void Start()
    {
        // Resolved once, never in Update.
        input = FindAnyObjectByType<PlayerInputHandler>();
        pauseMenu = FindAnyObjectByType<PauseMenu>();
    }

    private void OnDisable()
    {
        // Never leak a frozen state (scene change, disabled component, stopping Play mode).
        if (showRoutine != null)
        {
            StopCoroutine(showRoutine);
            showRoutine = null;
        }
        if (shown && !loading) RestoreTime();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (triggered || loading) return;
        if (!other.CompareTag(playerTag) && !other.transform.root.CompareTag(playerTag)) return;
        triggered = true;
        showRoutine = StartCoroutine(ShowAfterDelay());
    }

    private IEnumerator ShowAfterDelay()
    {
        if (showDelay > 0f) yield return new WaitForSeconds(showDelay);
        // If the player paused in the meantime, wait for them to resume (the pause menu owns the time scale).
        while (pauseMenu != null && pauseMenu.IsPaused) yield return null;
        showRoutine = null;
        Show();
    }

    // ------------------------------------------------------------------ show / freeze

    private void Show()
    {
        if (shown) return;
        shown = true;

        if (pauseMenu != null) pauseMenu.enabled = false; // Escape must not open the pause menu over this overlay

        BuildUI();

        HitStop.Cancel(); // restores the pre-hitstop scale so the saved scale is clean
        savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        HitStop.Suspended = true;
        if (input != null) input.SetPaused(true);

        if (completeClip != null) audioSource.PlayOneShot(completeClip, completeVolume);

        overlay.SetActive(true);
        Select(null);
        Select(menuButton.gameObject);
    }

    private void RestoreTime()
    {
        HitStop.Cancel();
        HitStop.Suspended = false;
        Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
        AudioListener.pause = false;
    }

    // ------------------------------------------------------------------ buttons

    private void MainMenu()
    {
        if (loading) return;
        loading = true;
        RestoreTime();
        Time.timeScale = 1f;
        SceneManager.LoadScene(titleScene);
    }

    private void PlayAgain()
    {
        if (loading) return;
        loading = true;
        RestoreTime();
        Time.timeScale = 1f;
        Scene active = SceneManager.GetActiveScene();
        if (active.buildIndex >= 0) SceneManager.LoadScene(active.buildIndex);
        else SceneManager.LoadScene(active.name);
    }

    private static void Select(GameObject go)
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go);
    }

    // ------------------------------------------------------------------ UI construction (mirrors PauseMenu)

    private void BuildUI()
    {
        int layer = LayerMask.NameToLayer("UI");
        uiLayer = layer >= 0 ? layer : 0;

        RectTransform canvasRect = NewRect("LevelEndCanvas", transform,
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasRect.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortingOrder;

        var scaler = canvasRect.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform overlayRect = NewRect("Overlay", canvasRect, typeof(Image));
        Stretch(overlayRect);
        Image overlayImage = overlayRect.GetComponent<Image>();
        overlayImage.color = overlayColor;
        overlayImage.raycastTarget = true; // swallow clicks so nothing behind the overlay is hit
        overlay = overlayRect.gameObject;

        RectTransform title = NewRect("Title", overlayRect, typeof(TextMeshProUGUI));
        Center(title, new Vector2(0f, 200f), new Vector2(1400f, 140f));
        ConfigureLabel(title.GetComponent<TextMeshProUGUI>(), message, titleSize);

        float step = buttonSize.y + buttonGap;
        menuButton = NewButton(overlayRect, "MenuBtn", "Main Menu", new Vector2(0f, 60f), buttonSize);
        againButton = NewButton(overlayRect, "PlayAgainBtn", "Play Again", new Vector2(0f, 60f - step), buttonSize);
        menuButton.onClick.AddListener(MainMenu);
        againButton.onClick.AddListener(PlayAgain);

        overlay.SetActive(false);
    }

    private Button NewButton(RectTransform parent, string name, string text, Vector2 position, Vector2 size)
    {
        RectTransform rect = NewRect(name, parent, typeof(Image), typeof(Button));
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        var image = rect.GetComponent<Image>();
        image.color = Color.white; // tinted by the button's color block
        var button = rect.GetComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = MakeColors();

        RectTransform label = NewRect("Label", rect, typeof(TextMeshProUGUI));
        Stretch(label);
        ConfigureLabel(label.GetComponent<TextMeshProUGUI>(), text, buttonLabelSize);
        return button;
    }

    private ColorBlock MakeColors()
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = buttonNormal;
        colors.highlightedColor = buttonHighlighted;
        colors.selectedColor = buttonHighlighted;
        colors.pressedColor = buttonPressed;
        colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        return colors;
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

    private void OnDrawGizmosSelected()
    {
        if (TryGetComponent(out BoxCollider box))
        {
            Gizmos.color = new Color(0.5f, 0.9f, 1f, 0.8f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
