using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Yes / No confirmation for actions that discard progress (Restart, Main Menu). Opens with the safe
/// choice (Cancel) selected, so a stray gamepad press never confirms by accident.
/// </summary>
public class ConfirmDialog : MonoBehaviour
{
    [SerializeField] private UIPanel panel;
    [SerializeField] private TMP_Text message;
    [SerializeField] private Button confirmButton;
    [SerializeField] private TMP_Text confirmLabel;
    [SerializeField] private Button cancelButton;

    private Action onConfirm;
    private Action onCancel;

    public bool IsOpen => panel != null && panel.IsVisible;

    private void Awake()
    {
        if (panel == null) panel = GetComponent<UIPanel>();
    }

    private void OnEnable()
    {
        if (confirmButton != null) confirmButton.onClick.AddListener(Confirm);
        if (cancelButton != null) cancelButton.onClick.AddListener(Cancel);
    }

    private void OnDisable()
    {
        if (confirmButton != null) confirmButton.onClick.RemoveListener(Confirm);
        if (cancelButton != null) cancelButton.onClick.RemoveListener(Cancel);
    }

    /// <param name="text">Question shown to the player.</param>
    /// <param name="confirmText">Label of the confirm button (for example "Restart").</param>
    /// <param name="confirmed">Runs when the player confirms.</param>
    /// <param name="cancelled">Runs when the player cancels (button, Escape or B).</param>
    public void Open(string text, string confirmText, Action confirmed, Action cancelled)
    {
        if (panel == null) panel = GetComponent<UIPanel>(); // Awake hasn't run if the dialog has never been shown
        if (message != null) message.text = text;
        if (confirmLabel != null) confirmLabel.text = confirmText;
        onConfirm = confirmed;
        onCancel = cancelled;
        panel.Show(cancelButton);
    }

    public void Confirm()
    {
        if (!IsOpen) return;
        Action action = onConfirm;
        onConfirm = onCancel = null;
        panel.Hide();
        action?.Invoke();
    }

    public void Cancel()
    {
        if (!IsOpen) return;
        Action action = onCancel;
        onConfirm = onCancel = null;
        panel.Hide();
        action?.Invoke();
    }

    /// <summary>Closes without running either action (used when the whole menu closes).</summary>
    public void Close()
    {
        onConfirm = onCancel = null;
        if (panel != null) panel.Hide();
    }
}
