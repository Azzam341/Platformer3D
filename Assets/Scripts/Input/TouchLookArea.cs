using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Invisible touch zone (right side of the screen) that turns finger drags into camera input.
/// Because it is a UI raycast target placed BEHIND the action buttons, the EventSystem routes
/// touches that land on a button or the joystick to those controls instead. A finger that started
/// on the joystick or a button can never produce camera input.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class TouchLookArea : MonoBehaviour,
    IPointerDownHandler, IPointerUpHandler,
    IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private TrackedPointer pointer = TrackedPointer.Empty;
    private Vector2 accumulatedDelta;

    public bool IsHeld => pointer.IsActive;

    /// <summary>Returns the screen-pixel drag accumulated since the last call, then resets it.</summary>
    public Vector2 ConsumeDelta()
    {
        Vector2 d = accumulatedDelta;
        accumulatedDelta = Vector2.zero;
        return d;
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (pointer.IsActive) return; // only the first finger in the area steers the camera
        pointer.Begin(e);
    }

    public void OnInitializePotentialDrag(PointerEventData e)
    {
        if (pointer.Owns(e)) e.useDragThreshold = false;
    }

    public void OnBeginDrag(PointerEventData e) { }

    public void OnDrag(PointerEventData e)
    {
        if (pointer.Owns(e)) accumulatedDelta += e.delta;
    }

    public void OnEndDrag(PointerEventData e) { }

    public void OnPointerUp(PointerEventData e)
    {
        if (pointer.Owns(e)) pointer.Clear();
    }

    private void Update()
    {
        if (pointer.IsActive && !pointer.IsStillDown())
            pointer.Clear();
    }

    private void OnDisable()
    {
        pointer.Clear();
        accumulatedDelta = Vector2.zero;
    }
}
