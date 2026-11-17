using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// NAV-03: a host-side marching formation. A virtual anchor walks one shared A* route at the group's slowest speed and
/// the layout wheels round it as one block, heading along the route ahead and behind. A slot whose straight line from
/// the anchor crosses blocked ground instead trails the anchor along the route by its rank, its file shortened to the
/// walkable ground there, so a turn near a wall never drags the rear into it. Once the anchor arrives, members walk
/// their own short paths to the final (unique, claimed) slots.
/// NAV-04: where the route narrows below the layout's width the block files into a column that fits, and opens again
/// once its tail is through; an opposing friendly column gives way at the narrow stretch for a bounded time.
/// NAV-05: members stand while the shared route (served first) is planned, the anchor holds until the block has formed,
/// cruises a little under the slowest member's speed while anyone trails so the laggard really catches up, wheels at a
/// rate its outer file can walk, and turns to the ordered facing before it arrives, so the final slots need no reshuffle.
/// </summary>
public sealed class FormationMarch
{
    private const float FreeLag = 2.5f, MaxLag = 4f; // the anchor slows once a member trails its slot by FreeLag, stops at MaxLag
    private const float DetachedLag = 8f;            // a member this far off (blocked, shoved) is not waited for
    private const float MaxHold = 3f;                // seconds the anchor stands for laggards before marching on without them
    private const float JoinRadius = 6f;             // beyond the formation's own extent, from the route start
    private const float TangentSpan = 1.5f;          // a heading is a route chord over ±(this + half the depth): a smooth wheel
    private const float Spacing = SelectionManager.FormationSpacing;
    private const float Sample = 1f;                 // metres between corridor-width samples along the route
    private const float NarrowLookahead = 12f;       // a narrow stretch this far ahead of the head starts the column
    private const float MaxYield = 12f;              // seconds a march gives way to an opposing friendly column
    private const float CruiseLag = 1f;              // every member this close to its slot: the march walks at full pace
    private const float StragglerPace = 0.6f;        // pace share with one member MaxLag behind: it closes in at 40% of the pace, nobody stops
    private const float Formed = 1.2f;               // the block has formed once every member is this close to its slot
    private const float MaxForm = 3f;                // seconds the anchor waits for the block to form before it sets off
    private const float WheelShare = 0.7f;           // the outer file sweeps at most this share of the march speed while wheeling

    private static readonly List<FormationMarch> active = new List<FormationMarch>();
    private static readonly List<float> lags = new List<float>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => active.Clear();

    private readonly string id = "march_" + System.Guid.NewGuid().ToString("N");
    private readonly List<Unit> members = new List<Unit>();
    private readonly Dictionary<Unit, Vector2> offsets = new Dictionary<Unit, Vector2>(); // x: metres right, y: metres behind
    private readonly Dictionary<Unit, Vector3> finalSlots = new Dictionary<Unit, Vector3>();
    private readonly Dictionary<Unit, Vector3> slots = new Dictionary<Unit, Vector3>();
    private readonly Dictionary<Unit, Vector2> columnOffsets = new Dictionary<Unit, Vector2>();
    private readonly float speed;
    private List<Vector3> route;
    private float[] along;
    private float progress, headingSpan = TangentSpan, held;
    private Vector3 forward = Vector3.forward, finalForward = Vector3.forward;
    private float extent, formTime;                  // extent: metres from the anchor to the farthest slot
    private bool formed;
    private int tickFrame = -1;
    private string team;
    private int files, navRevision;
    private int[] capacity;                          // files that fit across the walkable ground at each Sample
    private float front, back, columnBack, yielded;  // metres the front rank leads / the rear trails the anchor
    private bool repathing, hasNarrow, inNarrow;
    private Vector3 narrowA, narrowB;                // first and last narrow point in the window, route order

    public float Pace { get; private set; }
    public float Progress => progress;
    public float Length => along == null ? 0f : along[along.Length - 1];
    public bool Arrived => route != null && progress >= Length;
    public int Count => members.Count;
    public bool Contains(Unit u) => members.Contains(u);
    /// <summary>Files of the column the march is squeezed into; 0 while it walks in its full layout.</summary>
    public int ColumnFiles { get; private set; }
    public bool Yielding { get; private set; }

    private FormationMarch(float speed) { this.speed = speed; }

