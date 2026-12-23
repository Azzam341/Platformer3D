using UnityEngine;

/// <summary>
/// Owns the on-screen touch interface: visibility, safe-area fitting and sprint mode.
/// It exposes raw touch-control state to <see cref="PlayerInputHandler"/>, which is the only
/// consumer. It contains no gameplay logic.
/// </summary>
public class MobileInputUI : MonoBehaviour
{
    public enum SprintMode { Hold, Toggle }

    [Header("Controls")]
    [SerializeField] private VirtualJoystick joystick;
    [SerializeField] private TouchLookArea lookArea;
    [SerializeField] private MobileButton jumpButton;
    [SerializeField] private MobileButton sprintButton;
    [SerializeField] private MobileButton attackButton;
    [Tooltip("Opens the pause menu. Hidden together with the other touch controls while a menu is open.")]
    [SerializeField] private MobileButton pauseButton;
    [Tooltip("Optional: switches between Punch and Gun mode (PlayerWeaponMode).")]
    [SerializeField] private MobileButton weaponButton;

    [Header("Motorcycle (hold buttons; only in the chase)")]
    [SerializeField] private MobileButton boostButton;
    [SerializeField] private MobileButton brakeButton;
    [SerializeField] private MobileButton wheelieButton;

    public bool BoostHeld => boostButton != null && boostButton.IsHeld;
    public bool BrakeHeld => brakeButton != null && brakeButton.IsHeld;
    public bool WheelieHeld => wheelieButton != null && wheelieButton.IsHeld;

    [Header("Sprint")]
    [Tooltip("Hold: sprint while the button is held. Toggle: tap to switch sprint on/off " +
             "(useful when the same thumb also drives the joystick). Replaced at runtime by the player's " +
             "setting (Settings > Controls > Sprint > Touch), which defaults to Toggle.")]
    [SerializeField] private SprintMode sprintMode = SprintMode.Toggle;

    /// <summary>Player setting (Settings > Controls > Sprint > Touch): hold the button, or tap to toggle.</summary>
    public SprintMode Sprint
    {
        get => sprintMode;
        set { if (sprintMode == value) return; sprintMode = value; SetSprintToggle(false); }
    }
    [Tooltip("Toggle mode only: sprint switches off automatically when the joystick is released.")]
    [SerializeField] private bool cancelToggleWhenIdle = true;

    [Header("Layout")]
    [Tooltip("Container that is resized to Screen.safeArea so controls avoid notches and rounded corners.")]
    [SerializeField] private RectTransform safeAreaRoot;
    [SerializeField] private bool fitToSafeArea = true;

    private bool sprintToggled;
    private Rect lastSafeArea;
    private Vector2Int lastScreenSize;

    public Vector2 MoveInput => joystick != null ? joystick.Value : Vector2.zero;

    public bool SprintHeld =>
        sprintMode == SprintMode.Hold ? sprintButton != null && sprintButton.IsHeld : sprintToggled;

    public Vector2 ConsumeLookDelta() => lookArea != null ? lookArea.ConsumeDelta() : Vector2.zero;

    public MobileButtonFrame ConsumeJump() => jumpButton != null ? jumpButton.Consume() : default;

    /// <summary>True once per tap of the attack button.</summary>
    public bool ConsumeAttack() => attackButton != null && attackButton.Consume().Pressed;

    /// <summary>True while the attack button is held (continuous fire in Gun mode).</summary>
    public bool AttackHeld => attackButton != null && attackButton.IsHeld;

    /// <summary>True once per tap of the combat-mode button.</summary>
    public bool ConsumeWeaponSwitch() => weaponButton != null && weaponButton.Consume().Pressed;

    /// <summary>True once per tap of the pause button.</summary>
    public bool ConsumePause() => pauseButton != null && pauseButton.Consume().Pressed;

    public void SetVisible(bool visible)
    {
        // Deactivating the hierarchy also stops raycasts and fires OnDisable on every control,
        // which releases any pointer they were tracking.
        if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
    }

    private void OnEnable()
    {
        if (sprintButton != null) sprintButton.Pressed += OnSprintPressed;
        ApplySafeArea(force: true);
    }

    private void OnDisable()
    {
        if (sprintButton != null) sprintButton.Pressed -= OnSprintPressed;
        SetSprintToggle(false);
    }

    private void OnSprintPressed()
    {
        if (sprintMode == SprintMode.Toggle) SetSprintToggle(!sprintToggled);
    }

    private void SetSprintToggle(bool on)
    {
        sprintToggled = on;
        if (sprintButton != null) sprintButton.SetHighlighted(on && sprintMode == SprintMode.Toggle);
    }

    private void Update()
    {
        ApplySafeArea(force: false);

        if (sprintMode == SprintMode.Toggle && sprintToggled && cancelToggleWhenIdle
            && joystick != null && !joystick.IsHeld)
            SetSprintToggle(false);
    }

    private void OnApplicationPause(bool paused)
    {
        // App backgrounded mid-touch: drop toggles; controls release themselves via pointer checks.
        if (paused) SetSprintToggle(false);
    }

    private void ApplySafeArea(bool force)
    {
        if (!fitToSafeArea || safeAreaRoot == null) return;

        Rect safe = Screen.safeArea;
        var screenSize = new Vector2Int(Screen.width, Screen.height);
        if (!force && safe == lastSafeArea && screenSize == lastScreenSize) return;
        if (screenSize.x <= 0 || screenSize.y <= 0) return;

        lastSafeArea = safe;
        lastScreenSize = screenSize;

        Vector2 min = safe.position;
        Vector2 max = safe.position + safe.size;
        min.x /= screenSize.x; min.y /= screenSize.y;
        max.x /= screenSize.x; max.y /= screenSize.y;

        safeAreaRoot.anchorMin = min;
        safeAreaRoot.anchorMax = max;
        safeAreaRoot.offsetMin = safeAreaRoot.offsetMax = Vector2.zero;
    }
}
