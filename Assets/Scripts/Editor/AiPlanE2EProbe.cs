using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Offline AI-plan end-to-end check: hand-made ActionPlans (no LLM, no cost) go through the same host path as an
/// approved plan (ExecutePlanOnHost), then each order is followed until the world shows it done. Play Mode.</summary>
public static class AiPlanE2EProbe
{
    private static IEnumerator routine;
    private static int lastFrame;
    public static readonly List<string> Log = new List<string>();

    public static void Start()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Enter Play Mode first.");
        if (RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
        {
            LobbyNetworkUI.SelectedPresetId = MapPresetId.Small_1v1; LobbyNetworkUI.SelectedSeed = 1001;
            RTSNetworkManager.Instance.ConfigureSolo();
            RTSNetworkManager.Instance.StartSoloMatch(false);
        }
        Log.Clear();
        routine = Run(); lastFrame = -1;
        EditorApplication.update -= Step; EditorApplication.update += Step;
    }

    private static void Step()
    {
        if (!Application.isPlaying) { EditorApplication.update -= Step; return; }
        if (Time.frameCount == lastFrame) return;
        lastFrame = Time.frameCount;
        try { if (!routine.MoveNext()) EditorApplication.update -= Step; }
        catch (Exception e) { EditorApplication.update -= Step; Note("FAIL exception " + e.Message); Debug.LogError(e); }
    }

    private static void Note(string s) { Log.Add($"{Time.time:F0} {s}"); Debug.Log("[AiE2E] " + s); }
    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    private const string Team = "Player1";

    private static Vector2Int TileOf(Vector3 p) { var n = GridManager.Instance.NodeFromWorldPoint(p); return new Vector2Int(n.gridX, n.gridY); }
    private static Vector3 WorldOf(Vector2Int t) => GridManager.Instance.GetNode(t.x, t.y).worldPosition;