    /// <summary>Takes the plan's moving members into one march (each already holds its own order to its final slot,
    /// which stays the fallback). Null when fewer than two members qualify.</summary>
    public static FormationMarch Begin(List<(Unit unit, Vector3 pos)> plan, Vector3 facing, float? groupSpeed)
    {
        if (plan.Count < 2 || !groupSpeed.HasValue || Pathfinding.Instance == null) return null;
        Vector3 from = Vector3.zero, to = Vector3.zero;
        foreach (var (u, slot) in plan) { from += u.transform.position; to += slot; }
        from /= plan.Count;
        to /= plan.Count;
        Vector3 start = SelectionManager.AdjustTargetForObstacles(from, SelectionManager.WalkableRegionAt(to));
        // NAV-05: anyone within the layout's own size of the start joins: a wide line turning 90° has its old wings
        // as far out as the new line is wide.
        float layout = 0f;
        foreach (var (_, slot) in plan) layout = Mathf.Max(layout, Flat(slot - to));
        var march = new FormationMarch(groupSpeed.Value);
        // Same walkable region, not a clear line: a member behind a house walks round to its slot (MarchStep), while
        // one across the river stays out (DetachedLag keeps any far one from holding the march back).
        int region = SelectionManager.WalkableRegionAt(start);
        march.Enlist(plan, to, facing.sqrMagnitude > 0.001f ? facing : to - from, (u, slot) =>
            Flat(u.transform.position - start) <= JoinRadius + layout && (region < 0 || SelectionManager.WalkableRegionAt(u.transform.position) == region));
        if (march.members.Count < 2) return null;
        // Members drop their own path requests and stand until the shared route, served ahead of them, arrives.
        foreach (var u in march.members) u.JoinMarch(march);
        active.Add(march);
        Pathfinding.Instance.RequestPath(march.id, start, to, march.OnRoute, priority: true);
        return march;
    }

    /// <summary>Self-check entry: a march on a given route with no pathfinding.</summary>
    public static FormationMarch ForRoute(List<(Unit unit, Vector3 pos)> plan, List<Vector3> route, Vector3 facing, float groupSpeed)
    {
        Vector3 to = Vector3.zero;
        foreach (var (_, slot) in plan) to += slot;
        var march = new FormationMarch(groupSpeed);
        march.Enlist(plan, to / plan.Count, facing, (_, _) => true);
        foreach (var u in march.members) u.JoinMarch(march);
        active.Add(march);
        march.OnRoute(route);
        return march;
    }

    private void Enlist(List<(Unit unit, Vector3 pos)> plan, Vector3 to, Vector3 facing, System.Func<Unit, Vector3, bool> near)
    {
        facing.y = 0f;
        Vector3 fwd = facing.sqrMagnitude > 0.001f ? facing.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        var fileSet = new HashSet<int>();
        foreach (var (u, slot) in plan)
        {
            if (u == null || !u.IsPlainMove || !near(u, slot)) continue;
            finalSlots[u] = slot;
            Vector3 d = slot - to;
            var o = new Vector2(Vector3.Dot(d, right), -Vector3.Dot(d, fwd));
            offsets[u] = o;
            headingSpan = Mathf.Max(headingSpan, Mathf.Abs(o.y) + TangentSpan);
            extent = Mathf.Max(extent, o.magnitude);
            fileSet.Add(Mathf.RoundToInt(o.x * 10f));
            front = Mathf.Min(front, o.y);
            back = Mathf.Max(back, o.y);
            members.Add(u);
        }
        files = fileSet.Count;
        forward = finalForward = fwd;
        if (members.Count > 0) team = members[0].teamId;
    }

    private void OnRoute(List<Vector3> path)
    {
        if (repathing)
        {
            repathing = false;
            if (path == null || path.Count == 0) { BuildCapacity(); return; } // keep the old route; members steer round
        }
        else if (path == null || path.Count == 0)
        {
            // No shared route: every member walks its own path to its final slot.
            foreach (var u in members) if (u != null && u.march == this) u.MarchReleased(finalSlots[u]);
            members.Clear();
            return;
        }
        route = path;
        progress = 0f;
        along = new float[path.Count];
        for (int i = 1; i < path.Count; i++) along[i] = along[i - 1] + Flat(path[i] - path[i - 1]);
        BuildCapacity();
    }

    private static int NavRevision() =>
        GridManager.Instance != null && GridManager.Instance.Context != null ? GridManager.Instance.Context.NavigationRevision : 0;

