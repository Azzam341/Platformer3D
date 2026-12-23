using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Single source of player input. Collects keyboard/mouse/gamepad/joystick (via the Input System)
/// and touch controls (via <see cref="MobileInputUI"/>) and exposes one device-agnostic interface.
/// Gameplay scripts read ONLY from this component and never poll devices themselves.
/// Runs early so every gameplay script sees the same values for the current frame.
///
/// Two independent gates switch gameplay input off: <see cref="SetInputEnabled"/> (death) and
/// <see cref="SetPaused"/> (any menu). <see cref="PausePressed"/> and <see cref="MenuBackPressed"/>
/// are read every frame regardless, so menus can always be opened and closed.
/// </summary>
[DefaultExecutionOrder(-100)]
public class PlayerInputHandler : MonoBehaviour
{
    public enum MobileControlsMode { Auto, ForceOn, ForceOff }
    /// <summary>Which kind of device the player used last (for on-screen prompts).</summary>
    public enum InputScheme { KeyboardMouse, Gamepad, Touch }

    [Header("Platform")]
    [Tooltip("Auto: touch controls are shown only on mobile builds (and in the Device Simulator). " +
             "ForceOn / ForceOff override detection for testing.")]
    [SerializeField] private MobileControlsMode mobileControlsMode = MobileControlsMode.Auto;

    // Player settings (Settings > Controls), applied by SettingsApplier on top of the values set in the scene.
    /// <summary>Multiplies the mouse look sensitivity.</summary>
    public float MouseLookScale { get; set; } = 1f;
    /// <summary>Multiplies the gamepad / joystick look speed.</summary>
    public float GamepadLookScale { get; set; } = 1f;
    /// <summary>Multiplies the touch look sensitivity.</summary>
    public float TouchLookScale { get; set; } = 1f;
    /// <summary>Flips the vertical camera input (on top of the scene's own Invert Y).</summary>
    public bool InvertYSetting { get; set; }
    /// <summary>On-screen touch controls: Auto (touch devices), always on, or always off.</summary>
    public MobileControlsMode ControlsMode { get => mobileControlsMode; set => mobileControlsMode = value; }
    /// <summary>Keyboard sprint (Left Shift): false = hold to sprint, true = press to switch sprint on and off.</summary>
    public bool KeyboardSprintToggle { get => keyboardSprintToggle; set => SetSprintMode(ref keyboardSprintToggle, value); }
    /// <summary>Controller sprint (left stick click): false = hold to sprint, true = click to switch sprint on and off.</summary>
    public bool ControllerSprintToggle { get => controllerSprintToggle; set => SetSprintMode(ref controllerSprintToggle, value); }
    // Touch sprint (hold / toggle) lives in MobileInputUI, which also lights the button while toggled on.
    private bool keyboardSprintToggle;
    private bool controllerSprintToggle = true;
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

    [Header("Sprint (keyboard / controller)")]
    [Tooltip("Toggle mode: sprint switches off once the player has stopped moving for this long (seconds). " +
             "The short grace keeps it on while the stick passes through the centre when changing direction.")]
    [SerializeField, Range(0f, 1f)] private float sprintToggleStopDelay = 0.25f;

