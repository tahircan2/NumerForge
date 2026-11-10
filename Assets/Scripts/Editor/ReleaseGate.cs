using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

// RC01: one Edit Mode gate over the existing critical checks; writes a reviewable artefact and throws on any failure.
public static class ReleaseGate
{
    public const string ArtefactPath = "evaluation/release_gate/RC01/gate.json";

    [Serializable] public class CheckResult { public string name; public bool passed; public long ms; public string error; }
    [Serializable]
    public class Report
    {
        public string commit, unityVersion, gameDataFingerprint, aiPackageManifestSha256, utc;
        public string scope = "Edit Mode only. Excludes live Photon, real model responses and visual acceptance.";
        public bool workingTreeDirty, compileClean, passed;
        public int aiPackageFiles;
        public List<CheckResult> checks = new List<CheckResult>();
    }

    static readonly (string name, Action run)[] Checks =
    {
        ("GameDataCompatibility", GameDataCompatibilityChecks.Run),
        ("PlanApproval", PlanApprovalChecks.Run),
        ("AtomicPlan", AtomicPlanChecks.Run),
        ("NetworkReplica", NetworkReplicaChecks.Run),
        ("SoloEntry", SoloEntryChecks.Run),
        ("Language", LanguageChecks.Run),
        ("Modules", () => ModuleChecks.Run()),
        ("Farm", () => FarmChecks.Run()),
        ("PlayerInformation", PlayerInformationChecks.Run),
        ("BotTempo", BotTempoChecks.Run),
        ("ObjectiveBot", ObjectiveBotChecks.Run),
        ("MapFairness", MapFairnessGate),
        ("AiPackage", AiPackageChecks.Run),
        ("AiServiceLifecycle", AiServiceLifecycleChecks.Run),
        ("Pathfinding", () => Require(PathfindingSelfCheckRunner.RunAllTests())),
        ("MapCore", () => Require(MapCoreTestRunner.RunAllTests())),
        ("MapAiSecurity", () => InEmptyScene(() => Require(MapAiSecurityTestRunner.RunAllTests()))),
    };

    // Both starts must hold identical packages (food/wood/gold access parity) and near-identical centre/bridge access on every sampled seed.
    static void MapFairnessGate()
    {
        var m = FullFairnessMatrixRunner.EvaluatePreset(MapPresetId.Small_1v1, 24);
        if (m.passedCount != m.seedCount) throw new Exception($"Fairness validator rejected {m.seedCount - m.passedCount} of {m.seedCount} seeds.");
        if (m.starterPackageParity.min < 0.999f || m.foodAccessParity.min < 0.999f || m.woodAccessParity.min < 0.999f || m.goldAccessParity.min < 0.999f)
            throw new Exception("Starting resource parity below 0.999: " + m.starterPackageParity);
        if (m.centerAccessParity.min < 0.93f || m.bridgeAccessParity.min < 0.93f || m.opponentDistanceParity.min < 0.99f)
            throw new Exception($"Centre/bridge/distance parity too low: {m.centerAccessParity} / {m.bridgeAccessParity} / {m.opponentDistanceParity}");
    }

    static void Require(bool passed) { if (!passed) throw new Exception("Runner reported failures; see console."); }

    // The map runner generates a world into whatever GridManager is open; keep that out of the user's scenes.
    static void InEmptyScene(Action run)
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save open scenes before the release gate.");
        var setup = EditorSceneManager.GetSceneManagerSetup();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        try { run(); }
        finally { if (setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup); }
    }

    [MenuItem("Tools/CSE377/Checks/RC01 Release Gate")]
    public static string Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run the release gate outside Play Mode.");
        var report = new Report
        {
            commit = Git("rev-parse HEAD"),
            workingTreeDirty = Git("status --porcelain --untracked-files=no").Length > 0,
            unityVersion = Application.unityVersion,
            gameDataFingerprint = GameData.ContentFingerprint,
            compileClean = !EditorUtility.scriptCompilationFailed,
            utc = DateTime.UtcNow.ToString("o"),
        };
        try
        {
            report.aiPackageFiles = AiPackageBuildStep.ValidatePackage(AiPackageBuildStep.Source, true).files.Count;
            report.aiPackageManifestSha256 = Sha256(Path.Combine(AiPackageBuildStep.Source, AiPackageBuildStep.ManifestName));
        }
        catch (Exception ex) { report.checks.Add(new CheckResult { name = "AiPackageManifest", error = ex.Message }); }

        foreach (var (name, run) in Checks)
        {
            var timer = Stopwatch.StartNew();
            var result = new CheckResult { name = name };
            try { run(); result.passed = true; }
            catch (Exception ex) { result.error = (ex.InnerException ?? ex).Message; }
            result.ms = timer.ElapsedMilliseconds;
            report.checks.Add(result);
        }

        report.passed = report.compileClean && report.checks.TrueForAll(c => c.passed);
        Directory.CreateDirectory(Path.GetDirectoryName(ArtefactPath));
        File.WriteAllText(ArtefactPath, JsonUtility.ToJson(report, true));
        string failed = string.Join(", ", report.checks.FindAll(c => !c.passed).ConvertAll(c => c.name));
        string summary = $"[ReleaseGate] {(report.passed ? "PASS" : "FAIL")} {report.checks.Count} checks, compileClean={report.compileClean}"
            + (failed.Length > 0 ? $", failed: {failed}" : "") + $" -> {ArtefactPath}";
        if (!report.passed) throw new Exception(summary);
        Debug.Log(summary);
        return summary;
    }

    static string Sha256(string file)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(file);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    static string Git(string args)
    {
        try
        {
            using var git = Process.Start(new ProcessStartInfo("git", args)
                { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            string output = git.StandardOutput.ReadToEnd().Trim();
            git.WaitForExit();
            return output;
        }
        catch (Exception ex) { return "unavailable: " + ex.Message; }
    }
}