    /// <summary>Walkable width across the route at every Sample, as the files it holds; once per route and per nav revision.</summary>
    private void BuildCapacity()
    {
        navRevision = NavRevision();
        float halfSpan = (files - 1) * 0.5f * Spacing + 0.5f;
        capacity = new int[Mathf.FloorToInt(Length / Sample) + 1];
        for (int i = 0; i < capacity.Length; i++)
        {
            float t = i * Sample;
            Vector3 q = PointAt(t), tangent = PointAt(t + TangentSpan) - PointAt(t - TangentSpan);
            tangent.y = 0f;
            if (tangent.sqrMagnitude < 1e-4f) { capacity[i] = files; continue; }
            Vector3 side = Vector3.Cross(Vector3.up, tangent.normalized);
            float width = Reach(q, side, halfSpan) + Reach(q, -side, halfSpan);
            capacity[i] = Mathf.Min(files, Mathf.FloorToInt(width / Spacing) + 1);
        }
    }

    private static float Reach(Vector3 q, Vector3 dir, float max)
    {
        float reach = 0f;
        for (float r = 0.5f; r <= max; r += 0.5f)
        {
            if (!Walkable(q + dir * r)) break;
            reach = r;
        }
        return reach;
    }

    private int CapacityAt(float t) => capacity[Mathf.Clamp(Mathf.RoundToInt(t / Sample), 0, capacity.Length - 1)];

    /// <summary>A building placed or removed: a closed route ahead asks for one new shared route (the anchor holds
    /// until it comes), an open one only re-measures its width.</summary>
    private void OnNavigationChanged()
    {
        navRevision = NavRevision();
        int i = 1;
        while (i < along.Length && along[i] <= progress) i++;
        bool closed = false;
        Vector3 from = PointAt(progress);
        for (; i < route.Count && !closed && Pathfinding.Instance != null; i++)
        {
            closed = !Pathfinding.Instance.HasClearLine(from, route[i]);
            from = route[i];
        }
        if (!closed) { BuildCapacity(); return; }
        repathing = true;
        Pathfinding.Instance.RequestPath(id, PointAt(progress), route[route.Count - 1], OnRoute);
    }

    /// <summary>Column width for the narrowest ground between the tail and NarrowLookahead past the head; also notes
    /// the narrow stretch there for the traffic rule.</summary>
    private void UpdateColumn()
    {
        float head = progress - front, tail = progress - (ColumnFiles > 0 ? columnBack : back);
        int c = files;
        hasNarrow = inNarrow = false;
        for (float t = Mathf.Max(0f, tail); t <= Mathf.Min(Length, head + NarrowLookahead); t += Sample)
        {
            int k = CapacityAt(t);
            if (k >= files) continue;
            c = Mathf.Min(c, k);
            if (!hasNarrow) narrowA = PointAt(t);
            narrowB = PointAt(t);
            hasNarrow = true;
            inNarrow |= t <= head;
        }
        if (c >= files) { ColumnFiles = 0; return; }
        // NAV-05: the column only ever narrows; it opens straight back to the full layout once that fits again.
        // Re-widening to every in-between width reshuffled the whole block each time the ground widened a little.
        if (ColumnFiles > 0 && c >= ColumnFiles) return;
        // Each file folds inward into the column file nearest its own side, ranks queueing behind: members keep
        // their left-right order and mostly step sideways instead of crossing the block.
        var xs = new List<float>();
        foreach (var m in members) if (!xs.Exists(x => Mathf.Abs(x - offsets[m].x) < 0.05f)) xs.Add(offsets[m].x);
        xs.Sort();
        var lanes = new List<Unit>[c];
        for (int i = 0; i < c; i++) lanes[i] = new List<Unit>();
        foreach (var m in members)
        {
            int f = xs.FindIndex(x => Mathf.Abs(x - offsets[m].x) < 0.05f);
            lanes[xs.Count <= 1 ? 0 : Mathf.RoundToInt(f * (c - 1f) / (xs.Count - 1))].Add(m);
        }
        int deepest = 0;
        for (int i = 0; i < c; i++)
        {
            lanes[i].Sort((a, b) =>
            {
                int k = offsets[a].y.CompareTo(offsets[b].y);
                return k != 0 ? k : offsets[a].x.CompareTo(offsets[b].x);
            });
            for (int k = 0; k < lanes[i].Count; k++)
                columnOffsets[lanes[i][k]] = new Vector2((i - (c - 1) * 0.5f) * Spacing, front + k * Spacing);
            deepest = Mathf.Max(deepest, lanes[i].Count - 1);
        }
        columnBack = front + deepest * Spacing;
        ColumnFiles = c;
    }

