using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds an Android APK of the enabled Build Profile scenes to Builds/Android/Unit06.apk.
/// Menu: Build > Android APK. A summary is written next to the APK (build_result.txt).
/// </summary>
public static class AndroidBuilder
{
    public const string OutputDir = "Builds/Android";
    public const string ApkName = "Unit06.apk";

    [MenuItem("Build/Android APK")]
    public static void BuildApk()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string dir = Path.Combine(projectRoot, OutputDir);
        Directory.CreateDirectory(dir);
        string apk = Path.Combine(dir, ApkName);
        string log = Path.Combine(dir, "build_result.txt");

        EditorUserBuildSettings.buildAppBundle = false;

        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = apk,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        };

        string text;
        try
        {
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            text = $"result={s.result}\nerrors={s.totalErrors}\nwarnings={s.totalWarnings}\n" +
                   $"sizeBytes={s.totalSize}\ntime={s.totalTime}\npath={apk}\n";
            foreach (var step in report.steps)
                foreach (var m in step.messages)
                    if (m.type == LogType.Error || m.type == LogType.Exception)
                        text += "ERROR: " + m.content + "\n";
        }
        catch (System.Exception e)
        {
            text = "result=Exception\n" + e;
        }

        File.WriteAllText(log, text);
        Debug.Log("[AndroidBuilder] " + text);
    }

    /// <summary>Builds the 64-bit Windows game to Builds/Windows/Unit06.exe, then makes Android the active platform again.</summary>
    [MenuItem("Build/Windows (64-bit)")]
    public static void BuildWindows()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string dir = Path.Combine(projectRoot, "Builds/Windows");
        Directory.CreateDirectory(dir);
        string text;
        try
        {
            var s = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => x.path).ToArray(),
                locationPathName = Path.Combine(dir, "Unit06.exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
            }).summary;
            text = $"result={s.result}\nerrors={s.totalErrors}\nwarnings={s.totalWarnings}\nsizeBytes={s.totalSize}\ntime={s.totalTime}\n";
        }
        catch (System.Exception e) { text = "result=Exception\n" + e; }
        File.WriteAllText(Path.Combine(dir, "build_result.txt"), text);
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
    }

    /// <summary>Starts the build on the next editor tick so the caller returns immediately.</summary>
    public static void BuildApkDeferred() => EditorApplication.delayCall += BuildApk;
}