    [Header("Cursor (PC)")]
    [Tooltip("Lock and hide the cursor when play starts (PC only).")]
    [SerializeField] private bool lockCursorOnStart = true;
    [Tooltip("If the cursor gets unlocked outside a menu (Escape in a scene without a pause menu, or the " +
             "window lost focus), clicking in the game view locks it again.")]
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
    /// <summary>True while sprint is wanted: the sprint input is held (hold mode) or switched on (toggle mode).</summary>
    public bool SprintHeld { get; private set; }
    /// <summary>True only on the frame the attack input went down (mouse, key, gamepad or touch).</summary>
    public bool AttackPressed { get; private set; }
    /// <summary>True while the attack input is held (used for continuous fire in Gun mode).</summary>
    public bool AttackHeld { get; private set; }
    /// <summary>
    /// True only on the frame the combat-mode switch went down: right mouse button (while the cursor is locked),
    /// gamepad Y (North) or the touch MODE button.
    /// </summary>
    public bool SwitchModePressed { get; private set; }
    /// <summary>True only on the frame the camera should go back behind the player (right stick click).</summary>
    public bool RecenterCameraPressed { get; private set; }
    // ---- Motorcycle (always hold, never toggle; on foot nothing reads them) ----
    /// <summary>Boost held: Left / Right Shift, gamepad LB (or left stick click), the touch BOOST button.</summary>
    public bool BoostHeld { get; private set; }
    /// <summary>Brake held: Left / Right Ctrl, gamepad LT or B, the touch BRAKE button.</summary>
    public bool BrakeHeld { get; private set; }
    /// <summary>Wheelie held: S / Down, the left stick (or D-pad) pulled back, the touch WHEELIE button.</summary>
    public bool WheelieHeld { get; private set; }
    /// <summary>Steering -1..1 on its own axis: holding back for a wheelie never weakens it.</summary>
    public float SteerInput { get; private set; }

    /// <summary>
    /// True only on the frame a pause input went down: Escape (also the Android back button), gamepad Start,
    /// joystick Start or the touch pause button. Read every frame, even while dead or paused.
    /// </summary>
    public bool PausePressed { get; private set; }
    /// <summary>
    /// True only on the frame a menu "back" input went down: gamepad B (East) or joystick B.
    /// Escape is reported through <see cref="PausePressed"/>; menus treat both as "back". Read every frame.
    /// </summary>
    public bool MenuBackPressed { get; private set; }

    public bool MobileControlsActive { get; private set; }
    /// <summary>Device family that produced the most recent gameplay input. Starts as Touch on mobile, else KeyboardMouse.</summary>
    public InputScheme ActiveScheme { get; private set; }
    /// <summary>Raised when <see cref="ActiveScheme"/> changes.</summary>
    public event System.Action<InputScheme> SchemeChanged;

    private InputAction moveAction;
    private InputAction mouseLookAction;
    private InputAction stickLookAction;
    private InputAction jumpAction;
    private InputAction sprintKeyAction;   // keyboard
    private InputAction sprintPadAction;   // gamepad / joystick
    private InputAction attackAction;      // keyboard / gamepad / joystick
    private InputAction attackMouseAction; // only counts while the cursor is locked (PC)
    private InputAction switchModeAction;      // gamepad
    private InputAction switchModeMouseAction; // only counts while the cursor is locked (PC)
    private InputAction recenterCameraAction; // gamepad / joystick
    private InputAction boostAction, brakeAction, wheelieKeyAction, steerKeyAction;
    private InputAction pauseAction;
    private InputAction menuBackAction;
    private InputAction relockCursorAction;

    private MobileControlsMode appliedMode;
    private bool appliedModeValid;
    private bool inputEnabled = true;
    private bool paused;
    private bool suppressJumpUntilReleased;
    private bool stickWheelie;
    private bool sprintToggledOn;      // keyboard / controller toggle mode
    private bool sprintToggleMoved;    // moved since it was switched on (so standing still to switch it on is fine)
    private float sprintToggleStillTime;

