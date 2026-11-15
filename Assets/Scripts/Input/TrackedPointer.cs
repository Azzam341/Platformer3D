using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

/// <summary>
/// Remembers which pointer (finger / mouse) owns a touch control, so other fingers are ignored
/// and a lost release (e.g. a cancelled touch) can be detected and cleaned up.
/// </summary>
public struct TrackedPointer
{
    public const int None = int.MinValue;

    public int PointerId;
    private UIPointerType type;
    private int touchId;

    public bool IsActive => PointerId != None;

    public static TrackedPointer Empty => new TrackedPointer { PointerId = None };

    public bool Owns(PointerEventData e) => IsActive && e.pointerId == PointerId;

    public void Begin(PointerEventData e)
    {
        PointerId = e.pointerId;
        if (e is ExtendedPointerEventData ext)
        {
            type = ext.pointerType;
            touchId = ext.touchId;
        }
        else
        {
            type = UIPointerType.None;
            touchId = 0;
        }
    }

    public void Clear() => PointerId = None;

    /// <summary>
    /// Safety net for interrupted input: returns false if the device no longer reports the
    /// pointer as down (touch cancelled, finger lifted while events were missed, device removed).
    /// </summary>
    public bool IsStillDown()
    {
        if (!IsActive) return false;
        switch (type)
        {
            case UIPointerType.Touch:
                var screen = Touchscreen.current;
                if (screen == null) return false;
                foreach (var touch in screen.touches)
                    if (touch.isInProgress && touch.touchId.ReadValue() == touchId)
                        return true;
                return false;

            case UIPointerType.MouseOrPen:
                return (Mouse.current != null && Mouse.current.leftButton.isPressed)
                    || (Pen.current != null && Pen.current.tip.isPressed);

            default:
                return true; // unknown source: rely on the normal pointer-up event
        }
    }
}
