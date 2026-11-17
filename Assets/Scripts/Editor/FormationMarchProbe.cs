using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>NAV-05 live measurement: a mixed 24-unit group in Line walks three legs on Small 1v1 seed 1001 (straight,
/// a right-angle turn, round the town centre). Per leg: slot error while marching, stop-and-go of the anchor, time
/// and slot error at arrival, and 3 s later (a formation that holds its shape). Play Mode; writes JSON.</summary>
public static class FormationMarchProbe
{
    [Serializable] public class Leg
    {
        public string name; public int members, marchMembers; public float seconds, meanSlotErr, p90SlotErr, fullPaceShare;
        public int anchorStops; public float arriveMeanErr, arriveMaxErr, heldMeanErr, heldMaxErr, minGap; public int notIdle; public string midDump, endDump;
        public float targetWaterDist, maxStep; public int yJumps;
    }
    [Serializable] public class Report { public string utc, label; public List<Leg> legs = new List<Leg>(); }

    private static IEnumerator routine;
    private static float waitUntil;
    private static int lastFrame;

    public static void Start(string label, string output)
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Enter Play Mode first.");
        if (RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
        {
            LobbyNetworkUI.SelectedPresetId = MapPresetId.Small_1v1; LobbyNetworkUI.SelectedSeed = 1001;
            RTSNetworkManager.Instance.ConfigureSolo();
            RTSNetworkManager.Instance.StartSoloMatch(false);
        }
        routine = Run(label, Path.GetFullPath(output)); lastFrame = -1; waitUntil = 0;
        EditorApplication.update -= Step; EditorApplication.update += Step;
    }

    private static void Step()
    {
        if (!Application.isPlaying) { EditorApplication.update -= Step; Debug.LogError("[MarchProbe] FAIL Play Mode ended"); return; }
        if (Time.frameCount == lastFrame || Time.realtimeSinceStartup < waitUntil) return;
        lastFrame = Time.frameCount;
        bool more;
        try { more = routine.MoveNext(); }
        catch (Exception e) { EditorApplication.update -= Step; Debug.LogError("[MarchProbe] FAIL " + e); return; }
        if (!more) { EditorApplication.update -= Step; return; }
        if (routine.Current is float s) waitUntil = Time.realtimeSinceStartup + s;
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    private static float WaterDist(Vector3 p)
    {
        var gm = GridManager.Instance;
        float best = float.MaxValue;
        for (int x = 0; x < gm.gridSizeX; x++)
            for (int y = 0; y < gm.gridSizeY; y++)
            {
                var n = gm.GetNode(x, y);
                if (n != null && (n.terrainType == TerrainType.Water || n.terrainType == TerrainType.Bridge)) best = Mathf.Min(best, Flat(n.worldPosition, p));
            }
        return best;
    }

    /// <summary>The nearest point to want (2 m rings, up to 24 m) with walkable ground 8 m round it and 12 m from water/bridges.</summary>
    private static Vector3 OpenSpot(Vector3 want)
    {
        var gm = GridManager.Instance;
        bool Open(Vector3 p)
        {
            if (WaterDist(p) < 12f) return false;
            for (float dx = -8f; dx <= 8f; dx += 1f)
                for (float dz = -8f; dz <= 8f; dz += 1f)
                {
                    var n = gm.NodeFromWorldPoint(p + new Vector3(dx, 0f, dz));
                    if (n == null || !n.isWalkable) return false;
                }
            return true;
        }
        for (float r = 0f; r <= 24f; r += 2f)
            for (int k = 0; k < Mathf.Max(1, (int)(r * 3f)); k++)
            {
                float ang = k * Mathf.PI * 2f / Mathf.Max(1, (int)(r * 3f));
                Vector3 p = want + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r;
                if (Open(p)) return p;
            }
        return SelectionManager.AdjustTargetForObstacles(want);
    }

    private static IEnumerator Run(string label, string output)
    {
        yield return 2f;
        var report = new Report { utc = DateTime.UtcNow.ToString("o"), label = label };
        var gm = GridManager.Instance;
        var tc = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player1");
        Vector3 toCentre = -tc.transform.position; toCentre.y = 0f; toCentre.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, toCentre);
        Vector3 spawn = SelectionManager.AdjustTargetForObstacles(tc.transform.position + toCentre * 14f);

        var units = new List<Unit>();
        var types = new[] { UnitType.Spearman, UnitType.Archer, UnitType.Spearman, UnitType.Archer, UnitType.Cavalry, UnitType.Spearman };
        for (int i = 0; i < 24; i++)
        {
            Vector3 p = spawn + new Vector3((i % 6 - 2.5f) * 1.3f, 0f, (i / 6 - 1.5f) * 1.3f) + UnityEngine.Random.insideUnitSphere * 0.2f;
            units.Add(Unit.Create(types[i % types.Length], "Player1", SelectionManager.AdjustTargetForObstacles(p)));
        }
        yield return 1.5f;

        // Open legs keep 12 m from water and bridges (a cramped deck is its own leg); the last crosses the bridge nearest the base.
        Vector3 a = OpenSpot(spawn + side * 30f);
        Vector3 b = OpenSpot(a + toCentre * 24f);
        Vector3 c = SelectionManager.AdjustTargetForObstacles(tc.transform.position - toCentre * 14f);
        var bridge = BridgeCrossing.ActiveBridges.OrderBy(x => Flat((x.southPos + x.northPos) * 0.5f, spawn)).First();
        bool southNear = Flat(bridge.southPos, spawn) < Flat(bridge.northPos, spawn);
        Vector3 far = southNear ? bridge.northPos : bridge.southPos, near = southNear ? bridge.southPos : bridge.northPos;
        Vector3 d = SelectionManager.AdjustTargetForObstacles(far + (far - near).normalized * 10f);
        foreach (var (name, target) in new[] { ("open", a), ("openTurn", b), ("roundTownCentre", c), ("bridge", d) })
        {
            var leg = new Leg { name = name, members = units.Count, targetWaterDist = WaterDist(target) };
            var lastPos = units.ToDictionary(u => u, u => u.transform.position);
            var ids = units.Select(u => u.unitId).ToList();
            var plan = SelectionManager.PlanGroupMove(units, FormationType.Line, target, Vector3.zero, out float? speed);
            var slotOf = plan.ToDictionary(p => p.unit, p => p.pos);
            NetworkedActionRequest.Instance.ExecuteHostGroupMoveValidation("Player1", ids, target, FormationType.Line, false);
            FormationMarch march = units.Select(u => u.march).FirstOrDefault(m => m != null);
            leg.marchMembers = march?.Count ?? 0;
            float t0 = Time.time, minGap = float.MaxValue;
            var errs = new List<float>();
            int marchFrames = 0, fullFrames = 0;
            bool moving = false, dumped = false;
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            string Dump(bool mid) => string.Join(" | ", units.Select(u => $"{u.unitType.ToString().Substring(0, 3)} {u.state} " +
                (mid ? $"inMarch={(u.march == march && march != null && march.Contains(u))} toSlot={(u.march == march && march != null && march.Contains(u) ? Flat(u.transform.position, march.SlotOf(u)) : -1f):F1} clear={typeof(Unit).GetField("marchLineClear", bf)?.GetValue(u)}"
                     : $"toPlan={Flat(u.transform.position, slotOf[u]):F1} hold={(typeof(Unit).GetField("holdSlot", bf)?.GetValue(u) is Vector3 h ? Flat(h, slotOf[u]).ToString("F1") : "-")}")));
            while (Time.time - t0 < 90f && units.Any(u => u.state != UnitState.Idle))
            {
                if (march != null && !march.Arrived && march.Progress > 0f)
                {
                    marchFrames++;
                    if (march.Pace >= 0.95f * speed.Value) fullFrames++;
                    if (march.Pace > 0.01f) moving = true;
                    else if (moving) { leg.anchorStops++; moving = false; }
                    if (Time.time - t0 > 3f)
                        foreach (var u in units) if (u.march == march && march.Contains(u)) errs.Add(Flat(u.transform.position, march.SlotOf(u)));
                }
                if (!dumped && Time.time - t0 > 10f) { dumped = true; leg.midDump = Dump(true) + (march != null ? $" || pace {march.Pace:F2} col {march.ColumnFiles}" : ""); }
                foreach (var u in units)
                {
                    Vector3 was = lastPos[u], now = u.transform.position;
                    leg.maxStep = Mathf.Max(leg.maxStep, Flat(was, now));
                    if (Mathf.Abs(now.y - was.y) > 0.12f) leg.yJumps++;
                    lastPos[u] = now;
                }
                for (int i = 0; i < units.Count; i++)
                    for (int j = i + 1; j < units.Count; j++) minGap = Mathf.Min(minGap, Flat(units[i].transform.position, units[j].transform.position));
                yield return null;
            }
            leg.seconds = Time.time - t0;
            leg.notIdle = units.Count(u => u.state != UnitState.Idle);
            foreach (var u in units.Where(u => u.state != UnitState.Idle))
                Debug.Log($"[MarchProbe] {label} {name} not idle: {u.unitType} {u.state} march={(u.march != null)} toSlot={Flat(u.transform.position, slotOf[u]):F1}");
            errs.Sort();
            leg.meanSlotErr = errs.Count > 0 ? errs.Average() : 0f;
            leg.p90SlotErr = errs.Count > 0 ? errs[(int)(errs.Count * 0.9f)] : 0f;
            leg.fullPaceShare = marchFrames > 0 ? fullFrames / (float)marchFrames : 0f;
            leg.minGap = minGap;
            var arrive = units.Select(u => Flat(u.transform.position, slotOf[u])).ToList();
            leg.arriveMeanErr = arrive.Average(); leg.arriveMaxErr = arrive.Max();
            yield return 3f;
            var held = units.Select(u => Flat(u.transform.position, slotOf[u])).ToList();
            leg.heldMeanErr = held.Average(); leg.heldMaxErr = held.Max();
            leg.endDump = Dump(false);
            report.legs.Add(leg);
            Debug.Log($"[MarchProbe] {label} {name}: {JsonUtility.ToJson(leg)}");
        }
        foreach (var u in units) if (u != null) UnityEngine.Object.Destroy(u.gameObject);
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
        Debug.Log($"[MarchProbe] DONE {output}");
    }
}
