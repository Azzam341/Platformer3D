#if UNITY_EDITOR || UNITY_STANDALONE
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.Layouts;

/// <summary>
/// Turns controllers Unity only knows as a generic HID Joystick into a full <see cref="Gamepad"/>, so every gamepad binding,
/// menu and prompt works with them. Xbox (XInput), PlayStation and Switch Pro controllers already have a Unity layout and are
/// left alone; on Android the system does this itself.
///
/// The positions of sticks and buttons come from the controller's own HID description. Which button is which comes from
/// Resources/Input/ControllerMappings (SDL's community database); a gamepad that is not in it gets the Android button order
/// if it looks like an Android controller, otherwise the most common PC order.
/// </summary>
#if UNITY_EDITOR
[UnityEditor.InitializeOnLoad]
#endif
public static class HidGamepadProfiles
{
    private const string AndroidOrder = "a:b0,b:b1,x:b3,y:b4,leftshoulder:b6,rightshoulder:b7,lefttrigger:b8,righttrigger:b9,back:b10,start:b11,leftstick:b13,rightstick:b14";
    private const string CommonOrder = "a:b1,b:b2,x:b0,y:b3,leftshoulder:b4,rightshoulder:b5,lefttrigger:b6,righttrigger:b7,back:b8,start:b9,leftstick:b10,rightstick:b11";
    private const int Accelerator = 0xC4, Brake = 0xC5; // simulation controls page: the analog triggers of Android controllers

    private static readonly (string sdl, string control)[] Buttons =
    {
        ("a", "buttonSouth"), ("b", "buttonEast"), ("x", "buttonWest"), ("y", "buttonNorth"),
        ("leftshoulder", "leftShoulder"), ("rightshoulder", "rightShoulder"), ("back", "select"), ("start", "start"),
        ("leftstick", "leftStickPress"), ("rightstick", "rightStickPress"),
    };

