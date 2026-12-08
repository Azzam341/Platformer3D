using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Lets generic HID controllers (Unity "Joystick" devices, such as the GameSir Nova Lite over Bluetooth)
/// press the selected menu button. The Input System UI module submits with any control that has the Submit
/// usage, which these devices don't report, so their A button would otherwise do nothing in menus.
/// Gamepads, keyboards, mice and touch are untouched: they keep using the UI module.
/// Put it on the EventSystem object of every scene with menus.
/// </summary>
public class UIJoystickSubmit : MonoBehaviour
{
    [Tooltip("Joystick controls that act as Submit (A). Android HID convention: trigger = A.")]
    [SerializeField] private string[] submitBindings = { "<Joystick>/trigger" };

    private InputAction submit;

    private void Awake()
    {
        submit = new InputAction("JoystickSubmit", InputActionType.Button);
        foreach (string path in submitBindings)
            if (!string.IsNullOrEmpty(path)) submit.AddBinding(path);
    }

    private void OnEnable() => submit.Enable();
    private void OnDisable() => submit.Disable();
    private void OnDestroy() => submit?.Dispose();

    private void Update()
    {
        if (!submit.WasPressedThisFrame()) return;
        EventSystem es = EventSystem.current;
        GameObject selected = es != null ? es.currentSelectedGameObject : null;
        if (selected == null || !selected.activeInHierarchy) return;
        ExecuteEvents.Execute(selected, new BaseEventData(es), ExecuteEvents.submitHandler);
    }
}
