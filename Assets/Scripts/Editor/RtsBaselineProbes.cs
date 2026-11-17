#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// V00 diagnostic: reproduces the modern-RTS plan §2 static findings in a live solo Small match and records
/// observations (not pass/fail). Mutates the running match; use a throwaway Play session.
/// Usage in Play Mode: RtsBaselineProbes.Start("evaluation/modern_rts/V00/probes.json")
/// </summary>
public static class RtsBaselineProbes
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static IEnumerator routine;
    private static int lastFrame;
    private static float waitUntil;

    [Serializable] public class Slots { public string formation, anchor; public int units, aiDuplicateTiles, manualDuplicateTiles; }
    [Serializable] public class Latency { public int units, pathed, maxFrames, p50Frames, p95Frames; public float maxMs, p95Ms; }
    [Serializable] public class Timing { public string name; public int samples, registeredUnits; public double p50Ms, p95Ms, maxMs; }
    [Serializable]
    public class Report
    {
        public string utc, unity, ssot, preset; public int gridX, gridY;
        public bool markFogDirtyHasCallers;
        public float aiSpeedSet, aiSpeedAfterHostMove, aiSpeedAfterHostMoveWithSpeed;
        public List<Slots> slots = new List<Slots>();
        public bool hiddenBuildingLastSeen, hiddenBuildingTileVisible, hiddenBuildingRendered;
        public string hiddenStageBefore, hiddenStageAfterDamage, hiddenStageShown; public bool hiddenModelChangedUnseen;
        public bool resourceFound; public int resourceLive, resourceDtoAmount; public bool resourceDtoExplored, resourceDtoLeaksLiveAmount;
        public float blindAttackDistanceToCentre; public bool blindAttackCentreVisible; public int blindAttackHpBefore, blindAttackHpAfter, blindAttackDamageWhileHidden;
        public List<Latency> latency = new List<Latency>();
        public List<Timing> fogCpu = new List<Timing>();
        public string notes = "";
    }

    public static void Start(string output)
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Enter Play Mode first.");
        if (RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
        {
            LobbyNetworkUI.SelectedPresetId = MapPresetId.Small_1v1; LobbyNetworkUI.SelectedSeed = 1001;
            RTSNetworkManager.Instance.ConfigureSolo();
            RTSNetworkManager.Instance.StartSoloMatch(false);
        }
        routine = Run(Path.GetFullPath(output)); lastFrame = -1; waitUntil = 0;
        EditorApplication.update -= Step; EditorApplication.update += Step;
    }

    // One MoveNext per rendered frame; a float yield waits that many realtime seconds.
    private static void Step()
    {
        if (!Application.isPlaying) { EditorApplication.update -= Step; Debug.LogError("[V00] FAIL Play Mode ended"); return; }
        if (Time.frameCount == lastFrame || Time.realtimeSinceStartup < waitUntil) return;
        lastFrame = Time.frameCount;
        bool more;
        try { more = routine.MoveNext(); }
        catch (Exception e) { EditorApplication.update -= Step; Debug.LogError("[V00] FAIL " + e); return; }
        if (!more) { EditorApplication.update -= Step; return; }
        if (routine.Current is float s) waitUntil = Time.realtimeSinceStartup + s;
    }

    private static T Get<T>(object o, string name) => (T)(o.GetType().GetField(name, Any) ?? typeof(Unit).GetField(name, Any)).GetValue(o);

    private static IEnumerator Run(string output)
    {
        yield return 1f;
        var r = new Report { utc = DateTime.UtcNow.ToString("o"), unity = Application.unityVersion, ssot = GameData.ContentFingerprint,
            preset = LobbyNetworkUI.SelectedPresetId.ToString(), gridX = GridManager.Instance.gridSizeX, gridY = GridManager.Instance.gridSizeY };
        var fog = FogOfWarManager.Instance;
        var net = NetworkedActionRequest.Instance;
        var home = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player1");
        var enemy = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player2");
        Vector3 rally = home.transform.position + (enemy.transform.position - home.transform.position).normalized * 10f;
        var spawned = new List<Unit>();
        Unit Spawn(UnitType t, Vector3 p, string team = "Player1")
        {
            var u = Unit.Create(t, team, p); u.unitId = "V00_" + spawned.Count; u.holdGround = true; spawned.Add(u); return u;
        }

        // 1. MarkFogDirty callers (static scan of authored scripts).
        r.markFogDirtyHasCallers = Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith("FogOfWarManager.cs") && !f.EndsWith("RtsBaselineProbes.cs"))
            .Any(f => File.ReadAllText(f).Contains("MarkFogDirty"));

        // 2. AI MOVE_GROUP sets formationMoveSpeed, then the host move call without a speed resets it.
        var probe = Spawn(UnitType.Spearman, rally);
        yield return null;
        probe.formationMoveSpeed = r.aiSpeedSet = 1f;
        net.ExecuteHostMoveValidation("Player1", probe.unitId, rally + Vector3.right * 3);
        r.aiSpeedAfterHostMove = probe.formationMoveSpeed ?? -1f;
        net.ExecuteHostMoveValidation("Player1", probe.unitId, rally + Vector3.right * 3, false, 1f);
        r.aiSpeedAfterHostMoveWithSpeed = probe.formationMoveSpeed ?? -1f;

        // 3. Slot uniqueness: AI path (AdjustTargetForObstacles only) vs manual ClaimUniqueWalkableTile.
        var types = new[] { UnitType.Spearman, UnitType.Archer, UnitType.Cavalry, UnitType.NumericAdept, UnitType.Siege };
        var army = new List<Unit>();
        for (int i = 0; i < 40; i++) army.Add(Spawn(types[i % types.Length], home.transform.position + new Vector3(i % 10 - 5, 0, -8 - i / 10) * 1.5f));
        yield return null;
        var claim = typeof(SelectionManager).GetMethod("ClaimUniqueWalkableTile", Any);
        int gx = GridManager.Instance.gridSizeX, gy = GridManager.Instance.gridSizeY; float cell = GridManager.Instance.nodeRadius * 2f;
        foreach (var (anchorName, anchor) in new[] { ("open", rally), ("buildingEdge", home.transform.position) })
        foreach (FormationType f in new[] { FormationType.Line, FormationType.Box, FormationType.Battle, FormationType.Flank })
        {
            int region = SelectionManager.WalkableRegionAt(anchor);
            var plan = SelectionManager.PlanFormation(army, f, anchor, Vector3.forward);
            var ai = plan.Select(p => CoordinateUtility.WorldToGrid(SelectionManager.AdjustTargetForObstacles(p.pos, region), gx, gy, cell)).ToList();
            var claimed = new HashSet<Vector2Int>();
            var manual = plan.Select(p => CoordinateUtility.WorldToGrid((Vector3)claim.Invoke(null, new object[] { p.pos, claimed, region, null }), gx, gy, cell)).ToList();
            r.slots.Add(new Slots { formation = f.ToString(), anchor = anchorName, units = plan.Count,
                aiDuplicateTiles = ai.Count - ai.Distinct().Count(), manualDuplicateTiles = manual.Count - manual.Distinct().Count() });
        }

        // 4. Hidden building memory: see the enemy TC, lose sight, damage it on the host.
        var scout = Spawn(UnitType.Scout, enemy.transform.position + (home.transform.position - enemy.transform.position).normalized * 7f);
        yield return 1f;
        r.hiddenBuildingLastSeen = fog.LastSeenBuildings("Player1").ContainsKey(enemy.buildingId);
        scout.transform.position = rally;
        yield return 1f;
        r.hiddenBuildingTileVisible = fog.IsTileVisible("Player1", enemy.transform.position);
        r.hiddenStageBefore = BuildingStageView.StageOf(enemy).ToString();
        int enemyHp = enemy.currentHealth;
        enemy.currentHealth = Mathf.Max(1, enemy.maxHealth * 3 / 10); // as if the opponent's raid landed out of our sight
        yield return 0.5f;
        r.hiddenStageAfterDamage = BuildingStageView.StageOf(enemy).ToString();
        var view = enemy.GetComponent<BuildingStageView>();
        r.hiddenStageShown = view != null ? ((BuildingStage)Get<int>(view, "shown")).ToString() : "no view";
        r.hiddenBuildingRendered = enemy.GetComponentsInChildren<Renderer>().Any(x => x.enabled && x.gameObject.activeInHierarchy);
        r.hiddenModelChangedUnseen = !r.hiddenBuildingTileVisible && r.hiddenBuildingRendered && r.hiddenStageShown == r.hiddenStageAfterDamage && r.hiddenStageAfterDamage != r.hiddenStageBefore;
        enemy.currentHealth = enemyHp;

        // 5. Resource stock freshness: an explored-but-unseen node's DTO amount after a hidden change.
        var node = FogOfWarManager.RegisteredResources.FirstOrDefault(n => n != null && !n.IsDepleted
            && VisibilityService.IsPositionExplored("Player1", n.transform.position) && !fog.IsTileVisible("Player1", n.transform.position));
        r.resourceFound = node != null;
        if (node != null)
        {
            int before = node.amountRemaining; node.amountRemaining = Mathf.Max(1, before - 137); r.resourceLive = node.amountRemaining;
            var dtos = (IList)typeof(UnityLiveStateBridge).GetMethod("BuildLiveResourceNodeDtos", Any).Invoke(UnityLiveStateBridge.Instance, new object[] { "Player1" });
            foreach (var d in dtos)
                if (Get<string>(d, "node_name") == node.name)
                { r.resourceDtoAmount = Get<int>(d, "amount_remaining"); r.resourceDtoExplored = Get<bool>(d, "explored"); }
            r.resourceDtoLeaksLiveAmount = r.resourceDtoExplored && r.resourceDtoAmount == r.resourceLive;
            node.amountRemaining = before;
        }

        // 6. Blind building attack: a Siege at range from the footprint edge, the TC centre outside its sight.
        Vector3 edge = Building.FootprintBounds(enemy.buildingType, enemy.transform.position).ClosestPoint(rally);
        var siege = Spawn(UnitType.Siege, Vector3.MoveTowards(edge, rally, 5.5f));
        yield return 1f;
        r.blindAttackDistanceToCentre = Vector3.Distance(Flat(siege.transform.position), Flat(enemy.transform.position));
        r.blindAttackHpBefore = enemy.currentHealth;
        siege.AttackBuilding(enemy);
        int last = enemy.currentHealth;
        float end = Time.realtimeSinceStartup + 8f;
        while (Time.realtimeSinceStartup < end)
        {
            bool visible = fog.IsTileVisible("Player1", enemy.transform.position);
            if (enemy.currentHealth < last && !visible) r.blindAttackDamageWhileHidden += last - enemy.currentHealth;
            last = enemy.currentHealth;
            r.blindAttackCentreVisible |= visible;
            yield return null;
        }
        r.blindAttackHpAfter = enemy.currentHealth;
        enemy.currentHealth = enemyHp;
        siege.attackTargetBuilding = null;

        // 7. First-path latency for 40 and 200 units ordered in one frame (current Unit 8/frame budget).
        foreach (int n in new[] { 40, 200 })
        {
            while (army.Count < n) army.Add(Spawn(types[army.Count % types.Length], home.transform.position + new Vector3(army.Count % 20 - 10, 0, -8 - army.Count / 20) * 1.2f));
            yield return 1f;
            var group = army.Take(n).Where(u => u != null && !u.IsDead).ToList();
            var plan = SelectionManager.PlanFormation(group, FormationType.Box, rally + Vector3.forward * (n == 40 ? 6 : -6), Vector3.forward);
            int startFrame = Time.frameCount; float startTime = Time.realtimeSinceStartup;
            foreach (var (u, slot) in plan) u.MoveTo(slot);
            var frames = new Dictionary<Unit, (int f, float ms)>();
            while (frames.Count < group.Count && Time.frameCount - startFrame < 600)
            {
                foreach (var u in group)
                    if (!frames.ContainsKey(u) && Get<List<Vector3>>(u, "currentPath") != null)
                        frames[u] = (Time.frameCount - startFrame, (Time.realtimeSinceStartup - startTime) * 1000f);
                yield return null;
            }
            var fs = frames.Values.Select(v => v.f).OrderBy(v => v).ToList();
            var ms = frames.Values.Select(v => v.ms).OrderBy(v => v).ToList();
            r.latency.Add(new Latency { units = group.Count, pathed = fs.Count, p50Frames = Pick(fs, .5), p95Frames = Pick(fs, .95),
                maxFrames = fs.Count > 0 ? fs[fs.Count - 1] : -1, p95Ms = ms.Count > 0 ? ms[(int)Math.Ceiling(.95 * ms.Count) - 1] : -1, maxMs = ms.Count > 0 ? ms[ms.Count - 1] : -1 });
            yield return 3f;
        }

        // 8. Fog logic CPU per 10 Hz update (both teams + last-seen + entity visibility), current registered load.
        var calls = new (string name, Action call)[]
        {
            ("UpdateFogForTeam x2", () => { Invoke(fog, "UpdateFogForTeam", "Player1", Get<object>(fog, "player1Fog")); Invoke(fog, "UpdateFogForTeam", "Player2", Get<object>(fog, "player2Fog")); }),
            ("UpdateLastSeen x2 + ApplyEntityVisibility", () => { Invoke(fog, "UpdateLastSeen", "Player1", Get<object>(fog, "lastSeenP1")); Invoke(fog, "UpdateLastSeen", "Player2", Get<object>(fog, "lastSeenP2")); Invoke(fog, "ApplyEntityVisibility"); }),
        };
        foreach (var (name, call) in calls)
        {
            var samples = new List<double>();
            for (int i = 0; i < 60; i++) { var sw = Stopwatch.StartNew(); call(); samples.Add(sw.Elapsed.TotalMilliseconds); if (i % 6 == 5) yield return null; }
            samples.Sort();
            r.fogCpu.Add(new Timing { name = name, samples = samples.Count, registeredUnits = FogOfWarManager.RegisteredUnits.Count,
                p50Ms = VisualBenchmark.Quantile(samples, .5), p95Ms = VisualBenchmark.Quantile(samples, .95), maxMs = samples[samples.Count - 1] });
        }

        r.notes = "Editor Play Mode timings include editor overhead; fog CPU excludes mask upload/render. Probe units are diagnostic spawns, not earned population.";
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        File.WriteAllText(output, JsonUtility.ToJson(r, true));
        Debug.Log("[V00] complete " + output);
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
    private static int Pick(List<int> sorted, double q) => sorted.Count == 0 ? -1 : sorted[Math.Max(0, (int)Math.Ceiling(q * sorted.Count) - 1)];
    private static void Invoke(object o, string name, params object[] args) => o.GetType().GetMethod(name, Any).Invoke(o, args);
}
#endif
