using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Local player's waypoint chains (Shift + right click) and patrols (tap A, Shift + left click). Each leg is an ordinary
/// group move sent through the normal validated command path; this only decides when the next leg is due: once every
/// live unit of the group has gone idle. Any new direct order to a unit drops it from its chain.
/// </summary>
public class OrderQueue : MonoBehaviour
{
    private class Chain
    {
        public readonly List<Unit> units;
        public readonly List<Vector3> points = new List<Vector3>();
        public int next;
        public bool loop, attack;
        public float issuedAt;
        public Chain(List<Unit> units) { this.units = new List<Unit>(units); }
    }

    private const float Grace = 2f;      // a freshly issued leg is still idle until the host plans and starts it
    private const float TickSeconds = 0.4f;

    private static OrderQueue instance;
    private static readonly List<Chain> chains = new List<Chain>();
    private float nextTick;

    private static void Ensure()
    {
        if (instance == null) instance = new GameObject("OrderQueue").AddComponent<OrderQueue>();
    }

    /// <summary>Shift + right click: walk to <paramref name="point"/> after the current leg (immediately when nothing is queued).</summary>
    public static void Enqueue(List<Unit> units, Vector3 point)
    {
        var chain = units.Count > 0 ? chains.Find(c => c.units.Contains(units[0])) : null;
        if (chain != null) { chain.points.Add(point); return; }
        Cancel(units);
        chain = Start(units, false, false);
        chain.points.Add(point);
        Issue(chain);
    }

    /// <summary>Attack-move to <paramref name="to"/>, then back to <paramref name="from"/>, forever.</summary>
    public static void Patrol(List<Unit> units, Vector3 from, Vector3 to)
    {
        Cancel(units);
        var chain = Start(units, true, true);
        chain.points.Add(to);
        chain.points.Add(from);
        Issue(chain);
    }

    public static void Cancel(List<Unit> units)
    {
        foreach (var c in chains) c.units.RemoveAll(units.Contains);
        chains.RemoveAll(c => c.units.Count == 0);
    }

    public static void Cancel(Unit unit) => Cancel(new List<Unit> { unit });

    private static Chain Start(List<Unit> units, bool loop, bool attack)
    {
        Ensure();
        var chain = new Chain(units) { loop = loop, attack = attack };
        chains.Add(chain);
        return chain;
    }

    private static void Issue(Chain chain)
    {
        var sel = SelectionManager.Instance;
        if (sel == null || chain.points.Count == 0) return;
        if (chain.next >= chain.points.Count) { if (!chain.loop) { chains.Remove(chain); return; } chain.next = 0; }
        chain.issuedAt = Time.time;
        sel.IssueMoveFor(chain.units, chain.points[chain.next++], chain.attack);
    }

    private void Update()
    {
        if (Time.time < nextTick) return;
        nextTick = Time.time + TickSeconds;
        for (int i = chains.Count - 1; i >= 0; i--)
        {
            var c = chains[i];
            c.units.RemoveAll(u => u == null || u.IsDead);
            if (c.units.Count == 0) { chains.RemoveAt(i); continue; }
            if (Time.time - c.issuedAt < Grace || c.units.Exists(u => u.state != UnitState.Idle)) continue;
            Issue(c);
        }
    }
}