    public bool InputEnabled => inputEnabled;
    /// <summary>True while a menu has gameplay input gated off (see <see cref="SetPaused"/>).</summary>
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
            // Re-applies cursor lock / touch UI for the platform on the next Update. While paused,
            // Update returns before that, so a menu keeps the cursor free until SetPaused(false).
            appliedModeValid = false;
        }
    }

    /// <summary>
    /// Menu gate (pause, Game Over, results), independent of <see cref="SetInputEnabled"/> so neither can
    /// undo the other: a dead player stays input-disabled after a menu closes. While paused every gameplay
    /// output is zero, the cursor is free and the touch controls are hidden.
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
            // A menu button submitted with the jump button (gamepad A) may still be held: ignore it until released.
            suppressJumpUntilReleased = true;
            // Restore cursor lock / touch controls only if gameplay input is on (a dead player stays unlocked).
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
        // Joystick = the few generic HID / SDL devices left that neither Unity nor HidGamepadProfiles turns into a
        // Gamepad. Bindings to controls a device lacks never resolve.
        moveAction.AddBinding("<Joystick>/stick", processors: "stickDeadzone(min=0.2,max=0.925)");
        moveAction.AddBinding("<Joystick>/hat");

        mouseLookAction = new InputAction("MouseLook", InputActionType.Value, "<Mouse>/delta", expectedControlType: "Vector2");
        stickLookAction = new InputAction("StickLook", InputActionType.Value, "<Gamepad>/rightStick", expectedControlType: "Vector2");
        // SDL joysticks put the right stick on rotateX / rotateY; raw Y is negative when pushed up, so "Up"
        // inverts it. Each part is clamped to 0..1 and the composite runs in Analog mode (2), matching
        // <Gamepad>/rightStick (x = right, y = up).
        stickLookAction.AddCompositeBinding("2DVector(mode=2)")
            .With("Up", "<Joystick>/rotateY", processors: "axisDeadzone(min=0.2),invert,clamp(min=0,max=1)")
            .With("Down", "<Joystick>/rotateY", processors: "axisDeadzone(min=0.2),clamp(min=0,max=1)")
            .With("Left", "<Joystick>/rotateX", processors: "axisDeadzone(min=0.2),invert,clamp(min=0,max=1)")
            .With("Right", "<Joystick>/rotateX", processors: "axisDeadzone(min=0.2),clamp(min=0,max=1)");
        // HID gamepads in "Android / D-input" mode put the right stick on Z (x) and Rz (y); raw Rz is
        // negative when pushed up.
        stickLookAction.AddCompositeBinding("2DVector(mode=2)")
            .With("Up", "<Joystick>/rz", processors: "invert,clamp(min=0,max=1)")
            .With("Down", "<Joystick>/rz", processors: "clamp(min=0,max=1)")
            .With("Left", "<Joystick>/z", processors: "invert,clamp(min=0,max=1)")
            .With("Right", "<Joystick>/z", processors: "clamp(min=0,max=1)");

        // HID gamepad buttons (Android HID convention): trigger = A, button2 = B, button4 = X (left face),
        // button5 = Y, button9 = L2, button10 = R2, button12 = Start, button14 = L3, button15 = R3.
        jumpAction = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
        jumpAction.AddBinding("<Gamepad>/buttonSouth");
        jumpAction.AddBinding("<Joystick>/trigger");

        // Separate actions so keyboard and controller can each be hold or toggle.
        sprintKeyAction = new InputAction("SprintKey", InputActionType.Button, "<Keyboard>/leftShift");
        sprintPadAction = new InputAction("SprintPad", InputActionType.Button, "<Gamepad>/leftStickPress");
        sprintPadAction.AddBinding("<Gamepad>/leftTrigger");
        sprintPadAction.AddBinding("<Joystick>/button14");
        sprintPadAction.AddBinding("<Joystick>/button9");

        attackAction = new InputAction("Attack", InputActionType.Button, "<Keyboard>/j");
        attackAction.AddBinding("<Gamepad>/buttonWest");
        attackAction.AddBinding("<Gamepad>/rightTrigger");
        attackAction.AddBinding("<Gamepad>/rightShoulder");
        attackAction.AddBinding("<Joystick>/button4");
        attackAction.AddBinding("<Joystick>/button10");
        attackMouseAction = new InputAction("AttackMouse", InputActionType.Button, "<Mouse>/leftButton");
        switchModeAction = new InputAction("SwitchMode", InputActionType.Button, "<Gamepad>/buttonNorth");
        switchModeAction.AddBinding("<Gamepad>/leftShoulder");
        switchModeAction.AddBinding("<Joystick>/button5");
        recenterCameraAction = new InputAction("RecenterCamera", InputActionType.Button, "<Gamepad>/rightStickPress");
        recenterCameraAction.AddBinding("<Joystick>/button15");
        switchModeMouseAction = new InputAction("SwitchModeMouse", InputActionType.Button, "<Mouse>/rightButton");

        boostAction = new InputAction("Boost", InputActionType.Button, "<Keyboard>/leftShift");
        boostAction.AddBinding("<Keyboard>/rightShift");
        boostAction.AddBinding("<Gamepad>/leftShoulder");
        boostAction.AddBinding("<Gamepad>/leftStickPress");
        boostAction.AddBinding("<Joystick>/button7");
        brakeAction = new InputAction("Brake", InputActionType.Button, "<Keyboard>/leftCtrl");
        brakeAction.AddBinding("<Keyboard>/rightCtrl");
        brakeAction.AddBinding("<Gamepad>/leftTrigger");
        brakeAction.AddBinding("<Gamepad>/buttonEast");
        brakeAction.AddBinding("<Joystick>/button9");
        brakeAction.AddBinding("<Joystick>/button2");
        wheelieKeyAction = new InputAction("WheelieKey", InputActionType.Button, "<Keyboard>/s");
        wheelieKeyAction.AddBinding("<Keyboard>/downArrow");
        steerKeyAction = new InputAction("SteerKey", InputActionType.Value, expectedControlType: "Axis");
        steerKeyAction.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
        steerKeyAction.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");

        // Escape also covers the Android back button (it arrives as <Keyboard>/escape).
        pauseAction = new InputAction("Pause", InputActionType.Button, "<Keyboard>/escape");
        pauseAction.AddBinding("<Gamepad>/start");
        pauseAction.AddBinding("<Gamepad>/select");
        pauseAction.AddBinding("<Joystick>/button12");
        menuBackAction = new InputAction("MenuBack", InputActionType.Button, "<Gamepad>/buttonEast");
        menuBackAction.AddBinding("<Joystick>/button2");
        relockCursorAction = new InputAction("RelockCursor", InputActionType.Button, "<Mouse>/leftButton");
    }

    /// <summary>A controller connected to a phone switches the on-screen prompts to its buttons straight away (and back).</summary>
    private void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (!MobileControlsActive || !(device is Gamepad)) return;
        bool connected = change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected;
        bool gone = change == InputDeviceChange.Removed || change == InputDeviceChange.Disconnected;
        InputScheme scheme = connected ? InputScheme.Gamepad : gone && ActiveScheme == InputScheme.Gamepad ? InputScheme.Touch : ActiveScheme;
        if (scheme == ActiveScheme) return;
        ActiveScheme = scheme;
        SchemeChanged?.Invoke(scheme);
    }

    private void OnEnable()
    {
        InputSystem.onDeviceChange += OnDeviceChange;
        moveAction.Enable();
        mouseLookAction.Enable();
        stickLookAction.Enable();
        jumpAction.Enable();
        sprintKeyAction.Enable();
        sprintPadAction.Enable();
        attackAction.Enable();
        attackMouseAction.Enable();
        switchModeAction.Enable();
        switchModeMouseAction.Enable();
        recenterCameraAction.Enable();
        boostAction.Enable();
        brakeAction.Enable();
        wheelieKeyAction.Enable();
        steerKeyAction.Enable();
        pauseAction.Enable();
        menuBackAction.Enable();
        relockCursorAction.Enable();
        appliedModeValid = false;
    }

    private void OnDisable()
    {
        InputSystem.onDeviceChange -= OnDeviceChange;
        moveAction.Disable();
        mouseLookAction.Disable();
        stickLookAction.Disable();
        jumpAction.Disable();
        sprintKeyAction.Disable();
        sprintPadAction.Disable();
        attackAction.Disable();
        attackMouseAction.Disable();
        switchModeAction.Disable();
        switchModeMouseAction.Disable();
        recenterCameraAction.Disable();
        boostAction.Disable();
        brakeAction.Disable();
        wheelieKeyAction.Disable();
        steerKeyAction.Disable();
        pauseAction.Disable();
        menuBackAction.Disable();
        relockCursorAction.Disable();
        ClearOutputs();
        PausePressed = MenuBackPressed = false;
    }

    private void OnDestroy()
    {
        moveAction?.Dispose();
        mouseLookAction?.Dispose();
        stickLookAction?.Dispose();
        jumpAction?.Dispose();
        sprintKeyAction?.Dispose();
        sprintPadAction?.Dispose();
        attackAction?.Dispose();
        attackMouseAction?.Dispose();
        switchModeAction?.Dispose();
        switchModeMouseAction?.Dispose();
        recenterCameraAction?.Dispose();
        boostAction?.Dispose();
        brakeAction?.Dispose();
        wheelieKeyAction?.Dispose();
        steerKeyAction?.Dispose();
        pauseAction?.Dispose();
        menuBackAction?.Dispose();
        relockCursorAction?.Dispose();
    }

    private void Start()
    {
        ApplyPlatformMode();
    }

    private void Update()
    {
        // Menu inputs are read before any early return: they must work while dead and while paused.
        bool pause = pauseAction.WasPressedThisFrame();
        if (MobileControlsActive && mobileInputUI != null) pause |= mobileInputUI.ConsumePause();
        PausePressed = pause;
        MenuBackPressed = menuBackAction.WasPressedThisFrame();
        // A pause press always frees the PC cursor. In a scene with a pause menu the menu opens on the same
        // press; in a scene without one this keeps the old "Escape unlocks the cursor" behaviour.
        if (PausePressed && !MobileControlsActive) SetCursorLocked(false);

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
        Vector2 cam = stickLookAction.ReadValue<Vector2>() * (gamepadLookSpeed * GamepadLookScale * Time.unscaledDeltaTime);
        if (useMobile)
        {
            float screenHeight = Mathf.Max(1, Screen.height);
            cam += mobileInputUI.ConsumeLookDelta() / screenHeight * touchSensitivity * TouchLookScale;
        }
        else if (Cursor.lockState == CursorLockMode.Locked)
        {
            // Mouse delta is already per-frame, so it must NOT be scaled by deltaTime.
            cam += mouseLookAction.ReadValue<Vector2>() * mouseSensitivity * MouseLookScale;
        }
        if (invertY != InvertYSetting) cam.y = -cam.y;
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
        // After a menu closes, a jump button still held from submitting the menu (gamepad A) does nothing
        // until it is released, so resuming never makes the player jump.
        if (suppressJumpUntilReleased)
        {
            if (held) pressed = held = released = false;
            else suppressJumpUntilReleased = false;
        }
        JumpPressed = pressed;
        JumpHeld = held;
        JumpReleased = released && !held; // only "released" once no device is still holding it

        // ---- Sprint: hold, or press to switch on and off (per device family; touch handled by MobileInputUI) ----
        if ((keyboardSprintToggle && sprintKeyAction.WasPressedThisFrame())
            || (controllerSprintToggle && sprintPadAction.WasPressedThisFrame()))
        {
            sprintToggledOn = !sprintToggledOn;
            sprintToggleMoved = false;
            sprintToggleStillTime = 0f;
        }
        if (sprintToggledOn)
        {
            // Toggled sprint ends when the player stops: after moving, a short stop switches it off.
            if (MoveInput.sqrMagnitude > 0.01f) { sprintToggleMoved = true; sprintToggleStillTime = 0f; }
            else if (sprintToggleMoved && (sprintToggleStillTime += Time.deltaTime) >= sprintToggleStopDelay)
                sprintToggledOn = false;
        }
        SprintHeld = sprintToggledOn
                     || (!keyboardSprintToggle && sprintKeyAction.IsPressed())
                     || (!controllerSprintToggle && sprintPadAction.IsPressed())
                     || (useMobile && mobileInputUI.SprintHeld);

        // ---- Attack (edge flag valid for exactly one frame) ----
        bool attack = attackAction.WasPressedThisFrame();
        if (!useMobile && cursorWasLocked) attack |= attackMouseAction.WasPressedThisFrame();
        if (useMobile) attack |= mobileInputUI.ConsumeAttack();
        AttackPressed = attack;
        bool attackHeld = attackAction.IsPressed();
        if (!useMobile && cursorWasLocked) attackHeld |= attackMouseAction.IsPressed();
        if (useMobile) attackHeld |= mobileInputUI.AttackHeld;
        AttackHeld = attackHeld || attack;

        // ---- Combat mode switch (edge flag valid for exactly one frame) ----
        bool switchMode = switchModeAction.WasPressedThisFrame();
        if (!useMobile && cursorWasLocked) switchMode |= switchModeMouseAction.WasPressedThisFrame();
        if (useMobile) switchMode |= mobileInputUI.ConsumeWeaponSwitch();
        SwitchModePressed = switchMode;
        RecenterCameraPressed = recenterCameraAction.WasPressedThisFrame();

        // ---- Motorcycle ----
        BoostHeld = boostAction.IsPressed() || (useMobile && mobileInputUI.BoostHeld);
        BrakeHeld = brakeAction.IsPressed() || (useMobile && mobileInputUI.BrakeHeld);
        // A stick counts as pulled back only when it clearly is: steering hard with a drooping thumb is no wheelie.
        float back = -move.y;
        stickWheelie = stickWheelie ? back > 0.4f : back > 0.6f && back > Mathf.Abs(move.x) * 1.1f;
        if (useMobile && mobileInputUI.MoveInput.sqrMagnitude > 0.01f) stickWheelie = false; // touch has its own button
        WheelieHeld = wheelieKeyAction.IsPressed() || stickWheelie || (useMobile && mobileInputUI.WheelieHeld);
        float steerKeys = steerKeyAction.ReadValue<float>();
        SteerInput = Mathf.Abs(steerKeys) > Mathf.Abs(MoveInput.x) ? steerKeys : MoveInput.x;

        UpdateScheme(useMobile, move, cursorWasLocked);
    }

    /// <summary>Works out which device family is in use from the controls that are actuated this frame.</summary>
    private void UpdateScheme(bool useMobile, Vector2 rawMove, bool cursorLocked)
    {
        InputScheme scheme = ActiveScheme;
        InputControl control = moveAction.activeControl ?? jumpAction.activeControl ?? attackAction.activeControl
                               ?? sprintKeyAction.activeControl ?? sprintPadAction.activeControl
                               ?? stickLookAction.activeControl ?? switchModeAction.activeControl
                               ?? boostAction.activeControl ?? brakeAction.activeControl;
        if (control != null)
            scheme = control.device is Gamepad || control.device is Joystick ? InputScheme.Gamepad : InputScheme.KeyboardMouse;
        else if (!useMobile && cursorLocked && mouseLookAction.ReadValue<Vector2>().sqrMagnitude > 0.01f)
            scheme = InputScheme.KeyboardMouse;
        else if (useMobile && (mobileInputUI.MoveInput.sqrMagnitude > 0.01f || JumpHeld || AttackPressed || SprintHeld
                               || mobileInputUI.BoostHeld || mobileInputUI.BrakeHeld || mobileInputUI.WheelieHeld))
            scheme = InputScheme.Touch;

        if (scheme == ActiveScheme) return;
        ActiveScheme = scheme;
        SchemeChanged?.Invoke(scheme);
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
        if (MobileControlsActive && ActiveScheme == InputScheme.KeyboardMouse)
        {
            // Phones start with touch prompts, or controller prompts if one is already connected.
            ActiveScheme = Gamepad.current != null ? InputScheme.Gamepad : InputScheme.Touch;
            SchemeChanged?.Invoke(ActiveScheme);
        }

        if (MobileControlsActive)
            SetCursorLocked(false);
        else if (lockCursorOnStart)
            SetCursorLocked(true);
    }

    private void UpdateCursor()
    {
        if (MobileControlsActive || PausePressed) return;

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
        JumpPressed = JumpHeld = JumpReleased = SprintHeld = AttackPressed = AttackHeld = SwitchModePressed = RecenterCameraPressed = false;
        BoostHeld = BrakeHeld = WheelieHeld = stickWheelie = false;
        SteerInput = 0f;
        // A toggled sprint ends with death, menus and focus loss, like the touch toggle.
        sprintToggledOn = sprintToggleMoved = false;
        sprintToggleStillTime = 0f;
    }

    /// <summary>Changing a sprint mode drops any toggled sprint, so a switch to Hold never leaves sprint stuck on.</summary>
    private void SetSprintMode(ref bool field, bool toggle)
    {
        if (field == toggle) return;
        field = toggle;
        sprintToggledOn = sprintToggleMoved = false;
        sprintToggleStillTime = 0f;
    }
}
