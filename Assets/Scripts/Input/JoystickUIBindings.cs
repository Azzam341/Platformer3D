using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

/// <summary>
/// Makes uGUI menus usable with generic HID / SDL joysticks (devices that are not mapped as a Gamepad).
/// The Input System package's default UI actions only know gamepads, keyboard and mouse (plus a joystick
/// stick and trigger), so <see cref="Apply"/> clones the module's actions asset at runtime, adds the missing
/// joystick bindings to the clone and hands the clone to the module. The original asset (the package's
/// DefaultInputActions or an in-scene copy) is never modified.
/// Bindings to controls a device does not have never resolve, so this is harmless on devices without them.
/// </summary>
public static class JoystickUIBindings
{
    // Marks a clone so Apply is idempotent (a module that already uses a clone is left alone).
    private const string CloneSuffix = " (Joystick UI)";

    /// <summary>
    /// Clones the module's actions asset, adds joystick bindings (hat = navigate, "a" / "trigger" = submit,
    /// "b" / "button2" = cancel) and assigns the clone to the module.
    /// The default asset already covers <c>&lt;Joystick&gt;/stick</c>, so it is not added again.
    /// </summary>
    /// <returns>
    /// A handle that restores the original asset and destroys the clone when disposed (call it from
    /// OnDestroy), or null when nothing was done (no module, no actions asset, or already applied).
    /// </returns>
    public static IDisposable Apply(InputSystemUIInputModule module)
    {
        if (module == null) return null;

        InputActionAsset original = module.actionsAsset;
        if (original == null) return null;
        if (original.name.EndsWith(CloneSuffix, StringComparison.Ordinal)) return null;

        InputActionAsset clone = UnityEngine.Object.Instantiate(original);
        clone.name = original.name + CloneSuffix;

        InputAction navigate = clone.FindAction("UI/Navigate");
        InputAction submit = clone.FindAction("UI/Submit");
        InputAction cancel = clone.FindAction("UI/Cancel");
        if (navigate == null || submit == null || cancel == null)
        {
            UnityEngine.Object.Destroy(clone);
            return null;
        }

        navigate.AddBinding("<Joystick>/hat");
        submit.AddBinding("<Joystick>/a");
        cancel.AddBinding("<Joystick>/b");
        // Generic HID gamepads: Unity gives their button 1 ("trigger") no Submit usage, so */{Submit}
        // misses it. trigger = A, button2 = B.
        submit.AddBinding("<Joystick>/trigger");
        cancel.AddBinding("<Joystick>/button2");

        // The setter re-resolves every action reference of the module (point, move, submit, ...) by
        // map and action name against the new asset and re-hooks its callbacks.
        module.actionsAsset = clone;
        return new Handle(module, original, clone);
    }

    private sealed class Handle : IDisposable
    {
        private InputSystemUIInputModule module;
        private InputActionAsset original;
        private InputActionAsset clone;

        public Handle(InputSystemUIInputModule module, InputActionAsset original, InputActionAsset clone)
        {
            this.module = module;
            this.original = original;
            this.clone = clone;
        }

        public void Dispose()
        {
            if (clone == null) return;

            // Give the module its original actions back first so it never holds references into a
            // destroyed asset (it may still be enabled, or be disabled after us during scene unload).
            if (module != null && original != null && module.actionsAsset == clone)
                module.actionsAsset = original;

            UnityEngine.Object.Destroy(clone);
            clone = null;
            original = null;
            module = null;
        }
    }
}