    private static readonly HashSet<string> Registered = new HashSet<string>();
    private static readonly List<InputDevice> Pending = new List<InputDevice>();

#if UNITY_EDITOR
    static HidGamepadProfiles() => Install();
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        InputSystem.onDeviceChange -= OnDeviceChange;
        InputSystem.onDeviceChange += OnDeviceChange;
        InputSystem.onAfterUpdate -= ProcessPending;
        InputSystem.onAfterUpdate += ProcessPending;
        foreach (var device in InputSystem.devices) OnDeviceChange(device, InputDeviceChange.Added);
    }

    private static void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (change == InputDeviceChange.Added && device is Joystick && device.description.interfaceName == "HID") Pending.Add(device);
    }

    // Not inside the device callback: registering a layout replaces the device.
    private static void ProcessPending()
    {
        if (Pending.Count == 0) return;
        var devices = Pending.ToArray();
        Pending.Clear();
        foreach (var device in devices)
            if (device.added) Upgrade(device);
    }

    private static void Upgrade(InputDevice device)
    {
        var hid = HID.HIDDeviceDescriptor.FromJson(device.description.capabilities);
        string name = $"HidGamepad_{hid.vendorId:X4}_{hid.productId:X4}";
        if (hid.elements == null || Registered.Contains(name)) return;
        string json = BuildLayout(hid, name, FindMapping(hid.vendorId, hid.productId));
        if (json == null) return;
        Registered.Add(name);
        // More specific than the layout Unity generated for the same device, so this one wins.
        InputSystem.RegisterLayout(json, name, new InputDeviceMatcher().WithInterface("HID")
            .WithCapability("vendorId", hid.vendorId).WithCapability("productId", hid.productId)
            .WithCapability("usagePage", (int)hid.usagePage).WithCapability("usage", hid.usage)
            .WithCapability("inputReportSize", hid.inputReportSize));
    }

    /// <summary>The database entry of a controller ("a:b1,b:b0,..."), or null.</summary>
    public static string FindMapping(int vendorId, int productId)
    {
        var asset = Resources.Load<TextAsset>("Input/ControllerMappings");
        if (asset == null) return null;
        string text = asset.text, key = $"\n{vendorId:x4}{productId:x4}=";
        int at = text.IndexOf(key, System.StringComparison.Ordinal);
        if (at < 0) return null;
        at += key.Length;
        int end = text.IndexOf('\n', at);
        return (end < 0 ? text.Substring(at) : text.Substring(at, end - at)).Trim();
    }

    /// <summary>Input System layout (JSON) for a controller, or null when it does not look like a gamepad.</summary>
    public static string BuildLayout(HID.HIDDeviceDescriptor hid, string name, string mapping)
    {
        var buttons = new List<HID.HIDElementDescriptor>();
        var axes = new List<HID.HIDElementDescriptor>();
        HID.HIDElementDescriptor? hat = null, accelerator = null, brake = null;
        foreach (var e in hid.elements)
        {
            if (e.reportType != HID.HIDReportType.Input || e.isConstant) continue;
            if (e.usagePage == HID.UsagePage.Button) buttons.Add(e);
            else if (e.usagePage == HID.UsagePage.Simulation && e.usage == Accelerator) accelerator = e;
            else if (e.usagePage == HID.UsagePage.Simulation && e.usage == Brake) brake = e;
            else if (e.usagePage != HID.UsagePage.GenericDesktop) continue;
            else if (e.usage == (int)HID.GenericDesktop.HatSwitch) hat ??= e;
            else if (e.usage >= (int)HID.GenericDesktop.X && e.usage <= (int)HID.GenericDesktop.Dial) axes.Add(e);
        }
        // SDL numbers buttons and axes in the order of their usages.
        buttons.Sort((a, b) => a.usage.CompareTo(b.usage));
        axes.Sort((a, b) => a.usage.CompareTo(b.usage));

        // Flight sticks and wheels also call themselves joysticks: those only with a database entry.
        bool isGamepad = hid.usagePage == HID.UsagePage.GenericDesktop && hid.usage == (int)HID.GenericDesktop.Gamepad;
        if (mapping == null && (!isGamepad || buttons.Count < 8)) return null;
        bool android = accelerator.HasValue && brake.HasValue;
        var map = Parse(mapping ?? (android || buttons.Count >= 15 ? AndroidOrder : CommonOrder));

        HID.HIDElementDescriptor? Axis(HID.GenericDesktop usage)
        {
            foreach (var e in axes) if (e.usage == (int)usage) return e;
            return null;
        }
        HID.HIDElementDescriptor? Mapped(string key, List<HID.HIDElementDescriptor> list, char kind)
        {
            if (!map.TryGetValue(key, out string v)) return null;
            v = v.TrimStart('+', '-').TrimEnd('~');
            return v.Length > 1 && v[0] == kind && int.TryParse(v.Substring(1), out int i) && i < list.Count ? list[i] : (HID.HIDElementDescriptor?)null;
        }

        var leftX = Axis(HID.GenericDesktop.X);
        var leftY = Axis(HID.GenericDesktop.Y);
        if (leftX == null || leftY == null) return null;
        HID.HIDElementDescriptor? rightX, rightY;
        if (android || mapping == null)
        {
            // Android controllers: Z / Rz (the database counts their trigger axes differently). Unknown ones: the same, else Rx / Ry.
            rightX = Axis(HID.GenericDesktop.Z);
            rightY = Axis(HID.GenericDesktop.Rz);
            if (rightX == null || rightY == null) { rightX = Axis(HID.GenericDesktop.Rx); rightY = Axis(HID.GenericDesktop.Ry); }
        }
        else
        {
            leftX = Mapped("leftx", axes, 'a') ?? leftX;
            leftY = Mapped("lefty", axes, 'a') ?? leftY;
            rightX = Mapped("rightx", axes, 'a');
            rightY = Mapped("righty", axes, 'a');
        }

        // Controls the controller does not have read a spare, always zero area behind the report.
        int spare = (hid.inputReportSize + 3) / 4 * 4;
        var c = new List<string>();
        foreach (var (sdl, control) in Buttons)
        {
            var b = Mapped(sdl, buttons, 'b');
            c.Add(b.HasValue ? Bit(control, b.Value.reportOffsetInBits, 0) : Bit(control, spare * 8, 0));
        }
        Trigger("leftTrigger", "lefttrigger", brake);
        Trigger("rightTrigger", "righttrigger", accelerator);
        Stick("leftStick", leftX, leftY);
        Stick("rightStick", rightX, rightY);
        Dpad();
        return $"{{\"name\":\"{name}\",\"extend\":\"Gamepad\",\"format\":\"HID\",\"controls\":[{string.Join(",", c)}]}}";

        void Trigger(string control, string key, HID.HIDElementDescriptor? analog)
        {
            var axis = analog ?? Mapped(key, axes, 'a');
            var button = Mapped(key, buttons, 'b');
            if (axis.HasValue)
            {
                Range(axis.Value, out float min, out float zero, out float max);
                string sign = analog.HasValue || !map.TryGetValue(key, out string v) ? "" : v[0] == '+' ? "+" : v[0] == '-' ? "-" : "";
                // "+a2" / "-a2": both triggers share one axis, each with its own half.
                string p = sign == "+" ? Normalize(zero, zero, max) + Clamp(zero, max)
                         : sign == "-" ? Normalize(min, zero, max) + Clamp(min, zero) + ",invert"
                         : Normalize(min, min, max);
                c.Add(AxisItem(control, axis.Value, 0, p, sign == "" ? Released(axis.Value) : Rest(axis.Value)));
            }
            else c.Add(Bit(control, button.HasValue ? button.Value.reportOffsetInBits : spare * 8, 0));
        }

        void Stick(string control, HID.HIDElementDescriptor? xe, HID.HIDElementDescriptor? ye)
        {
            if (!xe.HasValue || !ye.HasValue)
            {
                c.Add($"{{\"name\":\"{control}\",\"layout\":\"Stick\",\"format\":\"VEC2\",\"offset\":{spare + 4}}}");
                return;
            }
            var x = xe.Value;
            var y = ye.Value;
            // The stick itself must cover both axes: actions watch that part of the report for changes.
            int start = Mathf.Min(x.reportOffsetInBits, y.reportOffsetInBits) / 8;
            int end = (Mathf.Max(x.reportOffsetInBits + x.reportSizeInBits, y.reportOffsetInBits + y.reportSizeInBits) + 7) / 8;
            c.Add($"{{\"name\":\"{control}\",\"layout\":\"Stick\",\"format\":\"VEC2\",\"offset\":{start},\"sizeInBits\":{(end - start) * 8}}}");
            Direction("x", x, false, 0);
            Direction("left", x, true, -1);
            Direction("right", x, false, 1);
            Direction("y", y, true, 0);
            Direction("up", y, true, -1);
            Direction("down", y, false, 1);

            void Direction(string part, HID.HIDElementDescriptor e, bool invert, int half)
            {
                Range(e, out float min, out float zero, out float max);
                string p = Normalize(min, zero, max) + (half < 0 ? Clamp(min, zero) : half > 0 ? Clamp(zero, max) : "") + (invert ? ",invert" : ",invert=false");
                c.Add(AxisItem($"{control}/{part}", e, start, p, half == 0 ? Rest(e) : null));
            }
        }

        void Dpad()
        {
            if (hat.HasValue && hat.Value.logicalMax - hat.Value.logicalMin == 7)
            {
                var h = hat.Value;
                int m = h.logicalMin, none = m == 0 ? 8 : 0; // released: just outside the eight directions
                c.Add($"{{\"name\":\"dpad\",\"layout\":\"Dpad\",\"format\":\"BIT\",\"offset\":{h.reportOffsetInBits / 8},\"bit\":{h.reportOffsetInBits % 8},\"sizeInBits\":{h.reportSizeInBits},\"defaultState\":\"{none}\"}}");
                Way("up", $"minValue={m + 7},maxValue={m + 1},nullValue={none},wrapAtValue={m + 7}");
                Way("right", $"minValue={m + 1},maxValue={m + 3}");
                Way("down", $"minValue={m + 3},maxValue={m + 5}");
                Way("left", $"minValue={m + 5},maxValue={m + 7}");
                void Way(string part, string p) =>
                    c.Add($"{{\"name\":\"dpad/{part}\",\"layout\":\"DiscreteButton\",\"format\":\"BIT\",\"offset\":0,\"bit\":0,\"sizeInBits\":{h.reportSizeInBits},\"parameters\":\"{p}\"}}");
                return;
            }
            var ways = new[] { "up", "down", "left", "right" };
            int first = int.MaxValue, last = 0;
            foreach (string way in ways)
                if (Mapped("dp" + way, buttons, 'b') is { } b)
                {
                    first = Mathf.Min(first, b.reportOffsetInBits / 8);
                    last = Mathf.Max(last, b.reportOffsetInBits / 8);
                }
            bool any = first != int.MaxValue;
            if (!any) first = last = spare;
            c.Add($"{{\"name\":\"dpad\",\"layout\":\"Dpad\",\"format\":\"BIT\",\"offset\":{first},\"bit\":0,\"sizeInBits\":{(last - first + 1) * 8}}}");
            for (int i = 0; i < ways.Length; i++)
            {
                var b = Mapped("dp" + ways[i], buttons, 'b');
                if (b.HasValue) c.Add(Bit("dpad/" + ways[i], b.Value.reportOffsetInBits, first));
                else c.Add(Bit("dpad/" + ways[i], spare * 8, first));
            }
        }
    }

    private static Dictionary<string, string> Parse(string mapping)
    {
        var map = new Dictionary<string, string>();
        foreach (string part in mapping.Split(','))
        {
            int colon = part.IndexOf(':');
            if (colon > 0) map[part.Substring(0, colon)] = part.Substring(colon + 1);
        }
        return map;
    }

    private static string Bit(string control, int bit, int parentByte) =>
        $"{{\"name\":\"{control}\",\"format\":\"BIT\",\"offset\":{bit / 8 - parentByte},\"bit\":{bit % 8},\"sizeInBits\":1}}";

    private static string AxisItem(string control, HID.HIDElementDescriptor e, int parentByte, string parameters, string rest)
    {
        bool signed = e.logicalMin < 0;
        string format = e.reportSizeInBits == 8 ? (signed ? "SBYT" : "BYTE") : e.reportSizeInBits == 16 ? (signed ? "SHRT" : "USHT") : "BIT";
        var s = new StringBuilder($"{{\"name\":\"{control}\",\"format\":\"{format}\",\"offset\":{e.reportOffsetInBits / 8 - parentByte},\"bit\":{e.reportOffsetInBits % 8},\"sizeInBits\":{e.reportSizeInBits},\"parameters\":\"{parameters}\"");
        if (rest != null) s.Append($",\"defaultState\":\"{rest}\"");
        return s.Append('}').ToString();
    }

    /// <summary>The axis' range as the Input System reads it from the report (unsigned 0..1, signed -1..1), and its centre.</summary>
    private static void Range(HID.HIDElementDescriptor e, out float min, out float zero, out float max)
    {
        Limits(e, out long low, out long high);
        double full = e.logicalMin < 0 ? 1L << (e.reportSizeInBits - 1) : (1L << e.reportSizeInBits) - 1;
        min = (float)(low / full);
        max = (float)(high / full);
        zero = (min + max) * 0.5f;
    }

    /// <summary>The raw value of a stick axis at rest.</summary>
    private static string Rest(HID.HIDElementDescriptor e)
    {
        if (e.logicalMin < 0) return "0";
        Limits(e, out long low, out long high);
        return ((low + high + 1) / 2).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The raw value of a released trigger.</summary>
    private static string Released(HID.HIDElementDescriptor e)
    {
        Limits(e, out long low, out _);
        return low.ToString(CultureInfo.InvariantCulture);
    }

    private static void Limits(HID.HIDElementDescriptor e, out long low, out long high)
    {
        low = e.logicalMin;
        high = e.logicalMax;
        if (high <= low) { low = 0; high = (1L << e.reportSizeInBits) - 1; } // some descriptors give no usable range
    }

    private static string Normalize(float min, float zero, float max) => $"normalize,normalizeMin={F(min)},normalizeMax={F(max)},normalizeZero={F(zero)}";
    private static string Clamp(float min, float max) => $",clamp=1,clampMin={F(min)},clampMax={F(max)}";
    private static string F(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);
}
#endif