    private static bool Exec(string label, params ActionData[] actions)
    {
        var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), summary = "e2e " + label, actions = actions.ToList() };
        bool ok = AiCommanderPanel.ExecutePlanOnHost(plan, Team, out string reason, out string report);
        Note($"{label}: executed={ok} report={report} {(ok ? "" : "reason=" + reason)}");
        return ok;
    }

    private static Vector2Int FreeTile(BuildingType type, Vector3 near, int min, int max) =>
        BuildingPlacementManager.ValidTilesAround(type, Team, TileOf(near), max, min).First();

    private static IEnumerator Wait(float s) { float t = Time.time + s; while (Time.time < t) yield return null; }

    private static IEnumerator Run()
    {
        yield return Wait(2f);
        var eco = PlayerEconomy.Instance.GetEconomy(Team);
        eco.food = eco.wood = eco.gold = 5000; eco.numberEssence = 500; eco.currentAge = 3; eco.maxPopulation = 200;
        var tc = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == Team);
        Vector3 home = tc.transform.position;
        var temp = new List<UnityEngine.Object>();
        var barracks = Building.Create(BuildingType.Barracks, Team, WorldOf(FreeTile(BuildingType.Barracks, home, 6, 14))); temp.Add(barracks.gameObject);
        var academy = Building.Create(BuildingType.Academy, Team, WorldOf(FreeTile(BuildingType.Academy, home, 6, 16))); temp.Add(academy.gameObject);
        yield return Wait(1f);
        int pass = 0, fail = 0;
        void Verdict(string what, bool ok, string detail) { if (ok) pass++; else fail++; Note($"{(ok ? "PASS" : "FAIL")} {what} {detail}"); }

        // 1. TRAIN_UNIT with a destination: units come out, walk there and stop.
        Vector2Int rally = TileOf(SelectionManager.AdjustTargetForObstacles(home + (barracks.transform.position - home).normalized * 14f));
        int trainedBefore = AiRequestRouter.HostTrainingReceipts(Team).Length;
        if (Exec("train", new ActionData { actionType = "TRAIN_UNIT", unitType = "Spearman", count = 3, targetTile = rally }))
        {
            float end = Time.time + 120f;
            AiRequestRouter.TrainingReceipt[] mine = null;
            while (Time.time < end)
            {
                mine = AiRequestRouter.HostTrainingReceipts(Team).Skip(trainedBefore).ToArray();
                if (mine.Length == 3 && mine.All(r => r.State == AiRequestRouter.TrainingState.Completed))
                {
                    var us = mine.Select(r => FogOfWarManager.RegisteredUnits.FirstOrDefault(u => u != null && u.unitId == r.UnitId)).ToList();
                    if (us.All(u => u != null && u.state == UnitState.Idle && u.march == null)) break;
                }
                yield return null;
            }
            var units = mine.Select(r => FogOfWarManager.RegisteredUnits.FirstOrDefault(u => u != null && u.unitId == r.UnitId)).ToList();
            float worst = units.Where(u => u != null).Select(u => Flat(u.transform.position, WorldOf(rally))).DefaultIfEmpty(99f).Max();
            Verdict("train", mine.Length == 3 && mine.All(r => r.State == AiRequestRouter.TrainingState.Completed) && units.All(u => u != null && u.state == UnitState.Idle) && worst < 4f,
                $"receipts={string.Join(",", mine.Select(r => r.State))} states={string.Join(",", units.Select(u => u?.state.ToString() ?? "null"))} worstFromRally={worst:F1}m");
            temp.AddRange(units.Where(u => u != null).Select(u => (UnityEngine.Object)u.gameObject));
        }
        else fail++;

        // 2. BUILD: a worker walks there, builds it to full HP and the receipt completes.
        foreach (var type in new[] { BuildingType.House, BuildingType.Wall, BuildingType.GatheringCamp })
        {
            var tile = FreeTile(type, home, 7, 18);
            int before = AiRequestRouter.HostConstructionReceipts(Team).Length;
            if (!Exec("build " + type, new ActionData { actionType = "BUILD", buildingType = type.ToString(), targetTile = tile })) { fail++; continue; }
            var receipt = AiRequestRouter.HostConstructionReceipts(Team).Skip(before).FirstOrDefault();
            float t0 = Time.time, end = t0 + 150f;
            while (Time.time < end && receipt != null && receipt.State == AiRequestRouter.ConstructionState.Started) yield return null;
            var built = receipt?.BuildingId == null ? null : FogOfWarManager.RegisteredBuildings.FirstOrDefault(b => b != null && b.buildingId == receipt.BuildingId);
            Verdict("build " + type, receipt != null && receipt.State == AiRequestRouter.ConstructionState.Completed && built != null && built.currentHealth == built.maxHealth && !built.IsUnderConstruction,
                $"state={receipt?.State} hp={built?.currentHealth}/{built?.maxHealth} seconds={Time.time - t0:F0}");
            if (built != null) temp.Add(built.gameObject);
        }

        // 3. MOVE_GROUP: every listed unit reaches the target and stands; no one is left behind or wandering.
        var movers = new List<Unit>();
        Vector3 from = SelectionManager.AdjustTargetForObstacles(home + Vector3.forward * 8f);
        for (int i = 0; i < 8; i++)
        {
            var u = Unit.Create(i % 2 == 0 ? UnitType.Spearman : UnitType.Archer, Team, SelectionManager.AdjustTargetForObstacles(from + new Vector3(i % 4, 0f, i / 4)));
            u.unitId = Guid.NewGuid().ToString(); movers.Add(u); temp.Add(u.gameObject);
        }
        yield return Wait(1f);
        Vector2Int moveTile = TileOf(SelectionManager.AdjustTargetForObstacles(home + Vector3.right * 18f));
        if (Exec("move", new ActionData { actionType = "MOVE_GROUP", unitIds = movers.Select(u => u.unitId).ToList(), targetTile = moveTile }))
        {
            float t0 = Time.time, end = t0 + 60f;
            while (Time.time < end && movers.Any(u => u.state != UnitState.Idle || u.march != null)) yield return null;
            var d = movers.Select(u => Flat(u.transform.position, WorldOf(moveTile))).ToList();
            Verdict("move", movers.All(u => u.state == UnitState.Idle) && d.Max() < 7f,
                $"seconds={Time.time - t0:F0} states={string.Join(",", movers.Select(u => u.state).Distinct())} maxDist={d.Max():F1}m meanDist={d.Average():F1}m");
        }
        else fail++;

        // 4. RESEARCH: the Academy finishes it and the effect is recorded.
        var tech = GameData.Technologies.FirstOrDefault(x => PlayerEconomy.Instance.CanResearch(x.id, Team, out _));
        if (tech != null && Exec("research " + tech.id, new ActionData { actionType = "RESEARCH", technologyId = tech.id }))
        {
            float t0 = Time.time, end = t0 + 180f;
            while (Time.time < end && !eco.researched.Contains(tech.id) && !eco.researched.Contains(tech.name)) yield return null;
            Verdict("research", eco.researched.Contains(tech.id) || eco.researched.Contains(tech.name), $"tech={tech.id} seconds={Time.time - t0:F0}");
        }
        else { fail++; Note("FAIL research: no researchable technology or plan refused"); }

        // 5. CAST_OPERATION: an Adept in range applies it to the chosen own unit.
        var target = movers[0];
        var adept = Unit.Create(UnitType.NumericAdept, Team, SelectionManager.AdjustTargetForObstacles(target.transform.position + Vector3.back * 1.5f));
        adept.unitId = Guid.NewGuid().ToString(); temp.Add(adept.gameObject);
        yield return Wait(1f);
        int valueBefore = target.unitValue;
        if (Exec("cast ADD", new ActionData { actionType = "CAST_OPERATION", operationType = "ADD", targetUnitId = target.unitId, operationValue = 1 }))
        {
            yield return Wait(3f);
            Verdict("cast ADD", target.unitValue != valueBefore, $"value {valueBefore}->{target.unitValue}");
        }
        else fail++;

        foreach (var o in temp) if (o != null) UnityEngine.Object.Destroy(o);
        Note($"DONE pass={pass} fail={fail}");
    }
}
