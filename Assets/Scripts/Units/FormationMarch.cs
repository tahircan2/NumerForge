using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// GROUP-MOVE: a host-side group move in the AoE4 way. One shared A* route; a virtual anchor walks it at the slowest
/// member's speed, easing off while the block trails. Each member heads for anchor + its offset: on the way that is
/// where it stood in the group when ordered (world axes: the block never wheels, files into a column or re-forms),
/// over the last stretch it blends into its final (Hungarian) slot, so the layout forms at the destination. An offset
/// over blocked or off-map ground is cut to its walkable part, which narrows the block through a gap. Once the anchor
/// arrives, members walk straight into their final slots.
/// </summary>
public sealed class FormationMarch
{
    private const float FreeLag = 2.5f, MaxLag = 4f; // the anchor slows once the block trails its slots by FreeLag, stops at MaxLag
    private const float DetachedLag = 8f;            // a member this far off (blocked, shoved) is not waited for
    private const float MaxHold = 3f;                // seconds the anchor stands for laggards before marching on without them
    private const float JoinRadius = 6f;             // beyond the formation's own extent, from the route start
    private const float CruiseLag = 1f;              // every member this close to its slot: the march walks at full pace
    private const float StragglerPace = 0.6f;        // pace share with one member MaxLag behind: it closes in, nobody stops
    private const float FormStretch = 8f;            // metres before the end where the block starts blending into its slots

    private static readonly List<float> lags = new List<float>();

    private readonly string id = "march_" + System.Guid.NewGuid().ToString("N");
    private readonly List<Unit> members = new List<Unit>();
    private readonly Dictionary<Unit, Vector2> startOffsets = new Dictionary<Unit, Vector2>(); // x, z metres from the anchor
    private readonly Dictionary<Unit, Vector2> finalOffsets = new Dictionary<Unit, Vector2>();
    private readonly Dictionary<Unit, Vector3> finalSlots = new Dictionary<Unit, Vector3>();
    private readonly Dictionary<Unit, Vector3> slots = new Dictionary<Unit, Vector3>();
    private readonly float speed;
    private List<Vector3> route;
    private float[] along;
    private float progress, held, extent;            // extent: metres from the anchor to the farthest final slot
    private int navRevision, tickFrame = -1;
    private bool repathing;

    public float Pace { get; private set; }
    public float Progress => progress;
    public float Length => along == null ? 0f : along[along.Length - 1];
    public bool Arrived => route != null && progress >= Length;
    public int Count => members.Count;
    public bool Contains(Unit u) => members.Contains(u);

    private FormationMarch(float speed) { this.speed = speed; }

    /// <summary>Takes the plan's moving members into one march (each already holds its own order to its final slot,
    /// which stays the fallback). Null when fewer than two members qualify.</summary>
    public static FormationMarch Begin(List<(Unit unit, Vector3 pos)> plan, float? groupSpeed)
    {
        if (plan.Count < 2 || !groupSpeed.HasValue || Pathfinding.Instance == null) return null;
        Vector3 to = Vector3.zero;
        foreach (var (_, slot) in plan) to += slot;
        to /= plan.Count;
        Vector3 from = SelectionManager.MedianOf(plan.ConvertAll(e => e.unit.transform.position));
        Vector3 start = SelectionManager.AdjustTargetForObstacles(from, SelectionManager.WalkableRegionAt(to));
        float layout = 0f;
        foreach (var (_, slot) in plan) layout = Mathf.Max(layout, Flat(slot - to));
        var march = new FormationMarch(groupSpeed.Value);
        // Same walkable region, not a clear line: a member behind a house walks round to its place (Unit.MarchStep),
        // one across the river stays out and walks its own path.
        int region = SelectionManager.WalkableRegionAt(start);
        march.Enlist(plan, start, to, u =>
            Flat(u.transform.position - start) <= JoinRadius + layout && (region < 0 || SelectionManager.WalkableRegionAt(u.transform.position) == region));
        if (march.members.Count < 2) return null;
        // Members drop their own path requests and stand until the shared route, served ahead of them, arrives.
        foreach (var u in march.members) u.JoinMarch(march);
        Pathfinding.Instance.RequestPath(march.id, start, to, march.OnRoute, priority: true);
        return march;
    }

    /// <summary>Self-check entry: a march on a given route with no pathfinding.</summary>
    public static FormationMarch ForRoute(List<(Unit unit, Vector3 pos)> plan, List<Vector3> route, float groupSpeed)
    {
        Vector3 to = Vector3.zero;
        foreach (var (_, slot) in plan) to += slot;
        var march = new FormationMarch(groupSpeed);
        march.Enlist(plan, route[0], to / plan.Count, _ => true);
        foreach (var u in march.members) u.JoinMarch(march);
        march.OnRoute(route);
        return march;
    }

