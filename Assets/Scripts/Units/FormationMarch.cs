using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// NAV-03: a host-side marching formation. A virtual anchor walks one shared A* route at the group's slowest speed and
/// the layout wheels round it as one block, heading along the route ahead and behind. A slot whose straight line from
/// the anchor crosses blocked ground instead trails the anchor along the route by its rank, its file shortened to the
/// walkable ground there, so a turn near a wall never drags the rear into it. Once the anchor arrives, members walk
/// their own short paths to the final (unique, claimed) slots.
/// </summary>
public sealed class FormationMarch
{
    private const float FreeLag = 2.5f, MaxLag = 4f; // the anchor slows once a member trails its slot by FreeLag, stops at MaxLag
    private const float DetachedLag = 8f;            // a member this far off (blocked, shoved) is not waited for
    private const float MaxHold = 3f;                // seconds the anchor stands for laggards before marching on without them
    private const float JoinRadius = 6f;             // beyond the formation's own extent, from the route start
    private const float TangentSpan = 1.5f;          // a heading is a route chord over ±(this + half the depth): a smooth wheel

    private readonly string id = "march_" + System.Guid.NewGuid().ToString("N");
    private readonly List<Unit> members = new List<Unit>();
    private readonly Dictionary<Unit, Vector2> offsets = new Dictionary<Unit, Vector2>(); // x: metres right, y: metres behind
    private readonly Dictionary<Unit, Vector3> finalSlots = new Dictionary<Unit, Vector3>();
    private readonly Dictionary<Unit, Vector3> slots = new Dictionary<Unit, Vector3>();
    private readonly float speed;
    private List<Vector3> route;
    private float[] along;
    private float progress, headingSpan = TangentSpan, held;
    private Vector3 forward = Vector3.forward;
    private int tickFrame = -1;

    public float Pace { get; private set; }
    public float Progress => progress;
    public float Length => along == null ? 0f : along[along.Length - 1];
    public bool Arrived => route != null && progress >= Length;
    public int Count => members.Count;
    public bool Contains(Unit u) => members.Contains(u);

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
        var march = new FormationMarch(groupSpeed.Value);
        march.Enlist(plan, to, facing.sqrMagnitude > 0.001f ? facing : to - from, (u, slot) =>
            Flat(u.transform.position - start) <= JoinRadius + Flat(slot - to) && Pathfinding.Instance.HasClearLine(u.transform.position, start));
        if (march.members.Count < 2) return null;
        foreach (var u in march.members) u.march = march;
        Pathfinding.Instance.RequestPath(march.id, start, to, march.OnRoute);
        return march;
    }

    /// <summary>Self-check entry: a march on a given route with no pathfinding.</summary>
    public static FormationMarch ForRoute(List<(Unit unit, Vector3 pos)> plan, List<Vector3> route, Vector3 facing, float groupSpeed)
    {
        Vector3 to = Vector3.zero;
        foreach (var (_, slot) in plan) to += slot;
        var march = new FormationMarch(groupSpeed);
        march.Enlist(plan, to / plan.Count, facing, (_, _) => true);
        foreach (var u in march.members) u.march = march;
        march.OnRoute(route);
        return march;
    }

    private void Enlist(List<(Unit unit, Vector3 pos)> plan, Vector3 to, Vector3 facing, System.Func<Unit, Vector3, bool> near)
    {
        facing.y = 0f;
        Vector3 fwd = facing.sqrMagnitude > 0.001f ? facing.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        foreach (var (u, slot) in plan)
        {
            if (u == null || !u.IsPlainMove || !near(u, slot)) continue;
            finalSlots[u] = slot;
            Vector3 d = slot - to;
            offsets[u] = new Vector2(Vector3.Dot(d, right), -Vector3.Dot(d, fwd));
            headingSpan = Mathf.Max(headingSpan, Mathf.Abs(offsets[u].y) + TangentSpan);
            members.Add(u);
        }
    }

    private void OnRoute(List<Vector3> path)
    {
        if (path == null || path.Count == 0)
        {
            // No shared route: every member keeps walking the own path it was ordered on.
            foreach (var u in members) if (u != null && u.march == this) u.march = null;
            members.Clear();
            return;
        }
        route = path;
        along = new float[path.Count];
        for (int i = 1; i < path.Count; i++) along[i] = along[i - 1] + Flat(path[i] - path[i - 1]);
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

        // Only members walking in the march hold it back; a fighting or far-shoved one catches up at its own speed.
        float lag = 0f;
        foreach (var m in members)
        {
            if (!m.IsMarching || !slots.TryGetValue(m, out Vector3 slot)) continue;
            float d = Flat(m.transform.position - slot);
            if (d < DetachedLag) lag = Mathf.Max(lag, d);
        }
        float weather = WeatherManager.Instance != null ? WeatherManager.Instance.GetSpeedMultiplier(PointAt(progress)) : 1f;
        // A member wedged against an obstacle must not freeze the whole march: after MaxHold the anchor moves on and
        // the straggler follows on its own path.
        held = lag >= MaxLag ? held + dt : lag < FreeLag ? 0f : held;
        float wait = held > MaxHold ? 1f : Mathf.Clamp01((MaxLag - lag) / (MaxLag - FreeLag));
        Pace = Arrived ? 0f : speed * weather * wait;
        progress = Mathf.Min(Length, progress + Pace * dt);
        Vector3 anchor = PointAt(progress);
        Vector3 heading = PointAt(progress + headingSpan) - PointAt(progress - headingSpan);
        heading.y = 0f;
        if (heading.sqrMagnitude > 1e-4f) forward = heading.normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        foreach (var m in members)
        {
            Vector2 o = offsets[m];
            Vector3 slot = anchor + right * o.x - forward * o.y;
            slots[m] = OpenLine(anchor, slot) ? slot : TrailSlot(o);
        }
    }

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
