using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;

/// <summary>
/// Input report of the GameSir Nova Lite over Bluetooth (HID "Android" mode), as described by the controller itself:
/// report id, four stick axes (0..255, up = 0), D-pad as a hat (0 = up, clockwise; above 7 = released), 16 buttons in
/// the Android order (A B C X Y Z L1 R1 L2 R2 Select Start Mode L3 R3), then the analog triggers. The default states are the
/// controls at rest: the controller may send nothing until something is touched.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 11)]
internal struct GameSirNovaLiteReport : IInputStateTypeInfo
{
    public FourCC format => new FourCC('H', 'I', 'D');

    private const string Axis = "normalize,normalizeMin=0,normalizeMax=1,normalizeZero=0.5";
    private const string LowHalf = Axis + ",clamp=1,clampMin=0,clampMax=0.5,invert";
    private const string HighHalf = Axis + ",clamp=1,clampMin=0.5,clampMax=1,invert=false";

    [FieldOffset(0)] public byte reportId;

    [InputControl(name = "leftStick", layout = "Stick", format = "VC2B")]
    [InputControl(name = "leftStick/x", offset = 0, format = "BYTE", defaultState = 128, parameters = Axis)]
    [InputControl(name = "leftStick/left", offset = 0, format = "BYTE", parameters = LowHalf)]
    [InputControl(name = "leftStick/right", offset = 0, format = "BYTE", parameters = HighHalf)]
    [InputControl(name = "leftStick/y", offset = 1, format = "BYTE", defaultState = 128, parameters = "invert," + Axis)]
    [InputControl(name = "leftStick/up", offset = 1, format = "BYTE", parameters = LowHalf)]
    [InputControl(name = "leftStick/down", offset = 1, format = "BYTE", parameters = HighHalf)]
    [FieldOffset(1)] public byte leftStickX;
    [FieldOffset(2)] public byte leftStickY;

    [InputControl(name = "rightStick", layout = "Stick", format = "VC2B")]
    [InputControl(name = "rightStick/x", offset = 0, format = "BYTE", defaultState = 128, parameters = Axis)]
    [InputControl(name = "rightStick/left", offset = 0, format = "BYTE", parameters = LowHalf)]
    [InputControl(name = "rightStick/right", offset = 0, format = "BYTE", parameters = HighHalf)]
    [InputControl(name = "rightStick/y", offset = 1, format = "BYTE", defaultState = 128, parameters = "invert," + Axis)]
    [InputControl(name = "rightStick/up", offset = 1, format = "BYTE", parameters = LowHalf)]
    [InputControl(name = "rightStick/down", offset = 1, format = "BYTE", parameters = HighHalf)]
    [FieldOffset(3)] public byte rightStickX;
    [FieldOffset(4)] public byte rightStickY;

    [InputControl(name = "dpad", format = "BIT", layout = "Dpad", sizeInBits = 4, defaultState = 8)]
    [InputControl(name = "dpad/up", format = "BIT", layout = "DiscreteButton", parameters = "minValue=7,maxValue=1,nullValue=8,wrapAtValue=7", bit = 0, sizeInBits = 4)]
    [InputControl(name = "dpad/right", format = "BIT", layout = "DiscreteButton", parameters = "minValue=1,maxValue=3", bit = 0, sizeInBits = 4)]
    [InputControl(name = "dpad/down", format = "BIT", layout = "DiscreteButton", parameters = "minValue=3,maxValue=5", bit = 0, sizeInBits = 4)]
    [InputControl(name = "dpad/left", format = "BIT", layout = "DiscreteButton", parameters = "minValue=5,maxValue=7", bit = 0, sizeInBits = 4)]
    [FieldOffset(5)] public byte hat;

    [InputControl(name = "buttonSouth", bit = 0)]
    [InputControl(name = "buttonEast", bit = 1)]
    [InputControl(name = "buttonWest", bit = 3)]
    [InputControl(name = "buttonNorth", bit = 4)]
    [InputControl(name = "leftShoulder", bit = 6)]
    [InputControl(name = "rightShoulder", bit = 7)]
    [FieldOffset(6)] public byte buttons1;

    // Bits 0 and 1 are L2 / R2 as plain buttons; the analog values below already cover them.
    [InputControl(name = "select", bit = 2)]
    [InputControl(name = "start", bit = 3)]
    [InputControl(name = "leftStickPress", bit = 5)]
    [InputControl(name = "rightStickPress", bit = 6)]
    [FieldOffset(7)] public byte buttons2;

    [InputControl(name = "rightTrigger", format = "BYTE")]
    [FieldOffset(8)] public byte rightTrigger; // "accelerator"
    [InputControl(name = "leftTrigger", format = "BYTE")]
    [FieldOffset(9)] public byte leftTrigger;  // "brake"
}

/// <summary>
/// Controller profile: makes the GameSir Nova Lite a full <see cref="Gamepad"/> over Bluetooth. Without it Unity only sees a
/// generic Joystick with numbered buttons, so nothing bound to a gamepad reaches it. Over USB, the wireless dongle and on
/// Android it is already a gamepad and this is not used. No rumble: the controller accepts none over Bluetooth.
/// </summary>
[InputControlLayout(stateType = typeof(GameSirNovaLiteReport), displayName = "GameSir Nova Lite")]
#if UNITY_EDITOR
[UnityEditor.InitializeOnLoad]
#endif
public class GameSirNovaLiteHID : Gamepad
{
#if UNITY_EDITOR
    static GameSirNovaLiteHID() => Register();
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        // The controller shows up as two HID devices with the same ids: the gamepad and a panel of media keys. The usage
        // picks the gamepad; the report size makes this match more specific than Unity's generated Joystick layout.
        InputSystem.RegisterLayout<GameSirNovaLiteHID>(matches: new InputDeviceMatcher()
            .WithInterface("HID")
            .WithCapability("vendorId", 0x3537)
            .WithCapability("productId", 0x1041)
            .WithCapability("usagePage", 1).WithCapability("usage", 5) // gamepad
            .WithCapability("inputReportSize", 11));
    }
}
