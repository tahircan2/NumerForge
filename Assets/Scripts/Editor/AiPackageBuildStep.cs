#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Applies to BuildScript, Editor Build Settings, batchmode and MCP builds alike.
public sealed class AiPackageBuildStep : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    public int callbackOrder => -100;
    public const string ManifestName = "package-manifest.json";
    public static string Source => Path.GetFullPath("ai/dist/AiService");
    [Serializable] public class PackageFile { public string path; public long size; public string sha256; }
    [Serializable] public class Manifest { public int version; public List<PackageFile> files, sources; }

    private static bool Required(BuildReport report) => report.summary.platform == BuildTarget.StandaloneWindows64
        && (report.summary.options & BuildOptions.Development) == 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (Required(report)) ValidatePackage(Source, true);
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (!Required(report) || report.summary.result == BuildResult.Failed || report.summary.result == BuildResult.Cancelled) return;
        string root = Path.GetDirectoryName(Path.GetFullPath(report.summary.outputPath));
        string target = Path.Combine(root, "AiService");
        if (string.Equals(target, Source, StringComparison.OrdinalIgnoreCase)) throw new BuildFailedException("AI package source cannot be build output.");
        var manifest = ValidatePackage(Source, true);
        Directory.CreateDirectory(target);
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(target, ManifestName) };
        foreach (var entry in manifest.files)
        {
            string dest = Inside(target, entry.path);
            expected.Add(dest);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(Inside(Source, entry.path), dest, true);
        }
        File.Copy(Path.Combine(Source, ManifestName), Path.Combine(target, ManifestName), true);
        // Remove stale generated files individually, only inside this exact output package directory.
        foreach (string file in Directory.GetFiles(target, "*", SearchOption.AllDirectories))
            if (!expected.Contains(Path.GetFullPath(file))) File.Delete(Inside(target, Path.GetRelativePath(target, file)));
        ValidatePackage(target, true);
        Debug.Log($"[AiPackageBuildStep] Verified {manifest.files.Count} AI package files at {target}.");
        // MIT/OFL/CC BY notices must ship next to the executable.
        File.Copy(Path.GetFullPath("THIRD_PARTY_NOTICES.txt"), Path.Combine(root, "THIRD_PARTY_NOTICES.txt"), true);
    }

    public static Manifest ValidatePackage(string folder, bool checkCurrentSources)
    {
        try
        {
            folder = Path.GetFullPath(folder);
            if (!File.Exists(Path.Combine(folder, "numerforge-ai.exe"))) throw new InvalidDataException("Missing numerforge-ai.exe.");
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(folder, ManifestName)));
            if (manifest == null || manifest.version != 2 || manifest.files == null || manifest.files.Count == 0)
                throw new InvalidDataException("Invalid package manifest.");
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in manifest.files)
            {
                string file = Inside(folder, entry.path);
                if (!paths.Add(file) || !File.Exists(file) || new FileInfo(file).Length != entry.size || Hash(file) != entry.sha256)
                    throw new InvalidDataException($"Missing, duplicate or modified package file: {entry.path}");
            }
            if (!paths.Contains(Path.Combine(folder, "numerforge-ai.exe"))
                || Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length != paths.Count + 1)
                throw new InvalidDataException("Package has unlisted files or missing executable entry.");
            if (checkCurrentSources)
            {
                foreach (string file in Directory.GetFiles(GameData.KnowledgeFolder, "*", SearchOption.AllDirectories))
                    CheckData(folder, "_internal/knowledge/" + Path.GetRelativePath(GameData.KnowledgeFolder, file), file);
                CheckData(folder, "_internal/schemas/action_plan.schema.json", "ai/agent/schemas/action_plan.schema.json");
                ValidateSources(manifest.sources);
            }
            return manifest;
        }
        catch (Exception ex) when (!(ex is BuildFailedException))
        {
            throw new BuildFailedException("AI release package invalid: " + ex.Message
                + " Run uv run --project ai --group package python ai/build_package.py before a release build.");
        }
    }

    private static void CheckData(string folder, string relative, string source)
    {
        if (Hash(Inside(folder, relative)) != Hash(source)) throw new InvalidDataException("AI data/schema is stale: " + relative);
    }

    internal static void ValidateSources(List<PackageFile> sources)
    {
        string root = Path.GetFullPath("ai");
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in new[] { "numerforge_ai.py", "numerforge-ai.spec", "build_package.py", "pyproject.toml", "uv.lock" })
            expected.Add(Inside(root, name));
        foreach (string directory in new[] { "agent", "mcp-server", "rag" })
            foreach (string file in Directory.GetFiles(Path.Combine(root, directory), "*.py", SearchOption.AllDirectories))
            {
                var parts = Path.GetRelativePath(root, file).Replace('\\', '/').Split('/');
                if (!Path.GetFileName(file).StartsWith("test_", StringComparison.Ordinal)
                    && !parts.Contains("tests") && !parts.Contains("__pycache__")) expected.Add(Path.GetFullPath(file));
            }
        if (sources == null || sources.Count != expected.Count) throw new InvalidDataException("AI source receipt is missing or incomplete.");
        foreach (var entry in sources)
        {
            string file = Inside(root, entry.path);
            if (!expected.Remove(file) || !File.Exists(file) || new FileInfo(file).Length != entry.size || Hash(file) != entry.sha256)
                throw new InvalidDataException("AI runtime source/package is stale or duplicated: " + entry.path);
        }
    }

    private static string Inside(string folder, string relative)
    {
        if (string.IsNullOrEmpty(relative) || Path.IsPathRooted(relative)) throw new InvalidDataException("Invalid manifest path.");
        string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(root, relative));
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Package path escapes output directory.");
        return path;
    }

    private static string Hash(string file)
    {
        using var hash = SHA256.Create();
        using var stream = File.OpenRead(file);
        return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
#endif
