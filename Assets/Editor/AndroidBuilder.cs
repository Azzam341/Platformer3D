using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds an Android APK of the enabled Build Profile scenes to Builds/Android/Platformer3D.apk.
/// Menu: Build > Android APK. A summary is written next to the APK (build_result.txt).
/// </summary>
public static class AndroidBuilder
{
    public const string OutputDir = "Builds/Android";
    public const string ApkName = "Platformer3D.apk";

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

    /// <summary>Starts the build on the next editor tick so the caller returns immediately.</summary>
    public static void BuildApkDeferred() => EditorApplication.delayCall += BuildApk;
}
