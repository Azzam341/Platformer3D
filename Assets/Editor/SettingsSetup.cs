using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Puts the settings panel into the game and applies the game's name.
///   • Install in pause menu: patches Assets/Prefabs/UI/GameMenus.prefab in place (IDs kept, so every level's instance
///     updates): a Settings button after Controls in the pause window, a SettingsMenu object on top of the menus, and the
///     PauseMenu references. Safe to run again.
///   • Apply name and version: product name (window title, Android app label), version 0.2.0 / Android version code 2.
///     The Android package id stays com.defaultcompany.platformer3d so the new APK installs over the old one.
/// The title screen gets its Settings button from TitleScreenBuilder.
/// </summary>
public static class SettingsSetup
{
    public const string GameName = "Unit 06";
    private const string MenusPrefabPath = "Assets/Prefabs/UI/GameMenus.prefab";
    private const string LiberationGuid = "8f586378b4e144a9851e7b34d9b748ee";
    private const string AntonPath = "Assets/Story/Shared/Fonts/Anton SDF.asset";

    [MenuItem("Platformer3D/Settings/1. Install Settings in Pause Menu (GameMenus prefab)")]
    public static void InstallMenu() => Debug.Log(InstallInPauseMenu());

    [MenuItem("Platformer3D/Settings/2. Apply Game Name and Version")]
    public static void NameMenu() => Debug.Log(ApplyNameAndVersion());

    public static string InstallInPauseMenu()
    {
        var sb = new StringBuilder("SettingsSetup.InstallInPauseMenu\n");
        var root = PrefabUtility.LoadPrefabContents(MenusPrefabPath);
        try
        {
            var pause = root.GetComponent<PauseMenu>();
            if (pause == null) return sb.Append("  STOP: no PauseMenu on GameMenus").ToString();
            var so = new SerializedObject(pause);
            var controls = so.FindProperty("controlsButton").objectReferenceValue as Button;
            if (controls == null) return sb.Append("  STOP: PauseMenu has no Controls button").ToString();

            var settingsTf = controls.transform.parent.Find("SettingsButton");
            Button settings;
            if (settingsTf == null)
            {
                var copy = Object.Instantiate(controls.gameObject, controls.transform.parent);
                copy.name = "SettingsButton";
                copy.transform.SetSiblingIndex(controls.transform.GetSiblingIndex() + 1);
                settings = copy.GetComponent<Button>();
                sb.AppendLine("  added PausePanel/Window/SettingsButton (copy of ControlsButton, after it)");
            }
            else
            {
                settings = settingsTf.GetComponent<Button>();
                sb.AppendLine("  PausePanel/Window/SettingsButton already present");
            }
            var label = settings.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = "Settings";

            var menuTf = root.transform.Find("SettingsMenu");
            SettingsMenu menu;
            if (menuTf == null)
            {
                var go = new GameObject("SettingsMenu", typeof(RectTransform));
                go.layer = root.layer;
                go.transform.SetParent(root.transform, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                menu = go.AddComponent<SettingsMenu>();
                sb.AppendLine("  added SettingsMenu (full-screen, last child: drawn over the pause panels)");
            }
            else menu = menuTf.GetComponent<SettingsMenu>();
            menu.transform.SetAsLastSibling();
            SetFonts(menu);

            so.FindProperty("settingsButton").objectReferenceValue = settings;
            so.FindProperty("settingsMenu").objectReferenceValue = menu;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, MenusPrefabPath);
            sb.AppendLine("  PauseMenu.settingsButton -> SettingsButton, PauseMenu.settingsMenu -> SettingsMenu; prefab saved");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return sb.ToString();
    }

    /// <summary>Gives a SettingsMenu the game's UI fonts (Liberation Sans for text, Anton for the heading).</summary>
    public static void SetFonts(SettingsMenu menu)
    {
        var mso = new SerializedObject(menu);
        mso.FindProperty("font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(LiberationGuid));
        mso.FindProperty("headingFont").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AntonPath);
        mso.ApplyModifiedPropertiesWithoutUndo();
    }

    public static string ApplyNameAndVersion()
    {
        var sb = new StringBuilder("SettingsSetup.ApplyNameAndVersion\n");
        sb.AppendLine($"  productName '{PlayerSettings.productName}' -> '{GameName}'");
        PlayerSettings.productName = GameName;
        sb.AppendLine($"  bundleVersion '{PlayerSettings.bundleVersion}' -> '0.2.0'");
        PlayerSettings.bundleVersion = "0.2.0";
        sb.AppendLine($"  Android versionCode {PlayerSettings.Android.bundleVersionCode} -> 2");
        PlayerSettings.Android.bundleVersionCode = 2;
        sb.AppendLine($"  Android package id kept: {PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android)}");
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }
}