    /// <summary>Friendly columns crossing the same narrow stretch the other way: the one already inside goes first,
    /// otherwise the lower march id; the other holds at most MaxYield seconds, then pushes on.</summary>
    private bool MustYield()
    {
        if (!hasNarrow) return false;
        Vector3 mid = (narrowA + narrowB) * 0.5f, dir = narrowB - narrowA;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : forward;
        float half = Flat(narrowB - narrowA) * 0.5f;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var o = active[i];
            if (o == this) continue;
            if (o.route == null || o.Arrived || !o.members.Exists(m => m != null && !m.IsDead)) { active.RemoveAt(i); continue; }
            if (o.team != team || !o.hasNarrow) continue;
            Vector3 oDir = o.narrowB - o.narrowA;
            oDir.y = 0f;
            oDir = oDir.sqrMagnitude > 0.01f ? oDir.normalized : o.forward;
            if (Vector3.Dot(dir, oDir) > -0.3f) continue;
            if (Flat((o.narrowA + o.narrowB) * 0.5f - mid) > half + Flat(o.narrowB - o.narrowA) * 0.5f + 3f) continue;
            if (o.inNarrow != inNarrow ? o.inNarrow : string.CompareOrdinal(o.id, id) < 0) return true;
        }
        return false;
    }

    /// <summary>False while the route is pending or after the march let the unit go; otherwise its moving slot, or
    /// its final slot once the anchor has arrived.</summary>
    public bool TryGetTarget(Unit u, out Vector3 target, out bool final)
    {
        target = default;
        final = false;
        if (tickFrame != Time.frameCount) { tickFrame = Time.frameCount; Advance(Time.deltaTime); }
        if (route == null || !members.Contains(u)) return false;
        final = Arrived;
        target = final ? finalSlots[u] : slots[u];
        return true;
    }

    public Vector3 SlotOf(Unit u) => slots[u];

    public void Advance(float dt)
    {
        for (int i = members.Count - 1; i >= 0; i--)
        {
            var m = members[i];
            if (m == null || m.IsDead || m.IsGarrisoned || m.march != this) members.RemoveAt(i);
        }
        if (route == null) return;
        if (members.Count == 0 || Arrived) active.Remove(this);
        else if (!repathing && NavRevision() != navRevision) OnNavigationChanged();
        UpdateColumn();
        bool yield = MustYield();
        yielded = yield ? yielded + dt : 0f;
        Yielding = yield && yielded <= MaxYield;

        // Only members walking in the march hold it back; a fighting or far-shoved one catches up at its own speed.
        // The block (85th percentile) decides whether the anchor waits; a single straggler only trims the pace to
        // CatchUp, steadily, instead of stopping everyone and starting the stop-and-go again.
        lags.Clear();
        foreach (var m in members)
        {
            if (!m.IsMarching || !slots.TryGetValue(m, out Vector3 slot)) continue;
            float d = Flat(m.transform.position - slot);
            if (d < DetachedLag) lags.Add(d);
        }
        lags.Sort();
        float worst = lags.Count > 0 ? lags[lags.Count - 1] : 0f;
        float lag = lags.Count > 0 ? lags[(int)((lags.Count - 1) * 0.85f)] : 0f;
        float weather = WeatherManager.Instance != null ? WeatherManager.Instance.GetSpeedMultiplier(PointAt(progress)) : 1f;
        // The block forms before it sets off (MaxForm at most; slots exist only after the first tick).
        if (!formed && slots.Count > 0)
        {
            formTime += dt;
            formed = lag <= Formed || formTime >= MaxForm + 1.5f * extent / Mathf.Max(0.5f, speed); // a wide line needs longer to form
        }
        // A member wedged against an obstacle must not freeze the whole march: after MaxHold the anchor moves on and
        // the straggler follows on its own path. While anyone trails, the anchor cruises under the slowest member's
        // speed, else that member could never close its gap and the block would stretch and snap back forever.
        held = lag >= MaxLag ? held + dt : lag < FreeLag ? 0f : held;
        // In a column (bridge, gap) members queue by nature; the march then only eases off a little for a straggler.
        float wait = Mathf.Lerp(1f, ColumnFiles > 0 ? 0.8f : StragglerPace, Mathf.InverseLerp(CruiseLag, MaxLag, worst));
        if (lag > FreeLag && held <= MaxHold) wait *= Mathf.Clamp01((MaxLag - lag) / (MaxLag - FreeLag));
        float turn = Wheel(dt);
        Pace = Arrived || repathing || Yielding || !formed ? 0f : speed * weather * wait * turn;
        progress = Mathf.Min(Length, progress + Pace * dt);
        Vector3 anchor = PointAt(progress);
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        foreach (var m in members)
        {
            if (ColumnFiles > 0) { slots[m] = TrailSlot(columnOffsets[m]); continue; }
            Vector2 o = offsets[m];
            Vector3 slot = anchor + right * o.x - forward * o.y;
            slots[m] = OpenLine(anchor, slot) ? slot : TrailSlot(o);
        }
    }

    /// <summary>Turns the block toward the route ahead (the ordered facing on the last stretch) no faster than its outer
    /// file can walk; returns the pace share left while a big turn is still under way.</summary>
    private float Wheel(float dt)
    {
        Vector3 heading = Length - progress <= extent + 3f ? finalForward
            : PointAt(progress + headingSpan) - PointAt(progress - headingSpan);
        heading.y = 0f;
        if (heading.sqrMagnitude < 1e-4f) return 1f;
        heading.Normalize();
        float angle = Vector3.Angle(forward, heading);
        // First tick: the block forms already facing its way; two or three units have nothing to wheel.
        if (slots.Count == 0 || extent < 2f) { forward = heading; return 1f; }
        float maxDeg = Mathf.Rad2Deg * speed * WheelShare / extent * dt;
        forward = Vector3.RotateTowards(forward, heading, Mathf.Deg2Rad * maxDeg, 0f);
        forward.y = 0f;
        forward.Normalize();
        // The anchor eases off while the block still has a big turn to make, so the turn happens near the corner.
        return Mathf.Lerp(1f, 0.35f, Mathf.InverseLerp(15f, 75f, angle));
    }

    /// <summary>The point on the route a member's rank trails the anchor by, its file pulled in to walkable ground:
    /// a reachable stand-in while the straight line to its own slot is blocked.</summary>
    public Vector3 TrailOf(Unit u) =>
        route == null || !offsets.TryGetValue(u, out Vector2 o) ? u.transform.position : TrailSlot(ColumnFiles > 0 && columnOffsets.TryGetValue(u, out var c) ? c : o);

    private static bool OpenLine(Vector3 a, Vector3 b)
    {
        int steps = Mathf.CeilToInt(Flat(b - a) / 0.5f);
        for (int i = 1; i <= steps; i++) if (!Walkable(Vector3.Lerp(a, b, (float)i / steps))) return false;
        return true;
    }

    private Vector3 TrailSlot(Vector2 offset)
    {
        float t = progress - offset.y;
        Vector3 q = PointAt(t);
        Vector3 tangent = PointAt(t + TangentSpan) - PointAt(t - TangentSpan);
        tangent.y = 0f;
        if (tangent.sqrMagnitude < 1e-4f) return q;
        // The file steps out only as far as the ground stays walkable: a narrow stretch pulls the ranks in.
        Vector3 side = Vector3.Cross(Vector3.up, tangent.normalized) * Mathf.Sign(offset.x);
        float lateral = Mathf.Abs(offset.x), reach = 0f;
        for (float r = Mathf.Min(0.5f, lateral); r > reach; r = Mathf.Min(r + 0.5f, lateral))
        {
            if (!Walkable(q + side * r)) break;
            reach = r;
        }
        return q + side * reach;
    }

    // Before the start, the first leg extends backwards while walkable; past the end, the end point.
    private Vector3 PointAt(float t)
    {
        if (route.Count == 1 || t >= Length) return route[route.Count - 1];
        if (t <= 0f)
        {
            Vector3 back = route[0] + (route[1] - route[0]).normalized * t;
            return Walkable(back) ? back : route[0];
        }
        int i = 1;
        while (along[i] < t) i++;
        return Vector3.Lerp(route[i - 1], route[i], (t - along[i - 1]) / Mathf.Max(1e-4f, along[i] - along[i - 1]));
    }

    private static bool Walkable(Vector3 p)
    {
        var gm = GridManager.Instance;
        if (gm == null) return true;
        Node n = gm.NodeFromWorldPoint(p);
        return n != null && n.isWalkable;
    }

    private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
}
