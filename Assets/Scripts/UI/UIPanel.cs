using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One menu screen (pause, controls, confirmation, Game Over, results). Shown panels are active and fade and
/// scale in on unscaled time, so they animate while the game is paused; hidden panels are deactivated, so
/// their buttons can never be reached by gamepad navigation or clicks.
///
/// Keeps a button selected while visible: if the selection is lost (for example a mouse click on the
/// background), the last selected button of this panel is selected again, so a gamepad always has focus.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class UIPanel : MonoBehaviour
{
    [Tooltip("Button selected when the panel opens (gamepad / keyboard focus).")]
    [SerializeField] private Selectable firstSelected;
    [Tooltip("Optional window that scales in when the panel opens.")]
    [SerializeField] private RectTransform window;
    [SerializeField, Range(0f, 1f)] private float fadeInDuration = 0.15f;
    [Tooltip("Scale the window starts at when it opens (1 = no pop).")]
    [SerializeField, Range(0.5f, 1f)] private float popScale = 0.94f;

    private CanvasGroup group;
    private float shownTime;
    private Selectable lastSelected;

    public bool IsVisible => gameObject.activeSelf;

    /// <summary>Shows the panel and selects <paramref name="select"/> (or the panel's first button).</summary>
    public void Show(Selectable select = null)
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        gameObject.SetActive(true);
        shownTime = Time.unscaledTime;
        group.interactable = group.blocksRaycasts = true;
        Animate(0f);
        lastSelected = select != null ? select : firstSelected;
        Select(lastSelected);
    }

    public void Hide()
    {
        if (!gameObject.activeSelf) return;
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (selected != null && selected.transform.IsChildOf(transform)) EventSystem.current.SetSelectedGameObject(null);
        gameObject.SetActive(false);
    }

    private static void Select(Selectable s)
    {
        if (s == null || EventSystem.current == null || !s.isActiveAndEnabled) return;
        // Clear first so the button runs its Select transition even if it was already the selection.
        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(s.gameObject);
    }

    private void Update()
    {
        float duration = fadeInDuration;
        Animate(duration > 0f ? Mathf.Clamp01((Time.unscaledTime - shownTime) / duration) : 1f);
        KeepSelection();
    }

    private void Animate(float t)
    {
        if (group == null) return;
        float eased = 1f - (1f - t) * (1f - t); // ease-out
        group.alpha = fadeInDuration > 0f ? eased : 1f;
        if (window != null) window.localScale = Vector3.one * Mathf.Lerp(popScale, 1f, eased);
    }

    private void KeepSelection()
    {
        EventSystem es = EventSystem.current;
        if (es == null) return;
        GameObject current = es.currentSelectedGameObject;
        if (current != null)
        {
            if (current.transform.IsChildOf(transform) && current.TryGetComponent(out Selectable s)) lastSelected = s;
            return;
        }
        Select(lastSelected != null && lastSelected.isActiveAndEnabled ? lastSelected : firstSelected);
    }
}
