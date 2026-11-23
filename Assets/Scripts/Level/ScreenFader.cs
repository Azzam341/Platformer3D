using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full-screen black overlay built at runtime. It has no timing of its own: callers (the <see cref="FallZone"/>
/// sequence) set the alpha every frame, so the fade follows whatever clock the caller uses. The overlay never
/// blocks clicks and sits below the pause menu (sorting order 200) and above the touch controls (100).
/// Optional: without one in the scene the fall sequence simply skips the fade.
/// </summary>
[DisallowMultipleComponent]
public class ScreenFader : MonoBehaviour
{
    [Tooltip("Draw order of the overlay canvas. Above the touch controls (100), below the pause menu (200).")]
    [SerializeField] private int canvasSortingOrder = 150;
    [SerializeField] private Color color = Color.black;

    private Image image;
    private float alpha;

    /// <summary>Current overlay alpha (0 = clear, 1 = black).</summary>
    public float Alpha => alpha;

    private void Awake()
    {
        var canvasGo = new GameObject("FadeCanvas", typeof(RectTransform), typeof(Canvas));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortingOrder;

        var imageGo = new GameObject("Fade", typeof(RectTransform), typeof(Image));
        imageGo.transform.SetParent(canvasGo.transform, false);
        var rect = (RectTransform)imageGo.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        image = imageGo.GetComponent<Image>();
        image.raycastTarget = false;
        SetAlpha(0f);
    }

    /// <summary>Sets the overlay alpha (0..1). The image is only active while alpha is above zero.</summary>
    public void SetAlpha(float value)
    {
        alpha = Mathf.Clamp01(value);
        if (image == null) return;
        Color c = color;
        c.a = alpha;
        image.color = c;
        image.enabled = alpha > 0.001f;
    }

    private void OnDisable()
    {
        SetAlpha(0f);
    }
}
