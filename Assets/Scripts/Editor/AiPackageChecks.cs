using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

public static class AiPackageChecks
{
    [MenuItem("Tools/CSE377/Checks/AI Release Package")]
    public static void Run()
    {
        string root = Path.GetFullPath(Path.Combine("scratch", "package-check-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        string exe = Path.Combine(root, "numerforge-ai.exe");
        string manifest = Path.Combine(root, AiPackageBuildStep.ManifestName);
        void Reject(string message)
        {
            try { AiPackageBuildStep.ValidatePackage(root, false); }
            catch (BuildFailedException) { return; }
            throw new InvalidOperationException(message);
        }
        try
        {
            Reject("Missing package must fail.");
            File.WriteAllText(exe, "fixture");
            Reject("Missing manifest must fail.");
            File.WriteAllText(manifest, "{\"version\":2,\"files\":[{\"path\":\"../outside\",\"size\":7,\"sha256\":\"bad\"}]}");
            Reject("Traversal must fail.");
            File.WriteAllText(manifest, "{\"version\":2,\"files\":[{\"path\":\"numerforge-ai.exe\",\"size\":7,\"sha256\":\"bad\"}]}");
            Reject("Tampered hash must fail.");
            var current = AiPackageBuildStep.ValidatePackage(AiPackageBuildStep.Source, true);
            void RejectSources(System.Collections.Generic.List<AiPackageBuildStep.PackageFile> sources)
            {
                try { AiPackageBuildStep.ValidateSources(sources); }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException("Missing, stale, duplicate or escaped source receipt must fail.");
            }
            RejectSources(null);
            var entries = new System.Collections.Generic.List<AiPackageBuildStep.PackageFile>(current.sources);
            entries.RemoveAt(0);
            RejectSources(entries);
            entries = new System.Collections.Generic.List<AiPackageBuildStep.PackageFile>(current.sources);
            entries[0] = new AiPackageBuildStep.PackageFile { path = entries[0].path, size = entries[0].size, sha256 = "bad" };
            RejectSources(entries);
            entries[0] = current.sources[1];
            RejectSources(entries);
            entries[0] = new AiPackageBuildStep.PackageFile { path = "../outside.py" };
            RejectSources(entries);
            Debug.Log("[AiPackageChecks] PASS: missing package/manifest, path traversal, tampering and current Windows package.");
        }
        finally
        {
            // Delete only the three exact files this fixture owns; no recursive directory cleanup.
            if (File.Exists(exe)) File.Delete(exe);
            if (File.Exists(manifest)) File.Delete(manifest);
            Directory.Delete(root);
        }
    }
}