    private void Enlist(List<(Unit unit, Vector3 pos)> plan, Vector3 start, Vector3 to, System.Func<Unit, bool> near)
    {
        foreach (var (u, slot) in plan)
        {
            if (u == null || !u.IsPlainMove || !near(u)) continue;
            finalSlots[u] = slot;
            finalOffsets[u] = Flat2(slot - to);
            extent = Mathf.Max(extent, finalOffsets[u].magnitude);
            members.Add(u);
        }
        // A scattered selection gathers into a block no wider than the formation it is going to stand in.
        float wide = Mathf.Max(extent, 3f);
        foreach (var u in members) startOffsets[u] = Vector2.ClampMagnitude(Flat2(u.transform.position - start), wide);
    }

    private void OnRoute(List<Vector3> path)
    {
        if (repathing)
        {
            repathing = false;
            if (path == null || path.Count == 0) return; // keep the old route; members steer round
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
        navRevision = NavRevision();
    }

    private static int NavRevision() =>
        GridManager.Instance != null && GridManager.Instance.Context != null ? GridManager.Instance.Context.NavigationRevision : 0;

    /// <summary>A building placed or removed: a closed route ahead asks for one new shared route (the anchor holds
    /// until it comes).</summary>
    private void OnNavigationChanged()
    {
        navRevision = NavRevision();
        int i = 1;
        while (i < along.Length && along[i] <= progress) i++;
        Vector3 from = PointAt(progress);
        for (; i < route.Count && Pathfinding.Instance != null; i++)
        {
            if (!Pathfinding.Instance.HasClearLine(from, route[i]))
            {
                repathing = true;
                Pathfinding.Instance.RequestPath(id, PointAt(progress), route[route.Count - 1], OnRoute);
                return;
            }
            from = route[i];
        }
    }

    /// <summary>False while the route is pending or after the march let the unit go; otherwise its moving place, or
    /// its final slot once the anchor has arrived.</summary>
    public bool TryGetTarget(Unit u, out Vector3 target, out bool final)
    {
        target = default;
        final = false;
        if (tickFrame != Time.frameCount) { tickFrame = Time.frameCount; Advance(Time.deltaTime); }
        if (route == null || !slots.ContainsKey(u) || !members.Contains(u)) return false;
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
        if (!repathing && !Arrived && NavRevision() != navRevision) OnNavigationChanged();

        // Only members walking in the march hold it back; a fighting or far-shoved one catches up at its own speed.
        // The block (85th percentile) decides whether the anchor waits; a single straggler only trims the pace.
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
        held = lag >= MaxLag ? held + dt : lag < FreeLag ? 0f : held;
        float wait = Mathf.Lerp(1f, StragglerPace, Mathf.InverseLerp(CruiseLag, MaxLag, worst));
        if (lag > FreeLag && held <= MaxHold) wait *= Mathf.Clamp01((MaxLag - lag) / (MaxLag - FreeLag));
        float weather = WeatherManager.Instance != null ? WeatherManager.Instance.GetSpeedMultiplier(PointAt(progress)) : 1f;
        Pace = Arrived || repathing ? 0f : speed * weather * wait;
        progress = Mathf.Min(Length, progress + Pace * dt);

        Vector3 anchor = PointAt(progress);
        float stretch = Mathf.Max(FormStretch, 2f * extent);
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Length - stretch, Length, progress));
        foreach (var m in members) slots[m] = Reach(anchor, Vector2.Lerp(startOffsets[m], finalOffsets[m], blend));
    }

    /// <summary>anchor + offset, cut back to the last walkable, on-map point along the offset.</summary>
    private static Vector3 Reach(Vector3 anchor, Vector2 offset)
    {
        float len = offset.magnitude, reach = 0f;
        if (len < 1e-3f) return anchor;
        var dir = new Vector3(offset.x / len, 0f, offset.y / len);
        for (float r = Mathf.Min(0.5f, len); ; r = Mathf.Min(r + 0.5f, len))
        {
            if (!Walkable(anchor + dir * r)) break;
            reach = r;
            if (r >= len) break;
        }
        return anchor + dir * reach;
    }

    /// <summary>The anchor's point on the route: a reachable stand-in while the straight line to a member's place is blocked.</summary>
    public Vector3 TrailOf(Unit u) => route == null ? u.transform.position : PointAt(progress);

    private Vector3 PointAt(float t)
    {
        if (route.Count == 1 || t >= Length) return route[route.Count - 1];
        if (t <= 0f) return route[0];
        int i = 1;
        while (along[i] < t) i++;
        return Vector3.Lerp(route[i - 1], route[i], (t - along[i - 1]) / Mathf.Max(1e-4f, along[i] - along[i - 1]));
    }

    // Off the map is not walkable: NodeFromWorldPoint clamps such a point onto the edge tile, which sent the rear of
    // a deep block past the map edge behind its own town centre.
    private static bool Walkable(Vector3 p)
    {
        var gm = GridManager.Instance;
        if (gm == null) return true;
        if (!CoordinateUtility.IsInBounds(CoordinateUtility.WorldToGrid(p, gm.gridSizeX, gm.gridSizeY, gm.nodeRadius * 2f), gm.gridSizeX, gm.gridSizeY)) return false;
        Node n = gm.NodeFromWorldPoint(p);
        return n != null && n.isWalkable;
    }

    private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    private static Vector2 Flat2(Vector3 v) => new Vector2(v.x, v.z);
}
