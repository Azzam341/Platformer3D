using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Single source of player input. Collects keyboard/mouse/gamepad/joystick (via the Input System)
/// and touch controls (via <see cref="MobileInputUI"/>) and exposes one device-agnostic interface.
/// Gameplay scripts read ONLY from this component and never poll devices themselves.
/// Runs early so every gameplay script sees the same values for the current frame.
/// </summary>
[DefaultExecutionOrder(-100)]
public class PlayerInputHandler : MonoBehaviour
{
    public enum MobileControlsMode { Auto, ForceOn, ForceOff }

    [Header("Platform")]
    [Tooltip("Auto: touch controls are shown only on mobile builds (and in the Device Simulator). " +
             "ForceOn / ForceOff override detection for testing.")]
    [SerializeField] private MobileControlsMode mobileControlsMode = MobileControlsMode.Auto;
    [Tooltip("The on-screen touch controls. Can be left empty in PC-only scenes.")]
    [SerializeField] private MobileInputUI mobileInputUI;

    [Header("Mouse / Gamepad Camera")]
    [Tooltip("Degrees of camera rotation per pixel of mouse movement.")]
    [SerializeField, Range(0.01f, 1f)] private float mouseSensitivity = 0.12f;
    [Tooltip("Degrees per second of camera rotation at full gamepad right-stick deflection.")]
    [SerializeField, Range(30f, 500f)] private float gamepadLookSpeed = 180f;

    [Header("Touch Camera")]
    [Tooltip("Degrees of camera rotation for a drag spanning the full screen height. " +
             "Measured relative to screen height so it feels the same at every resolution.")]
    [SerializeField, Range(30f, 720f)] private float touchSensitivity = 240f;

    [Header("Camera (all devices)")]
    [Tooltip("Invert vertical camera input.")]
    [SerializeField] private bool invertY = false;

    [Header("Cursor (PC)")]
    [Tooltip("Lock and hide the cursor when play starts (PC only).")]
    [SerializeField] private bool lockCursorOnStart = true;
    [Tooltip("If the cursor gets unlocked outside the pause menu (e.g. the window lost focus), " +
             "clicking in the game view locks it again.")]
    [SerializeField] private bool relockCursorOnClick = true;

    // ---- Shared, device-agnostic interface ----
    /// <summary>Movement on the XZ plane, magnitude 0..1 (analog on joystick/gamepad).</summary>
    public Vector2 MoveInput { get; private set; }
    /// <summary>Camera rotation for this frame in degrees: x = yaw, y = pitch (positive = look up).</summary>
    public Vector2 CameraInput { get; private set; }
    /// <summary>True only on the frame the jump input went down.</summary>
    public bool JumpPressed { get; private set; }
    /// <summary>True while jump is held on any device.</summary>
    public bool JumpHeld { get; private set; }
    /// <summary>True only on the frame jump was released on every device.</summary>
    public bool JumpReleased { get; private set; }
    /// <summary>True while sprint is held (or toggled on, for touch toggle mode).</summary>
    public bool SprintHeld { get; private set; }
    /// <summary>True only on the frame the attack input went down (mouse, key, gamepad or touch).</summary>
    public bool AttackPressed { get; private set; }
    /// <summary>
    /// True only on the frame a pause input went down (Escape / Android back, gamepad Start, joystick Start).
    /// Read every frame, even while gameplay input is disabled (dead) or paused, so the pause menu can
    /// always open and close. Consumed by <see cref="PauseMenu"/>.
    /// </summary>
    public bool PausePressed { get; private set; }

    public bool MobileControlsActive { get; private set; }

    private InputAction moveAction;
    private InputAction mouseLookAction;
    private InputAction stickLookAction;
    private InputAction jumpAction;
    private InputAction sprintAction;
    private InputAction attackAction;      // keyboard / gamepad
    private InputAction attackMouseAction; // only counts while the cursor is locked (PC)
    private InputAction pauseAction;
    private InputAction relockCursorAction;

