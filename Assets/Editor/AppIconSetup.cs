using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// The UNIT 06 app icon (2026-12-15), made from the game's own robot, like the comic panels:
///   1. Platformer3D > Build > 1. Render App Icon Robot: the comic studio renders the robot's head and shoulders
///      (colour, normal, depth and mask passes) to Library/StoryRenders/icon_robot_*.
///   2. py -3.13 Docs/tools/make_app_icon.py &lt;project&gt;: inks it and composes Assets/Level/Icon/AppIcon_*.png
///      (adaptive background and foreground layers, a rounded-square legacy icon and a round icon).
///   3. Platformer3D > Build > 2. Apply App Icons: import settings, then Android adaptive (background + foreground),
///      round and legacy icons in every size slot, and the default icon (other platforms).
/// </summary>
public static class AppIconSetup
{
    public const string Folder = "Assets/Level/Icon";
    public const string Background = Folder + "/AppIcon_Background.png";
    public const string Foreground = Folder + "/AppIcon_Foreground.png";
    public const string Legacy = Folder + "/AppIcon_Legacy.png";
    public const string Round = Folder + "/AppIcon_Round.png";

    [MenuItem("Platformer3D/Build/1. Render App Icon Robot (studio passes)")]
    public static void RenderMenu() => Debug.Log(RenderRobot());

    [MenuItem("Platformer3D/Build/2. Apply App Icons (after make_app_icon.py)")]
    public static void ApplyMenu() => Debug.Log(Apply());

    /// <summary>The robot's head and shoulders, three-quarter front, cool key light and a cyan rim, eyes lit.</summary>
    public static string RenderRobot()
    {
        var shot = new ComicStudioShot
        {
            id = "icon_robot", environment = null, width = 1024, height = 1024, fov = 30f, palette = "lab",
            clear = new Color(0.02f, 0.03f, 0.05f),
            stage = s =>
            {
                var pose = ComicStudio.Pose("Assets/Jammo-Character/Animations/Default/a_Idle.anim", 0.4f, false, true);
                pose.bones["Head"] = new Vector3(-4f, -12f, 6f);
                var robot = s.Robot(Vector3.zero, 180f, pose);
                Vector3 head = ComicStudio.Bone(robot, "Head");
                s.EyeAnchors(robot);
                s.shot.camPos = head + new Vector3(0.62f, 0.36f, -2.35f);
                s.shot.camTarget = head + new Vector3(0.03f, 0.16f, 0f);
                s.AddLight(LightType.Spot, head + new Vector3(-1.6f, 1.8f, -2.2f), head + Vector3.up * 0.2f, new Color(1f, 0.96f, 0.9f), 16f, 8f, 45f);
                s.AddLight(LightType.Spot, head + new Vector3(1.4f, 1.0f, 1.6f), head + Vector3.up * 0.2f, new Color(0.35f, 0.85f, 1f), 22f, 6f, 45f);
                s.AddLight(LightType.Point, head + new Vector3(0.8f, -0.4f, -1.5f), Vector3.zero, new Color(0.45f, 0.55f, 0.8f), 1.5f, 4f, 0f, false);
                s.Anchor("head", head);
            }
        };
        return ComicPanelStudio.Render(new List<ComicStudioShot> { shot });
    }

    public static string Apply()
    {
        var sb = new StringBuilder("AppIconSetup.Apply\n");
        foreach (var path in new[] { Background, Foreground, Legacy, Round })
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return sb.Append($"  STOP: {path} missing (run make_app_icon.py, then refresh)").ToString();
            bool alpha = path != Background;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = false;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.maxTextureSize = 1024;
            ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = alpha;
            ti.textureCompression = TextureImporterCompression.Uncompressed; // icons are resampled at build time
            ti.SaveAndReimport();
        }
        var bg = AssetDatabase.LoadAssetAtPath<Texture2D>(Background);
        var fg = AssetDatabase.LoadAssetAtPath<Texture2D>(Foreground);
        var legacy = AssetDatabase.LoadAssetAtPath<Texture2D>(Legacy);
        var round = AssetDatabase.LoadAssetAtPath<Texture2D>(Round);
        sb.AppendLine("  imported 4 icon images (Default, no mipmaps, clamp, max 1024, uncompressed; alpha except the background)");

        // Android: the kinds are matched by name, so this compiles whatever the active build target is.
        var android = NamedBuildTarget.Android;
        foreach (var kind in PlayerSettings.GetSupportedIconKinds(android))
        {
            string name = kind.ToString();
            var icons = PlayerSettings.GetPlatformIcons(android, kind);
            foreach (var icon in icons)
            {
                if (name.Contains("Adaptive")) icon.SetTextures(bg, fg);   // layer 0 background, layer 1 foreground
                else if (name.Contains("Round")) icon.SetTexture(round);
                else icon.SetTexture(legacy);
            }
            PlayerSettings.SetPlatformIcons(android, kind, icons);
            sb.AppendLine($"  Android {name}: {icons.Length} size slots set ({(name.Contains("Adaptive") ? "AppIcon_Background + AppIcon_Foreground" : name.Contains("Round") ? "AppIcon_Round" : "AppIcon_Legacy")})");
        }
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { legacy }, IconKind.Any);
        sb.AppendLine("  default icon (all platforms): AppIcon_Legacy");
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }
}
