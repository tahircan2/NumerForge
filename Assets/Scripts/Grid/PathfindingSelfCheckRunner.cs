#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// F2 acceptance test (docs/KAPSAMLI_EKSIK_GIDERME_PLANI_v1.md 2.3 "Doğruluk"): AStarCore's result
/// must match a brute-force Dijkstra reference on random grids, never corner-cut a diagonal move,
/// and always fall back to the closest reachable cell for an unreachable target instead of failing.
/// Pure data test — no scene/GridManager dependency, so it can run standalone via ContextMenu or
/// execute_code.
/// </summary>
public class PathfindingSelfCheckRunner : MonoBehaviour
{
    [ContextMenu("Run A* Self-Check")]
    public static bool RunAllTests()
    {
        Debug.Log("<b><color=#00FFAA>[PathfindingSelfCheckRunner]</color> Starting A* correctness self-check...</b>");
        int passed = 0, failed = 0;
        void Assert(bool condition, string testName)
        {
            if (condition) { passed++; }
            else { failed++; Debug.LogError($"<color=#FF0000>✘ FAIL:</color> {testName}"); }
        }

        var rng = new System.Random(1337);
        const int gridCount = 40;
        const int size = 20;

        for (int g = 0; g < gridCount; g++)
        {
            bool[,] walkable = new bool[size, size];
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    walkable[x, y] = rng.NextDouble() > 0.28; // ~28% obstacle density

            bool IsWalkable(int x, int y) => x >= 0 && x < size && y >= 0 && y < size && walkable[x, y];
            float CostMult(int x, int y) => 1f;

            Vector2Int start = RandomWalkableTile(rng, size, walkable);
            Vector2Int target = RandomWalkableTile(rng, size, walkable);
            if (start == target) continue;

            var buf = new AStarCore.Buffers(size, size);
            var tilePath = new List<Vector2Int>();
            var result = AStarCore.FindPath(buf, size, size, start.x, start.y, target.x, target.y,
                IsWalkable, CostMult, size * size, tilePath);

            float reference = DijkstraReference(walkable, size, start, target);

            if (reference < 0f)
            {
                if (HasAnyEscapeFromStart(walkable, size, start))
                {
                    // Target unreachable, but start isn't completely sealed off — AStarCore must
                    // still return a real, walkable fallback node reachable from start (P3/P4),
                    // never a hard failure with no path at all.
                    Assert(result.found && !result.exactTarget, $"Grid {g}: unreachable target falls back to nearest reachable node (found={result.found}, exactTarget={result.exactTarget})");
                    if (result.found)
                    {
                        Vector2Int fallback = tilePath[tilePath.Count - 1];
                        Assert(IsWalkable(fallback.x, fallback.y), $"Grid {g}: fallback node is walkable");
                        Assert(DijkstraReference(walkable, size, start, fallback) >= 0f, $"Grid {g}: fallback node is actually reachable from start");
                    }
                }
                else
                {
                    // Start is completely sealed in by obstacles/corner-cut rules — no fallback can
                    // exist, so AStarCore correctly reporting "not found" is the right answer here.
                    Assert(!result.found, $"Grid {g}: start fully sealed in — correctly reports no path at all");
                }
            }
            else
            {
                Assert(result.found && result.exactTarget, $"Grid {g}: reachable target is found exactly");
                if (result.found && result.exactTarget)
                {
                    Assert(Mathf.Abs(result.cost - reference) < 0.01f, $"Grid {g}: A* cost {result.cost:F2} matches Dijkstra reference {reference:F2}");
                }
            }

            // No diagonal corner-cutting anywhere along the returned path.
            bool cornerCutFound = false;
            for (int i = 1; i < tilePath.Count; i++)
            {
                Vector2Int a = tilePath[i - 1], b = tilePath[i];
                int dx = b.x - a.x, dy = b.y - a.y;
                if (dx != 0 && dy != 0 && (!IsWalkable(a.x + dx, a.y) || !IsWalkable(a.x, a.y + dy)))
                {
                    cornerCutFound = true;
                    break;
                }
            }
            Assert(!cornerCutFound, $"Grid {g}: path never cuts a diagonal corner");
        }

        // Terrain cost multipliers (PathCostPolicy values): the closed-set skip in AStarCore is only
        // optimal while the heuristic stays consistent, so check it against Dijkstra on weighted grids too.
        float[] terrainMults = { 1f, 1f, 1.1f, 1.2f, 1.25f, 1.4f };
        for (int g = 0; g < 20; g++)
        {
            bool[,] walkable = new bool[size, size];
            float[,] mult = new float[size, size];
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                {
                    walkable[x, y] = rng.NextDouble() > 0.2;
                    mult[x, y] = terrainMults[rng.Next(terrainMults.Length)];
                }

            bool IsWalkable(int x, int y) => x >= 0 && x < size && y >= 0 && y < size && walkable[x, y];
            float CostMult(int x, int y) => mult[x, y];

            Vector2Int start = RandomWalkableTile(rng, size, walkable);
            Vector2Int target = RandomWalkableTile(rng, size, walkable);
            if (start == target) continue;

            var result = AStarCore.FindPath(new AStarCore.Buffers(size, size), size, size, start.x, start.y, target.x, target.y,
                IsWalkable, CostMult, size * size, null);
            float reference = DijkstraReference(walkable, size, start, target, mult);
            if (reference < 0f)
                Assert(!result.exactTarget, $"Weighted grid {g}: unreachable target is not reported as reached");
            else
                Assert(result.exactTarget && Mathf.Abs(result.cost - reference) < 0.01f,
                    $"Weighted grid {g}: A* cost {result.cost:F3} matches Dijkstra reference {reference:F3}");
        }

        // Any-angle movement path: a straight line on open ground, and around a building every segment is
        // walkable with clearance and the route is no longer than the octile reference.
        {
            const int n = 40;
            bool[,] walkable = new bool[n, n];
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++)
                    walkable[x, y] = x < 15 || x >= 25 || y < 15 || y >= 25;
            bool IsWalkable(int x, int y) => x >= 0 && x < n && y >= 0 && y < n && walkable[x, y];
            var buf = new AStarCore.Buffers(n, n);
            var tilePath = new List<Vector2Int>();

            AStarCore.FindPathAnyAngle(buf, n, n, 1, 1, 30, 9, IsWalkable, 0.45f, n * n, tilePath);
            Assert(tilePath.Count == 2, $"Any-angle: open ground is one straight segment (got {tilePath.Count} points)");

            tilePath.Clear();
            var result = AStarCore.FindPathAnyAngle(buf, n, n, 20, 5, 20, 32, IsWalkable, 0.45f, n * n, tilePath);
            bool segmentsClear = true;
            for (int i = 1; i < tilePath.Count; i++)
                segmentsClear &= AStarCore.ClearLine(tilePath[i - 1].x + 0.5f, tilePath[i - 1].y + 0.5f,
                    tilePath[i].x + 0.5f, tilePath[i].y + 0.5f, 0.45f, IsWalkable);
            float octile = DijkstraReference(walkable, n, new Vector2Int(20, 5), new Vector2Int(20, 32));
            Assert(result.exactTarget && segmentsClear && tilePath.Count <= 4 && result.cost <= octile + 0.01f,
                $"Any-angle: around a building ({tilePath.Count} points, cost {result.cost:F2} vs octile {octile:F2}, clear={segmentsClear})");

            // P-06: the grid blocks only footprints and placement keeps a one-tile gap, so two buildings
            // side by side leave a lane a unit walks straight through at path clearance.
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++)
                    walkable[x, y] = !(y >= 10 && y < 30 && x >= 15 && x < 26 && x != 20);
            tilePath.Clear();
            result = AStarCore.FindPathAnyAngle(buf, n, n, 20, 2, 20, 37, IsWalkable, 0.45f, n * n, tilePath);
            Assert(result.exactTarget && tilePath.Count == 2, $"Any-angle: one-tile lane between buildings is walked straight ({tilePath.Count} points)");
        }

        Debug.Log($"<b><color=#00FFAA>[PathfindingSelfCheckRunner]</color> Completed: {passed} PASSED, {failed} FAILED.</b>");
        return failed == 0;
    }

    /// <summary>NAV-02: the one runtime path queue serves FIFO, never applies a superseded or cancelled request, and
    /// a spent time budget still serves one search per frame. Needs the scene's Pathfinding.</summary>
    [ContextMenu("Run Path Queue Check")]
    public static bool RunQueueCheck()
    {
        var pf = Pathfinding.Instance;
        if (pf == null) { Debug.LogError("[QueueCheck] no Pathfinding in the open scene"); return false; }
        pf.ProcessQueue(int.MaxValue);
        var served = new List<string>();
        void Req(string who) => pf.RequestPath(who, Vector3.zero, new Vector3(3f, 0f, 3f), _ => served.Add(who));

        Req("A"); Req("B"); Req("C"); Req("A");
        pf.CancelRequest("C");
        int n = pf.ProcessQueue(int.MaxValue);
        bool ok = n == 2 && served.Count == 2 && served[0] == "B" && served[1] == "A";

        served.Clear();
        for (int i = 0; i < 5; i++) Req("Q" + i);
        ok &= pf.ProcessQueue(3, 0f) == 1 && served.Count == 1 && served[0] == "Q0";
        ok &= pf.ProcessQueue(3) == 3 && served[3] == "Q3";
        pf.ProcessQueue(int.MaxValue);
        ok &= served.Count == 5 && pf.QueueDepth == 0;

        Debug.Log(ok ? "[QueueCheck] PASS" : $"[QueueCheck] FAIL served={string.Join(",", served)}");
        return ok;
    }

    /// <summary>GROUP-MOVE: a march on an L-shaped route starts from where its members stand (nobody walks back),
    /// keeps every target walkable through the turn, walks at the slowest member's speed, slows for a straggler, stops
    /// for a lagging block (3 s at most), survives a death and arrives with every target on its final slot. A member
    /// standing off the map gets an on-map target. Members are placed on their targets by hand (edit mode does not
    /// tick). Needs the scene's GridManager.</summary>
    [ContextMenu("Run March Check")]
    public static bool RunMarchCheck()
    {
        var gm = GridManager.Instance;
        if (gm == null) { Debug.LogError("[MarchCheck] no GridManager in the open scene"); return false; }
        bool Open(Vector3 a, Vector3 b)
        {
            for (float t = 0f; t <= 1f; t += 0.02f)
            {
                var n = gm.NodeFromWorldPoint(Vector3.Lerp(a, b, t));
                if (n == null || !n.isWalkable) return false;
            }
            return true;
        }
        float half = gm.gridSizeX * gm.nodeRadius - 6f;
        Vector3 p0 = default;
        bool found = false;
        for (float x = -half; x <= half - 14f && !found; x += 2f)
            for (float z = -half; z <= half - 14f && !found; z += 2f)
            {
                p0 = new Vector3(x, 0f, z);
                // Open ground 4 m either side of both legs (up the z leg, then along x), so no slot falls back.
                found = true;
                foreach (float off in new[] { -4f, 0f, 4f })
                    found &= Open(p0 + new Vector3(off, 0f, -4f), p0 + new Vector3(off, 0f, 14f))
                        && Open(p0 + new Vector3(-4f, 0f, 10f + off), p0 + new Vector3(14f, 0f, 10f + off));
            }
        if (!found) { Debug.LogError("[MarchCheck] no open L-shaped area on this map"); return false; }
        var route = new List<Vector3> { p0, p0 + new Vector3(0f, 0f, 10f), p0 + new Vector3(10f, 0f, 10f) };

        var made = new List<GameObject>();
        var group = new List<Unit>();
        var types = new[] { UnitType.Spearman, UnitType.Archer, UnitType.Cavalry, UnitType.Siege };
        for (int i = 0; i < 12; i++)
        {
            var go = new GameObject("MarchCheck") { hideFlags = HideFlags.HideAndDontSave };
            go.SetActive(false);
            made.Add(go);
            var u = go.AddComponent<Unit>();
            u.unitType = types[i % types.Length];
            u.unitId = "march" + i;
            u.currentHealth = 1;
            u.moveSpeed = 2f + i % 3;
            u.state = UnitState.Moving;
            go.transform.position = p0 + new Vector3(i % 4 - 1.5f, 0f, -i / 4) * 1.6f;
            group.Add(u);
        }
        bool ok = true;
        try
        {
            var plan = SelectionManager.PlanGroupMove(group, FormationType.Box, route[2], Vector3.right, out float? speed);
            var finalOf = new Dictionary<Unit, Vector3>();
            foreach (var (u, slot) in plan) finalOf[u] = slot;
            var march = FormationMarch.ForRoute(plan, route, speed.Value);
            bool calm = WeatherManager.Instance == null;
            bool walkable = true, fromHere = true, paced = true;
            int fullPace = 0;
            march.Advance(0f);
            foreach (var u in group) fromHere &= Vector3.Distance(march.SlotOf(u), u.transform.position) <= 1.2f;
            for (int step = 0; step < 400 && !march.Arrived; step++)
            {
                foreach (var u in group)
                {
                    if (!march.Contains(u)) continue;
                    Vector3 slot = march.SlotOf(u);
                    var n = gm.NodeFromWorldPoint(slot);
                    walkable &= n != null && n.isWalkable;
                    u.transform.position = slot;
                }
                march.Advance(0.1f);
                paced &= march.Arrived || march.Pace > 0f && march.Pace <= 2f + 1e-4f;
                if (calm && Mathf.Approximately(march.Pace, 2f)) fullPace++;

                if (step == 30)
                {
                    // One straggler 5 m back slows the anchor without stopping it.
                    group[5].transform.position += Vector3.left * 5f;
                    march.Advance(0.1f);
                    paced &= march.Pace > 0f && march.Pace <= 0.65f * 2f;
                    // Three of twelve that far back (the block) stop it, for 3 s at most.
                    float before = march.Progress;
                    foreach (int k in new[] { 4, 5, 6 }) group[k].transform.position = march.SlotOf(group[k]) + Vector3.left * 5f;
                    march.Advance(0.1f);
                    paced &= march.Pace == 0f && march.Progress == before;
                    for (int k = 0; k < 40; k++) march.Advance(0.1f);
                    paced &= march.Pace > 0f && march.Progress > before;
                    foreach (int k in new[] { 4, 5, 6 }) group[k].transform.position = march.SlotOf(group[k]);
                    group[7].currentHealth = 0;
                    march.Advance(0.1f);
                    paced &= march.Count == 11 && !march.Contains(group[7]);
                }
            }
            paced &= !calm || fullPace >= 20;
            // The layout forms at the destination: every target is its final slot.
            bool formed = march.Arrived;
            foreach (var u in group) if (march.Contains(u)) formed &= Vector3.Distance(march.SlotOf(u), finalOf[u]) < 0.05f;

            // Off the map is not walkable (NodeFromWorldPoint clamps it onto the edge tile).
            float edge = gm.gridSizeX * gm.nodeRadius;
            group[0].currentHealth = group[1].currentHealth = 1;
            group[0].transform.position = new Vector3(edge + 5f, 0f, 0f);
            group[1].transform.position = new Vector3(edge - 3f, 0f, 0f);
            var pair = new List<(Unit, Vector3)> { (group[0], new Vector3(edge - 2f, 0f, 10f)), (group[1], new Vector3(edge - 4f, 0f, 10f)) };
            var rim = FormationMarch.ForRoute(pair, new List<Vector3> { new Vector3(edge - 2f, 0f, 0f), new Vector3(edge - 2f, 0f, 10f) }, 2f);
            rim.Advance(0f);
            bool onMap = rim.SlotOf(group[0]).x < edge;

            ok = walkable && fromHere && paced && formed && onMap && march.Count == 11;
            if (!ok) Debug.LogError($"[MarchCheck] walkable {walkable}, starts in place {fromHere}, paced {paced}, formed {formed}, on map {onMap}, arrived {march.Arrived} ({march.Progress:F1}/{march.Length:F1}), members {march.Count}");
        }
        finally
        {
            foreach (var go in made) Object.DestroyImmediate(go);
        }
        Debug.Log($"[MarchCheck] {(ok ? "PASS" : "FAIL")}");
        return ok;
    }

    /// <summary>NAV-04 / GROUP-MOVE: a 3 m gap walled into a strip opened through the map centre. A Box marching
    /// through narrows to the gap on its own (every target stays on walkable ground, none behind the start) and opens
    /// into its full layout at the far end. Walls are restored afterwards.</summary>
    [ContextMenu("Run Choke Check")]
    public static bool RunChokeCheck()
    {
        var gm = GridManager.Instance;
        if (gm == null) { Debug.LogError("[ChokeCheck] no GridManager in the open scene"); return false; }
        // A 10 x 36 m strip through the map centre, opened and walled by hand; every node is restored afterwards.
        // Cell indices, not Node.worldPosition: the edit-mode grid leaves node positions unset.
        gm.NodeFromWorldPoint(Vector3.zero); // builds the grid if no check has yet
        float cell = gm.nodeRadius * 2f;
        Vector2Int c0 = CoordinateUtility.WorldToGrid(new Vector3(0f, 0f, -14f), gm.gridSizeX, gm.gridSizeY, cell);
        Vector3 p0 = CoordinateUtility.GridToWorld(c0, gm.gridSizeX, gm.gridSizeY, cell);
        p0.y = 0f;
        var saved = new Dictionary<Node, bool>();
        int perMetre = Mathf.Max(1, Mathf.RoundToInt(1f / cell));
        for (int dx = -5 * perMetre; dx <= 5 * perMetre; dx++)
            for (int dz = -4 * perMetre; dz <= 32 * perMetre; dz++)
            {
                var n = gm.GetNode(c0.x + dx, c0.y + dz);
                if (n == null) continue;
                saved[n] = n.isWalkable;
                n.isWalkable = !(dz * cell >= 13f && dz * cell <= 17f && Mathf.Abs(dx * cell) > 1.5f);
            }
        var made = new List<GameObject>();
        List<Unit> Group(int count, Vector3 at, Vector3 back)
        {
            var list = new List<Unit>();
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("ChokeCheck") { hideFlags = HideFlags.HideAndDontSave };
                go.SetActive(false);
                made.Add(go);
                var u = go.AddComponent<Unit>();
                u.unitType = UnitType.Spearman;
                u.unitId = "choke" + made.Count;
                u.teamId = "ChokeTeam";
                u.currentHealth = 1;
                u.moveSpeed = 2f;
                u.state = UnitState.Moving;
                go.transform.position = at + new Vector3(i % 3 - 1f, 0f, 0f) * 1.6f + back * (i / 3 * 1.6f);
                list.Add(u);
            }
            return list;
        }
        FormationMarch Start(List<Unit> group, Vector3 from, Vector3 to)
        {
            var dir = (to - from).normalized;
            var plan = SelectionManager.PlanFormation(group, FormationType.Box, to, dir);
            return FormationMarch.ForRoute(plan, new List<Vector3> { from, to }, 2f);
        }
        void Place(FormationMarch march, List<Unit> group) { foreach (var u in group) if (march.Contains(u)) u.transform.position = march.SlotOf(u); }
        bool ok;
        try
        {
            var a = Group(8, p0, Vector3.back);
            var march = Start(a, p0, p0 + new Vector3(0f, 0f, 30f));
            bool walkable = true, ahead = true, narrowed = false;
            march.Advance(0f);
            for (int step = 0; step < 400 && !march.Arrived; step++)
            {
                float minX = float.MaxValue, maxX = float.MinValue;
                foreach (var u in a)
                {
                    if (!march.Contains(u)) continue;
                    Vector3 slot = march.SlotOf(u);
                    var n = gm.NodeFromWorldPoint(slot);
                    walkable &= n != null && n.isWalkable;
                    ahead &= slot.z >= p0.z - 4f * 1.6f;
                    if (Mathf.Abs(slot.z - (p0.z + 15f)) < 1f) { minX = Mathf.Min(minX, slot.x); maxX = Mathf.Max(maxX, slot.x); }
                }
                narrowed |= maxX >= minX && maxX - minX <= 3.01f;
                Place(march, a);
                march.Advance(0.1f);
            }
            float spread = 0f;
            foreach (var u in a) foreach (var o in a) if (u != o) spread = Mathf.Max(spread, Mathf.Abs(march.SlotOf(u).x - march.SlotOf(o).x));
            ok = walkable && ahead && narrowed && march.Arrived && march.Count == a.Count && spread > 3f;
            if (!ok) Debug.LogError($"[ChokeCheck] walkable {walkable}, ahead of start {ahead}, narrowed {narrowed}, opened {spread:F1} m, arrived {march.Arrived}, members {march.Count}/{a.Count}");
        }
        finally
        {
            foreach (var e in saved) e.Key.isWalkable = e.Value;
            foreach (var go in made) Object.DestroyImmediate(go);
        }
        Debug.Log($"[ChokeCheck] {(ok ? "PASS" : "FAIL")}");
        return ok;
    }

    /// <summary>P-07: formations stay whole at the map edge and Battle/Flank rank units by role. Needs the scene's
    /// GridManager; builds inactive bare units, so nothing ticks.</summary>
    [ContextMenu("Run Formation Check")]
    public static bool RunFormationCheck()
    {
        var gm = GridManager.Instance;
        if (gm == null) { Debug.LogError("[FormationCheck] no GridManager in the open scene"); return false; }
        float half = gm.gridSizeX * gm.nodeRadius - gm.nodeRadius * 2f;
        var made = new List<GameObject>();
        List<Unit> Make(UnitType type, int count, Vector3 at)
        {
            var list = new List<Unit>();
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("FormationCheck") { hideFlags = HideFlags.HideAndDontSave };
                go.SetActive(false);
                made.Add(go);
                var u = go.AddComponent<Unit>();
                u.unitType = type;
                u.currentHealth = 1;
                go.transform.position = at + new Vector3(i * 0.7f, 0f, i * 0.3f);
                list.Add(u);
            }
            return list;
        }
        bool ok = true;
        try
        {
            var line = SelectionManager.PlanFormation(Make(UnitType.Spearman, Mathf.Min(30, Mathf.FloorToInt(2f * half / 1.6f)), Vector3.zero), FormationType.Line,
                new Vector3(half - 1f, 0f, 0f), Vector3.forward);
            // Line is wide and shallow (several ranks): inside the map, and 1.6 m apart along every rank.
            line.Sort((a, b) => a.pos.z != b.pos.z ? a.pos.z.CompareTo(b.pos.z) : a.pos.x.CompareTo(b.pos.x));
            for (int i = 0; i < line.Count; i++)
            {
                ok &= Mathf.Abs(line[i].pos.x) <= half + 0.01f;
                if (i > 0 && Mathf.Abs(line[i].pos.z - line[i - 1].pos.z) < 0.01f) ok &= Mathf.Abs(line[i].pos.x - line[i - 1].pos.x - 1.6f) < 0.01f;
            }
            if (!ok) Debug.LogError("[FormationCheck] Line at the map edge left the map or lost its spacing");

            float MinZ(List<(Unit unit, Vector3 pos)> s, UnitType t) { float m = float.MaxValue; foreach (var e in s) if (e.unit.unitType == t) m = Mathf.Min(m, e.pos.z); return m; }
            float MaxZ(List<(Unit unit, Vector3 pos)> s, UnitType t) { float m = float.MinValue; foreach (var e in s) if (e.unit.unitType == t) m = Mathf.Max(m, e.pos.z); return m; }
            var army = new List<Unit>();
            army.AddRange(Make(UnitType.Siege, 2, new Vector3(0f, 0f, 10f)));
            army.AddRange(Make(UnitType.Archer, 5, new Vector3(-3f, 0f, 9f)));
            army.AddRange(Make(UnitType.Spearman, 6, new Vector3(2f, 0f, 8f)));
            army.AddRange(Make(UnitType.Cavalry, 4, new Vector3(-1f, 0f, 7f)));
            var battle = SelectionManager.PlanFormation(army, FormationType.Battle, Vector3.zero, Vector3.forward);
            bool ranked = MinZ(battle, UnitType.Cavalry) > MaxZ(battle, UnitType.Spearman)
                && MinZ(battle, UnitType.Spearman) > MaxZ(battle, UnitType.Archer)
                && MinZ(battle, UnitType.Archer) > MaxZ(battle, UnitType.Siege);
            if (!ranked) Debug.LogError("[FormationCheck] Battle is not cavalry > spears > ranged > siege front to back");

            var flank = SelectionManager.PlanFormation(army, FormationType.Flank, Vector3.zero, Vector3.forward);
            float spearHalf = 0f; int cavLeft = 0, cavRight = 0;
            foreach (var e in flank) if (e.unit.unitType == UnitType.Spearman) spearHalf = Mathf.Max(spearHalf, Mathf.Abs(e.pos.x));
            foreach (var e in flank)
                if (e.unit.unitType == UnitType.Cavalry) { if (e.pos.x < -spearHalf) cavLeft++; else if (e.pos.x > spearHalf) cavRight++; }
            bool winged = cavLeft == 2 && cavRight == 2 && MinZ(flank, UnitType.Spearman) > MaxZ(flank, UnitType.Archer)
                && MinZ(flank, UnitType.Archer) > MaxZ(flank, UnitType.Siege) && flank.Count == army.Count;
            if (!winged) Debug.LogError($"[FormationCheck] Flank wings wrong (left {cavLeft}, right {cavRight})");
            ok &= ranked && winged;

            // NAV-03b: a right-drag line is the front; its length sets the files, facing points away from the group.
            int files = SelectionManager.FrontFromDrag(Vector3.zero, new Vector3(4.8f, 0f, 0f), new Vector3(2.4f, 0f, -10f), 9, out var front, out var facing);
            int filesBack = SelectionManager.FrontFromDrag(Vector3.zero, new Vector3(4.8f, 0f, 0f), new Vector3(2.4f, 0f, 10f), 2, out _, out var facingBack);
            var narrow = SelectionManager.PlanFormation(Make(UnitType.Spearman, 9, Vector3.zero), FormationType.Line, Vector3.zero, Vector3.forward, files);
            var ranks = new HashSet<float>();
            foreach (var e in narrow) ranks.Add(Mathf.Round(e.pos.z * 10f));
            bool dragged = files == 4 && filesBack == 2 && Vector3.Distance(front, new Vector3(2.4f, 0f, 0f)) < 0.01f
                && Vector3.Dot(facing, Vector3.forward) > 0.99f && Vector3.Dot(facingBack, Vector3.back) > 0.99f && ranks.Count == 3;
            if (!dragged) Debug.LogError($"[FormationCheck] NAV-03b drag front wrong: files {files}/{filesBack}, facing {facing}, ranks {ranks.Count}");
            ok &= dragged;

            // GROUP-MOVE: Hungarian slots give a scattered group walks that never cross in the group's own frame.
            var rng = new System.Random(377);
            var scattered = Make(UnitType.Spearman, 12, Vector3.zero);
            foreach (var u in scattered) u.transform.position = new Vector3((float)rng.NextDouble() * 16f - 8f, 0f, (float)rng.NextDouble() * 16f - 8f);
            var box = SelectionManager.PlanFormation(scattered, FormationType.Box, new Vector3(12f, 0f, 6f), Vector3.right);
            bool Cross(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                float Side(Vector3 p, Vector3 q, Vector3 r) => (q.x - p.x) * (r.z - p.z) - (q.z - p.z) * (r.x - p.x);
                return Side(a, b, c) * Side(a, b, d) < 0f && Side(c, d, a) * Side(c, d, b) < 0f;
            }
            Vector3 frame = Vector3.zero;
            foreach (var (u, pos) in box) frame += (pos - u.transform.position) / box.Count;
            int crossings = 0;
            for (int i = 0; i < box.Count; i++)
                for (int j = i + 1; j < box.Count; j++)
                    if (Cross(box[i].unit.transform.position + frame, box[i].pos, box[j].unit.transform.position + frame, box[j].pos)) crossings++;
            if (crossings > 0 || box.Count != 12) Debug.LogError($"[FormationCheck] Hungarian slots cross: {crossings}");
            ok &= crossings == 0 && box.Count == 12;

            // A formed block walking along its own files keeps every unit's place (no overtaking within a file).
            foreach (var (u, pos) in box) u.transform.position = pos;
            var moved = SelectionManager.PlanFormation(scattered, FormationType.Box, new Vector3(-8f, 0f, 6f), Vector3.right);
            Vector3 shift = moved[0].pos - moved[0].unit.transform.position;
            bool kept = moved.Count == box.Count && shift.magnitude > 5f;
            foreach (var (u, pos) in moved) kept &= Vector3.Distance(pos - u.transform.position, shift) < 0.01f;
            if (!kept) Debug.LogError("[FormationCheck] a translated block reshuffled its slots");
            ok &= kept;

            // GROUP-MOVE-FIRST-ORDER: one unit far off does not tilt the facing (median centre): Box ranks stay level.
            var stray = Make(UnitType.Spearman, 13, Vector3.zero);
            for (int i = 0; i < 12; i++) stray[i].transform.position = new Vector3(i < 6 ? i - 5f : i - 6f, 0f, -10f); // -5..0, 0..5
            stray[12].transform.position = new Vector3(15f, 0f, -10f); // the mean would tilt the facing ~3°
            var levelPlan = SelectionManager.PlanGroupMove(stray, FormationType.Box, new Vector3(0f, 0f, 10f), Vector3.zero, out _);
            var levels = new HashSet<float>();
            foreach (var e in levelPlan) levels.Add(Mathf.Round(e.pos.z * 10f));
            bool level = levelPlan.Count == 13 && levels.Count <= 5;
            if (!level) Debug.LogError($"[FormationCheck] a lone unit tilted the facing: {levels.Count} rank depths");
            ok &= level;

            // NAV-01: every group size and formation claims distinct walkable tiles in the anchor's region, also in a
            // crowded map corner, and moves at the slowest member's speed.
            var mixed = new[] { UnitType.Spearman, UnitType.Archer, UnitType.Cavalry, UnitType.Siege, UnitType.Worker };
            float cell = gm.nodeRadius * 2f;
            foreach (int count in new[] { 1, 8, 20, 40 })
            {
                var group = new List<Unit>();
                for (int i = 0; i < count; i++)
                {
                    var u = Make(mixed[i % mixed.Length], 1, new Vector3(i % 8, 0f, -10f - i / 8))[0];
                    u.moveSpeed = 2f + i % 3;
                    group.Add(u);
                }
                foreach (FormationType f in System.Enum.GetValues(typeof(FormationType)))
                foreach (var anchor in new[] { Vector3.zero, new Vector3(half, 0f, half) })
                {
                    var plan = SelectionManager.PlanGroupMove(group, f, anchor, Vector3.zero, out float? speed);
                    int region = SelectionManager.WalkableRegionAt(anchor);
                    var tiles = new HashSet<Vector2Int>();
                    bool good = plan.Count == count && speed == (count > 1 ? 2f : (float?)null);
                    foreach (var (_, pos) in plan)
                    {
                        var tile = CoordinateUtility.WorldToGrid(pos, gm.gridSizeX, gm.gridSizeY, cell);
                        var n = gm.GetNode(tile.x, tile.y);
                        good &= n != null && n.isWalkable && n.region == region && tiles.Add(tile);
                    }
                    if (!good) Debug.LogError($"[FormationCheck] NAV-01 {count}x {f} at {anchor}: duplicate, blocked or cross-region slot, or speed {speed}");
                    ok &= good;
                }
            }

            // P-08 formation combat: everything is placed before the first neighbour query (bucketed once per frame).
            Unit At(UnitType type, float x, float z, float faceZ)
            {
                var u = Make(type, 1, new Vector3(x, 0f, z))[0];
                u.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0f, faceZ));
                u.attackDamage = 10; u.unitValue = 2; u.teamId = type == UnitType.Spearman ? "A" : "B";
                FogOfWarManager.RegisterUnit(u);
                return u;
            }
            var wall = new[] { At(UnitType.Spearman, -1.6f, -20f, 1f), At(UnitType.Spearman, 0f, -20f, 1f), At(UnitType.Spearman, 1.6f, -20f, 1f) };
            var lone = At(UnitType.Spearman, 30f, -20f, 1f);
            var archerFront = At(UnitType.Archer, 0f, -15f, -1f);
            var archerRear = At(UnitType.Archer, 0f, -25f, 1f);
            var cav = At(UnitType.Cavalry, 0f, -18.5f, -1f);
            var target = At(UnitType.Archer, 40f, -20f, 1f);
            var cavRear = At(UnitType.Cavalry, 40f, -21f, 1f);
            var cavFront = At(UnitType.Cavalry, 40f, -19f, -1f);
            // Edit mode never advances Time.frameCount, so the per-frame neighbour cache must be dropped by hand.
            typeof(Unit).GetField("neighbourCellsFrame", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, -1);
            int D(Unit a, Unit d) => CombatSystem.ComputeDamage(a, d);
            bool combat = wall[1].IsShieldWall && !wall[0].IsShieldWall && !lone.IsShieldWall
                && D(archerFront, wall[1]) < D(archerFront, lone) && D(archerRear, wall[1]) == D(archerRear, lone);
            int still = D(cavFront, target);
            cavFront.chargeRun = 10f;
            int charged = D(cavFront, target);
            cav.chargeRun = 10f;
            int intoWall = D(cav, wall[1]);
            cav.chargeRun = 0f;
            combat &= charged > still && intoWall == D(cav, wall[1]) && D(cavRear, target) > still;
            int Tc(float z, Unit d) => CombatSystem.ComputeArrowDamage(new Vector3(0f, 0f, z), 20, d);
            combat &= Tc(-10f, wall[1]) < Tc(-10f, lone) && Tc(-30f, wall[1]) == Tc(-30f, lone);
            if (!combat) Debug.LogError($"[FormationCheck] combat: wall {wall[1].IsShieldWall}/{wall[0].IsShieldWall}, arrows wall {D(archerFront, wall[1])} vs lone {D(archerFront, lone)}, charge {still}->{charged}, flank {D(cavRear, target)}");
            foreach (var go in made) FogOfWarManager.UnregisterUnit(go.GetComponent<Unit>());
            ok &= combat;
        }
        finally
        {
            foreach (var go in made) Object.DestroyImmediate(go);
        }
        Debug.Log($"[FormationCheck] {(ok ? "PASSED" : "FAILED")}");
        return ok;
    }

    /// <summary>F2 acceptance test (2.3 "Performans"): 256x256 grid, 1000 random queries, average
    /// under 1ms, max under 8ms, zero GC per search. Queries join two walkable tiles of the same connected
    /// region, as at runtime: Pathfinding substitutes blocked and cross-region targets before searching, so a
    /// raw random target (20% blocked, often sealed off) only measured full-grid exhaustion (raw* in the summary). Compiled through Unity's normal pipeline (not
    /// the MCP execute_code CodeDom path, which is dramatically slower and not representative).</summary>
    [ContextMenu("Run A* Perf Check")]
    public static string RunPerfCheck()
    {
        const int size = 256;
        var rng = new System.Random(99);
        bool[,] walkable = new bool[size, size];
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                walkable[x, y] = rng.NextDouble() > 0.2;

        bool IsWalkable(int x, int y) => x >= 0 && x < size && y >= 0 && y < size && walkable[x, y];
        float CostMult(int x, int y) => 1f;

        var buildSw = System.Diagnostics.Stopwatch.StartNew();
        var buf = new AStarCore.Buffers(size, size);
        buildSw.Stop();

        var tilePath = new List<Vector2Int>(1024);
        for (int i = 0; i < 5; i++)
        {
            tilePath.Clear();
            AStarCore.FindPath(buf, size, size, 1, 1, size - 2, size - 2, IsWalkable, CostMult, size * size, tilePath);
        }

        // 4-connected regions: with corner cutting forbidden that is exactly A*'s 8-neighbour reachability.
        var region = new int[size * size];
        System.Array.Fill(region, -1);
        var flood = new Queue<int>();
        for (int i = 0, id = 0; i < region.Length; i++, id++)
        {
            if (region[i] >= 0 || !walkable[i % size, i / size]) continue;
            region[i] = id; flood.Enqueue(i);
            while (flood.Count > 0)
            {
                int c = flood.Dequeue(), cx = c % size, cy = c / size;
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = cy + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (IsWalkable(nx, ny) && region[ny * size + nx] < 0) { region[ny * size + nx] = id; flood.Enqueue(ny * size + nx); }
                }
            }
        }

        double rawTotal = 0, rawMax = 0;
        for (int i = 0; i < 200; i++)
        {
            tilePath.Clear();
            var raw = System.Diagnostics.Stopwatch.StartNew();
            AStarCore.FindPath(buf, size, size, rng.Next(size), rng.Next(size), rng.Next(size), rng.Next(size), IsWalkable, CostMult, size * size, tilePath);
            double ms = raw.Elapsed.TotalMilliseconds;
            rawTotal += ms; rawMax = System.Math.Max(rawMax, ms);
        }

        long before = System.GC.GetTotalMemory(true);
        const int queries = 1000;
        double totalMs = 0, maxMs = 0;
        for (int i = 0; i < queries; i++)
        {
            var s = RandomWalkableTile(rng, size, walkable);
            Vector2Int t;
            do t = RandomWalkableTile(rng, size, walkable); while (region[t.y * size + t.x] != region[s.y * size + s.x]);
            int sx = s.x, sy = s.y, tx = t.x, ty = t.y;
            tilePath.Clear();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            AStarCore.FindPath(buf, size, size, sx, sy, tx, ty, IsWalkable, CostMult, size * size, tilePath);
            sw.Stop();
            double ms = sw.Elapsed.TotalMilliseconds;
            totalMs += ms;
            if (ms > maxMs) maxMs = ms;
        }
        long after = System.GC.GetTotalMemory(false);

        string summary = $"buildMs={buildSw.Elapsed.TotalMilliseconds:F2} avgMs={totalMs / queries:F4} maxMs={maxMs:F4} allocDeltaBytes={after - before} rawAvgMs={rawTotal / 200:F4} rawMaxMs={rawMax:F4}";
        Debug.Log($"<b><color=#00FFAA>[PathfindingSelfCheckRunner]</color> Perf check: {summary}</b>");
        return summary;
    }

    private static Vector2Int RandomWalkableTile(System.Random rng, int size, bool[,] walkable)
    {
        for (int attempt = 0; attempt < 200; attempt++)
        {
            int x = rng.Next(size), y = rng.Next(size);
            if (walkable[x, y]) return new Vector2Int(x, y);
        }
        return new Vector2Int(0, 0);
    }

    /// <summary>True if start has at least one legally-reachable neighbour (respecting the same
    /// corner-cutting rule as AStarCore) — false means start is fully sealed in, so "no path found
    /// at all" (not even a fallback) is the correct answer, not a bug.</summary>
    private static bool HasAnyEscapeFromStart(bool[,] walkable, int size, Vector2Int start)
    {
        int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        int[] dy = { 0, 0, 1, -1, 1, -1, 1, -1 };
        for (int i = 0; i < 8; i++)
        {
            int nx = start.x + dx[i], ny = start.y + dy[i];
            if (nx < 0 || nx >= size || ny < 0 || ny >= size || !walkable[nx, ny]) continue;
            if (i >= 4 && (!walkable[start.x + dx[i], start.y] || !walkable[start.x, start.y + dy[i]])) continue;
            return true;
        }
        return false;
    }

    /// <summary>Brute-force reference shortest path cost (octile edge costs, optional per-tile terrain
    /// multiplier rounded exactly like AStarCore, corner-cutting forbidden) via Dijkstra. -1 if unreachable.</summary>
    private static float DijkstraReference(bool[,] walkable, int size, Vector2Int start, Vector2Int target, float[,] mult = null)
    {
        if (!walkable[start.x, start.y] || !walkable[target.x, target.y]) return -1f;

        float[,] dist = new float[size, size];
        bool[,] visited = new bool[size, size];
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                dist[x, y] = float.MaxValue;
        dist[start.x, start.y] = 0f;

        int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        int[] dy = { 0, 0, 1, -1, 1, -1, 1, -1 };

        for (int iter = 0; iter < size * size; iter++)
        {
            Vector2Int current = new Vector2Int(-1, -1);
            float best = float.MaxValue;
            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    if (!visited[x, y] && dist[x, y] < best)
                    {
                        best = dist[x, y];
                        current = new Vector2Int(x, y);
                    }
                }
            }
            if (current.x < 0) break;
            if (current == target) return dist[current.x, current.y];
            visited[current.x, current.y] = true;

            for (int i = 0; i < 8; i++)
            {
                int nx = current.x + dx[i], ny = current.y + dy[i];
                if (nx < 0 || nx >= size || ny < 0 || ny >= size || !walkable[nx, ny]) continue;
                if (i >= 4 && (!walkable[current.x + dx[i], current.y] || !walkable[current.x, current.y + dy[i]])) continue;

                int baseCost = (i >= 4) ? PathCostPolicy.DiagonalCostInt : PathCostPolicy.OrthogonalCostInt;
                float m = mult != null ? mult[nx, ny] : 1f;
                float cost = Mathf.RoundToInt(baseCost * m) / (float)PathCostPolicy.OrthogonalCostInt;
                float nd = dist[current.x, current.y] + cost;
                if (nd < dist[nx, ny]) dist[nx, ny] = nd;
            }
        }

        return dist[target.x, target.y] < float.MaxValue ? dist[target.x, target.y] : -1f;
    }
}
#endif