    private MobileControlsMode appliedMode;
    private bool appliedModeValid;
    private bool inputEnabled = true;
    private bool paused;
    private int resumedFrame = -1;
    private bool suppressJumpUntilReleased;

    public bool InputEnabled => inputEnabled;
    /// <summary>True while the pause menu has gameplay input gated off (see <see cref="SetPaused"/>).</summary>
    public bool IsPaused => paused;

    /// <summary>
    /// Turns all player input on or off (e.g. on death or in menus). While off, every output is zero,
    /// so movement, jumping and camera rotation stop; the cursor is freed and touch controls hidden.
    /// </summary>
    public void SetInputEnabled(bool enabled)
    {
        if (inputEnabled == enabled) return;
        inputEnabled = enabled;
        if (!enabled)
        {
            ClearOutputs();
            SetCursorLocked(false);
            if (mobileInputUI != null) mobileInputUI.SetVisible(false);
        }
        else
        {
            // Re-applies cursor lock / touch UI for the platform. While paused Update returns before it
            // gets there, so the menu keeps the cursor free; SetPaused(false) applies it on resume.
            appliedModeValid = false;
        }
    }

    /// <summary>
    /// Pause gate, independent of <see cref="SetInputEnabled"/> so neither can clobber the other
    /// (a dead player stays input-disabled after the pause menu closes). While paused every gameplay
    /// output is zero, the cursor is freed, touch controls are hidden and click-to-relock is off.
    /// <see cref="PausePressed"/> keeps updating so the pause toggle still works.
    /// </summary>
    public void SetPaused(bool value)
    {
        if (paused == value) return;
        paused = value;
        if (value)
        {
            ClearOutputs();
            SetCursorLocked(false);
            if (mobileInputUI != null) mobileInputUI.SetVisible(false);
        }
        else
        {
            resumedFrame = Time.frameCount;
            // Jump may still be held from submitting a menu button with it (gamepad A); ignore until released.
            suppressJumpUntilReleased = true;
            // Only restore cursor lock / touch UI if gameplay input is on; a dead player stays unlocked.
            if (inputEnabled) ApplyPlatformMode();
        }
    }

