#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildScript
{
    private static readonly string[] Scenes = new string[]
    {
        "Assets/Scenes/MainScene.unity"
    };

    private const string BuildDirectory = "Builds";
    private const string ExecutableName = "NumerForge.exe";

    [MenuItem("Build/Build Windows Standalone (1920x1080)")]
    public static void BuildWindows()
    {
        Debug.Log("🔨 [BuildScript] Starting Windows Standalone x64 Build...");

        // 1. Ensure output directory exists
        string projectPath = Directory.GetCurrentDirectory();
        string buildDir = Path.Combine(projectPath, BuildDirectory);
        if (!Directory.Exists(buildDir))
        {
            Directory.CreateDirectory(buildDir);
        }
        string buildPath = Path.Combine(buildDir, ExecutableName);

        // 2. Configure PlayerSettings
        PlayerSettings.productName = "NumerForge";
        PlayerSettings.companyName = "CSE377";
        PlayerSettings.defaultScreenWidth = 1920;
        PlayerSettings.defaultScreenHeight = 1080;
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true; // Crucial for two instances running simultaneously

        // 3. Setup BuildPlayerOptions
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = Scenes,
            locationPathName = buildPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"✅ [BuildScript] Windows Build SUCCEEDED: {buildPath} ({summary.totalSize / 1024 / 1024} MB in {summary.totalTime.TotalSeconds:F1}s)");
            CopyAiService(projectPath, buildDir);
        }
        else if (summary.result == BuildResult.Failed)
        {
            Debug.LogError($"❌ [BuildScript] Windows Build FAILED: {summary.totalErrors} errors.");
        }
    }

    // A5-02: ai/build_package.py output → <build>/AiService, where AiServiceHost looks first.
    private static void CopyAiService(string projectPath, string buildDir)
    {
        string source = Path.Combine(projectPath, "ai", "dist", "AiService");
        string target = Path.Combine(buildDir, "AiService");
        if (!File.Exists(Path.Combine(source, "numerforge-ai.exe")))
        {
            Debug.LogWarning("[BuildScript] ai/dist/AiService/numerforge-ai.exe not found; the build has no AI service " +
                             "(run `uv run --project ai --group package python ai/build_package.py` on Windows first).");
            return;
        }
        if (Directory.Exists(target)) Directory.Delete(target, true);
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string dest = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(file, dest);
        }
        Debug.Log($"[BuildScript] Copied AI service package to {target}.");
    }
}
#endif
