using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.Compilation;

/// <summary>
/// Keeps warnings and errors out of the Console window and stops errors from pausing Play Mode (owner's wish, 2026-12-24).
/// Only the view is filtered: everything is still written to Unity's Editor.log. Script compile errors are the one
/// exception, because without them Play simply refuses to start. Switch: menu Tools > Hide Console warnings and errors.
/// </summary>
[InitializeOnLoad]
public static class ConsoleQuiet
{
    private const string Pref = "Platformer3D.ConsoleQuiet", MenuPath = "Tools/Hide Console warnings and errors";
    // UnityEditor.ConsoleWindow.ConsoleFlags
    private const int ErrorPause = 1 << 2, Warnings = 1 << 8, Errors = 1 << 9;

    private static bool Quiet => EditorPrefs.GetBool(Pref, true);

    static ConsoleQuiet()
    {
        EditorApplication.delayCall += Apply;
        EditorApplication.playModeStateChanged += _ => Apply();
        CompilationPipeline.compilationFinished += _ => EditorApplication.delayCall += Apply;
    }

    [MenuItem(MenuPath)]
    private static void Toggle()
    {
        EditorPrefs.SetBool(Pref, !Quiet);
        Apply();
    }

    [MenuItem(MenuPath, true)]
    private static bool Validate()
    {
        Menu.SetChecked(MenuPath, Quiet);
        return true;
    }

    private static void Apply()
    {
        bool quiet = Quiet;
        Set(Warnings, !quiet);
        Set(Errors, !quiet || EditorUtility.scriptCompilationFailed);
        if (quiet) Set(ErrorPause, false);
    }

    private static void Set(int flag, bool on)
    {
        // Internal API: if a Unity update moves it, the Console just keeps its normal view.
        var type = Type.GetType("UnityEditor.LogEntries,UnityEditor.CoreModule") ?? Type.GetType("UnityEditor.LogEntries,UnityEditor");
        type?.GetMethod("SetConsoleFlag", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, new object[] { flag, on });
    }
}