    private void Awake()
    {
        // Explicit bindings rather than the generic <Pointer>/delta "Look" binding: a pointer binding
        // would also react to touches, letting joystick/button fingers rotate the camera.
        moveAction = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
        moveAction.AddBinding("<Gamepad>/leftStick");
        moveAction.AddBinding("<Gamepad>/dpad");
        // Joystick = generic HID / SDL (Linux) devices that are not mapped as a Gamepad. Bindings to
        // controls a given device does not have simply never resolve. Gamepads are not Joysticks.
        moveAction.AddBinding("<Joystick>/stick", processors: "stickDeadzone(min=0.2,max=0.925)");
        moveAction.AddBinding("<Joystick>/hat");

        mouseLookAction = new InputAction("MouseLook", InputActionType.Value, "<Mouse>/delta", expectedControlType: "Vector2");
        stickLookAction = new InputAction("StickLook", InputActionType.Value, "<Gamepad>/rightStick", expectedControlType: "Vector2");
        // SDL joysticks expose the right stick as the rotateX / rotateY axes. Raw Y is negative when pushed
        // up, so "Up" inverts it; each part is clamped to 0..1 and the composite runs in Analog mode (2).
        // The result matches <Gamepad>/rightStick: x = right, y = up.
        stickLookAction.AddCompositeBinding("2DVector(mode=2)")
            .With("Up", "<Joystick>/rotateY", processors: "axisDeadzone(min=0.2),invert,clamp(min=0,max=1)")
            .With("Down", "<Joystick>/rotateY", processors: "axisDeadzone(min=0.2),clamp(min=0,max=1)")
            .With("Left", "<Joystick>/rotateX", processors: "axisDeadzone(min=0.2),invert,clamp(min=0,max=1)")
            .With("Right", "<Joystick>/rotateX", processors: "axisDeadzone(min=0.2),clamp(min=0,max=1)");
        // Generic HID gamepads in "Android / D-input" mode (e.g. GameSir Nova Lite over Bluetooth) put the
        // right stick on the Z (x) and Rz (y) axes. Unity already normalizes them to -1..1 and applies an
        // axis deadzone; raw Rz is negative when pushed up, so "Up" inverts it (same as rotateY above).
        stickLookAction.AddCompositeBinding("2DVector(mode=2)")
            .With("Up", "<Joystick>/rz", processors: "invert,clamp(min=0,max=1)")
            .With("Down", "<Joystick>/rz", processors: "clamp(min=0,max=1)")
            .With("Left", "<Joystick>/z", processors: "invert,clamp(min=0,max=1)")
            .With("Right", "<Joystick>/z", processors: "clamp(min=0,max=1)");

        // Generic HID gamepad button numbers (Android HID convention): trigger = A (1), button2 = B,
        // button4 = X (left face), button5 = Y, button12 = Start, button14 = L3.
        jumpAction = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
        jumpAction.AddBinding("<Gamepad>/buttonSouth");
        jumpAction.AddBinding("<Joystick>/a");
        jumpAction.AddBinding("<Joystick>/trigger");

        sprintAction = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
        sprintAction.AddBinding("<Gamepad>/leftStickPress");
        sprintAction.AddBinding("<Joystick>/thumbLeft");
        sprintAction.AddBinding("<Joystick>/button14");

        attackAction = new InputAction("Attack", InputActionType.Button, "<Keyboard>/j");
        attackAction.AddBinding("<Gamepad>/buttonWest");
        attackAction.AddBinding("<Joystick>/x");
        attackAction.AddBinding("<Joystick>/button4"); // HID gamepad X = left face button
        attackMouseAction = new InputAction("AttackMouse", InputActionType.Button, "<Mouse>/leftButton");

        // Escape also covers the Android back button (it arrives as <Keyboard>/escape).
        pauseAction = new InputAction("Pause", InputActionType.Button, "<Keyboard>/escape");
        pauseAction.AddBinding("<Gamepad>/start");
        pauseAction.AddBinding("<Joystick>/start");
        pauseAction.AddBinding("<Joystick>/button12"); // HID gamepad Start
        relockCursorAction = new InputAction("RelockCursor", InputActionType.Button, "<Mouse>/leftButton");
    }

    private void OnEnable()
    {
        moveAction.Enable();
        mouseLookAction.Enable();
        stickLookAction.Enable();
        jumpAction.Enable();
        sprintAction.Enable();
        attackAction.Enable();
        attackMouseAction.Enable();
        pauseAction.Enable();
        relockCursorAction.Enable();
        appliedModeValid = false;
    }

    private void OnDisable()
    {
        moveAction.Disable();
        mouseLookAction.Disable();
        stickLookAction.Disable();
        jumpAction.Disable();
        sprintAction.Disable();
        attackAction.Disable();
        attackMouseAction.Disable();
        pauseAction.Disable();
        relockCursorAction.Disable();
        ClearOutputs();
        PausePressed = false;
    }

    private void OnDestroy()
    {
        moveAction?.Dispose();
        mouseLookAction?.Dispose();
        stickLookAction?.Dispose();
        jumpAction?.Dispose();
        sprintAction?.Dispose();
        attackAction?.Dispose();
        attackMouseAction?.Dispose();
        pauseAction?.Dispose();
        relockCursorAction?.Dispose();
    }

    private void Start()
    {
        ApplyPlatformMode();
    }

