using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// On-screen analog stick. The GameObject's own RectTransform is the (slightly larger) touch zone;
/// <see cref="background"/> and <see cref="handle"/> are the visuals. Tracks a single pointer ID so
/// other fingers (camera drag, buttons) never affect it.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class VirtualJoystick : MonoBehaviour,
    IPointerDownHandler, IPointerUpHandler,
    IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [Header("References")]
    [SerializeField] private RectTransform background;
    [SerializeField] private RectTransform handle;

    [Header("Layout (canvas units)")]
    [Tooltip("Apply size/position below to the RectTransforms. Disable to lay the joystick out by hand.")]
    [SerializeField] private bool applyLayout = true;
    [Tooltip("Diameter of the joystick background.")]
    [SerializeField, Range(100f, 600f)] private float size = 260f;
    [Tooltip("Centre of the joystick, measured from the bottom-left corner of the safe area.")]
    [SerializeField] private Vector2 position = new Vector2(250f, 250f);
    [Tooltip("Touch zone size relative to the background, so slightly-off touches still grab the stick.")]
    [SerializeField, Range(1f, 2.5f)] private float touchZoneScale = 1.5f;
    [Tooltip("Handle diameter relative to the background.")]
    [SerializeField, Range(0.2f, 0.8f)] private float handleScale = 0.45f;

    [Header("Behaviour")]
    [Tooltip("How far the handle can travel from the centre (canvas units). Full deflection = output magnitude 1.")]
    [SerializeField, Range(20f, 300f)] private float movementRange = 100f;
    [Tooltip("Output is zero below this normalised deflection; the remaining range is rescaled to 0..1.")]
    [SerializeField, Range(0f, 0.9f)] private float deadZone = 0.12f;
    [Tooltip("How quickly the handle springs back to centre when released.")]
    [SerializeField, Range(1f, 60f)] private float returnSpeed = 20f;

    /// <summary>Current stick value, magnitude 0..1, dead zone applied.</summary>
    public Vector2 Value { get; private set; }
    public bool IsHeld => pointer.IsActive;

    private TrackedPointer pointer = TrackedPointer.Empty;

    private void Awake() => ApplyLayout();

    private void OnValidate()
    {
        if (movementRange > size * 0.5f) movementRange = size * 0.5f;
        DeferLayout();
    }

    // RectTransforms must not be modified inside OnValidate (Unity warns about SendMessage),
    // so Inspector edits are applied on the next editor tick.
    private void DeferLayout()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () => { if (this != null) ApplyLayout(); };
#endif
    }

    private void ApplyLayout()
    {
        if (!applyLayout) return;
        var rt = (RectTransform)transform;
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position;
        rt.sizeDelta = Vector2.one * size * touchZoneScale;

        if (background != null)
        {
            background.anchorMin = background.anchorMax = new Vector2(0.5f, 0.5f);
            background.pivot = new Vector2(0.5f, 0.5f);
            background.anchoredPosition = Vector2.zero;
            background.sizeDelta = Vector2.one * size;
        }
        if (handle != null)
        {
            handle.anchorMin = handle.anchorMax = new Vector2(0.5f, 0.5f);
            handle.pivot = new Vector2(0.5f, 0.5f);
            handle.sizeDelta = Vector2.one * size * handleScale;
        }
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (pointer.IsActive) return; // a second finger on the stick is ignored
        pointer.Begin(e);
        UpdateStick(e);
    }

    public void OnInitializePotentialDrag(PointerEventData e)
    {
        if (pointer.Owns(e)) e.useDragThreshold = false; // respond immediately, no drag threshold
    }

    public void OnBeginDrag(PointerEventData e) { }

    public void OnDrag(PointerEventData e)
    {
        if (pointer.Owns(e)) UpdateStick(e);
    }

    public void OnEndDrag(PointerEventData e) { }

    public void OnPointerUp(PointerEventData e)
    {
        if (pointer.Owns(e)) Release();
    }

    private void UpdateStick(PointerEventData e)
    {
        RectTransform reference = background != null ? background : (RectTransform)transform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(reference, e.position, e.pressEventCamera, out Vector2 local))
            return;

        Vector2 offset = Vector2.ClampMagnitude(local, movementRange);
        if (handle != null) handle.anchoredPosition = offset;

        Vector2 raw = offset / movementRange;
        float magnitude = raw.magnitude;
        Value = magnitude <= deadZone
            ? Vector2.zero
            : raw / magnitude * Mathf.InverseLerp(deadZone, 1f, magnitude);
    }

    private void Release()
    {
        pointer.Clear();
        Value = Vector2.zero; // output stops immediately; only the visual eases back
    }

    private void Update()
    {
        if (pointer.IsActive && !pointer.IsStillDown())
            Release(); // touch was cancelled / release event lost

        if (!pointer.IsActive && handle != null && handle.anchoredPosition.sqrMagnitude > 0.01f)
        {
            float t = 1f - Mathf.Exp(-returnSpeed * Time.unscaledDeltaTime);
            handle.anchoredPosition = Vector2.Lerp(handle.anchoredPosition, Vector2.zero, t);
        }
    }

    private void OnDisable()
    {
        Release();
        if (handle != null) handle.anchoredPosition = Vector2.zero;
    }
}
