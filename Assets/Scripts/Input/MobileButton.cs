using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Press/release edges and held state of a touch button for one frame.</summary>
public struct MobileButtonFrame
{
    public bool Pressed;
    public bool Held;
    public bool Released;
}

/// <summary>
/// Touch action button with real touch-down / touch-up semantics (unlike UI.Button, which fires on
/// release). Press and release are latched as counters, so a tap shorter than one frame is still
/// seen as a press followed by a release.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class MobileButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    // New corners are appended so existing serialized values keep their meaning.
    public enum Corner { BottomLeft, BottomRight, TopLeft, TopRight }

    [Header("Layout (canvas units)")]
    [Tooltip("Apply size/position below to the RectTransform. Disable to lay the button out by hand.")]
    [SerializeField] private bool applyLayout = true;
    [Tooltip("Screen corner the position is measured from.")]
    [SerializeField] private Corner anchorCorner = Corner.BottomRight;
    [Tooltip("Centre of the button, measured inward from the anchor corner.")]
    [SerializeField] private Vector2 position = new Vector2(220f, 220f);
    [SerializeField, Range(60f, 400f)] private float size = 200f;

    [Header("Feedback")]
    [SerializeField] private Graphic targetGraphic;
    [SerializeField] private Color normalColor = new Color(1f, 1f, 1f, 0.35f);
    [SerializeField] private Color pressedColor = new Color(1f, 1f, 1f, 0.7f);
    [Tooltip("Colour while the button is toggled on (used by toggle-mode sprint).")]
    [SerializeField] private Color activeColor = new Color(1f, 0.8f, 0.3f, 0.7f);
    [SerializeField, Range(0.5f, 1f)] private float pressedScale = 0.92f;

    public bool IsHeld => pointer.IsActive;

    /// <summary>Raised on touch-down / touch-up. Used for toggle behaviour.</summary>
    public event System.Action Pressed;
    public event System.Action Released;

    private TrackedPointer pointer = TrackedPointer.Empty;
    private int pendingPresses;
    private int pendingReleases;
    private bool highlighted;

    private void Awake()
    {
        ApplyLayout();
        RefreshVisual();
    }

    private void OnValidate() => DeferLayout();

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
        bool right = anchorCorner == Corner.BottomRight || anchorCorner == Corner.TopRight;
        bool top = anchorCorner == Corner.TopLeft || anchorCorner == Corner.TopRight;
        rt.anchorMin = rt.anchorMax = new Vector2(right ? 1f : 0f, top ? 1f : 0f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(right ? -position.x : position.x, top ? -position.y : position.y);
        rt.sizeDelta = Vector2.one * size;
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (pointer.IsActive) return;
        pointer.Begin(e);
        pendingPresses++;
        RefreshVisual();
        Pressed?.Invoke();
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (pointer.Owns(e)) Release();
    }

    private void Release()
    {
        if (!pointer.IsActive) return;
        pointer.Clear();
        pendingReleases++;
        RefreshVisual();
        Released?.Invoke();
    }

    /// <summary>Returns the edges accumulated since the last call and clears them.</summary>
    public MobileButtonFrame Consume()
    {
        var frame = new MobileButtonFrame
        {
            Pressed = pendingPresses > 0,
            Released = pendingReleases > 0,
            Held = IsHeld,
        };
        pendingPresses = pendingReleases = 0;
        return frame;
    }

    /// <summary>Shows the "toggled on" colour (toggle-mode sprint).</summary>
    public void SetHighlighted(bool on)
    {
        highlighted = on;
        RefreshVisual();
    }

    private void RefreshVisual()
    {
        if (targetGraphic != null)
            targetGraphic.color = IsHeld ? pressedColor : highlighted ? activeColor : normalColor;
        transform.localScale = Vector3.one * (IsHeld ? pressedScale : 1f);
    }

    private void Update()
    {
        if (pointer.IsActive && !pointer.IsStillDown())
            Release(); // cancelled / interrupted touch
    }

    private void OnDisable()
    {
        Release();
        pendingPresses = pendingReleases = 0;
    }
}