    private void Update()
    {
        // Read before any early return: pause must work while dead (input disabled) and while paused.
        PausePressed = pauseAction.WasPressedThisFrame();

        if (paused || !inputEnabled)
        {
            ClearOutputs();
            return;
        }

        // Lets the mode be switched in the Inspector during Play for testing.
        if (!appliedModeValid || appliedMode != mobileControlsMode)
            ApplyPlatformMode();

        // Read before UpdateCursor: the click that re-locks the cursor must not also attack.
        bool cursorWasLocked = Cursor.lockState == CursorLockMode.Locked;
        UpdateCursor();

        bool useMobile = MobileControlsActive && mobileInputUI != null;

        // ---- Movement ----
        Vector2 move = moveAction.ReadValue<Vector2>();
        if (useMobile)
        {
            Vector2 stick = mobileInputUI.MoveInput;
            if (stick.sqrMagnitude > move.sqrMagnitude) move = stick;
        }
        MoveInput = Vector2.ClampMagnitude(move, 1f);

        // ---- Camera (degrees this frame) ----
        Vector2 cam = stickLookAction.ReadValue<Vector2>() * (gamepadLookSpeed * Time.unscaledDeltaTime);
        if (useMobile)
        {
            float screenHeight = Mathf.Max(1, Screen.height);
            cam += mobileInputUI.ConsumeLookDelta() / screenHeight * touchSensitivity;
        }
        else if (Cursor.lockState == CursorLockMode.Locked)
        {
            // Mouse delta is already per-frame, so it must NOT be scaled by deltaTime.
            cam += mouseLookAction.ReadValue<Vector2>() * mouseSensitivity;
        }
        if (invertY) cam.y = -cam.y;
        CameraInput = cam;

        // ---- Jump (edge flags valid for exactly one frame) ----
        bool pressed = jumpAction.WasPressedThisFrame();
        bool held = jumpAction.IsPressed();
        bool released = jumpAction.WasReleasedThisFrame();
        if (useMobile)
        {
            // Touch events are latched by the button and consumed here, so a tap that starts
            // and ends between two frames still produces a press AND a release.
            MobileButtonFrame touchJump = mobileInputUI.ConsumeJump();
            pressed |= touchJump.Pressed;
            held |= touchJump.Held;
            released |= touchJump.Released;
        }
        // After resuming, a jump held from the menu (gamepad A) must not count until it is let go.
        if (suppressJumpUntilReleased)
        {
            if (jumpAction.IsPressed()) pressed = held = false;
            else suppressJumpUntilReleased = false;
        }
        JumpPressed = pressed;
        JumpHeld = held;
        JumpReleased = released && !held; // only "released" once no device is still holding it

        // ---- Sprint ----
        SprintHeld = sprintAction.IsPressed() || (useMobile && mobileInputUI.SprintHeld);

        // ---- Attack (edge flag valid for exactly one frame) ----
        bool attack = attackAction.WasPressedThisFrame();
        if (!useMobile && cursorWasLocked) attack |= attackMouseAction.WasPressedThisFrame();
        if (useMobile) attack |= mobileInputUI.ConsumeAttack();
        // A click that resumed the game (same frame) must not also swing the sword.
        AttackPressed = attack && Time.frameCount != resumedFrame;
    }

    private void ApplyPlatformMode()
    {
        appliedMode = mobileControlsMode;
        appliedModeValid = true;

        MobileControlsActive = mobileControlsMode switch
        {
            MobileControlsMode.ForceOn => true,
            MobileControlsMode.ForceOff => false,
            // UnityEngine.Device.Application reflects the Device Simulator in the Editor.
            _ => UnityEngine.Device.Application.isMobilePlatform,
        };

        if (mobileInputUI != null)
            mobileInputUI.SetVisible(MobileControlsActive);

        if (MobileControlsActive)
            SetCursorLocked(false);
        else if (lockCursorOnStart)
            SetCursorLocked(true);
    }

    private void UpdateCursor()
    {
        if (MobileControlsActive) return;

        // Escape no longer just unlocks the cursor: it opens the pause menu (see SetPaused).
        if (relockCursorOnClick && Cursor.lockState != CursorLockMode.Locked
            && relockCursorAction.WasPressedThisFrame())
            SetCursorLocked(true);
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) ClearOutputs();
    }

    private void ClearOutputs()
    {
        MoveInput = Vector2.zero;
        CameraInput = Vector2.zero;
        JumpPressed = JumpHeld = JumpReleased = SprintHeld = AttackPressed = false;
    }
}
