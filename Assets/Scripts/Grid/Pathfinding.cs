using System;
using System.Collections.Generic;
using UnityEngine;

// After units: a path requested in a unit's Update is usually searched and applied in the same frame.
[DefaultExecutionOrder(100)]
public class Pathfinding : MonoBehaviour
{
    private static Pathfinding instance;
    public static Pathfinding Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<Pathfinding>();
            }
            return instance;
        }
        private set => instance = value;
    }

    // P1/P2/P8/P9: one shared binary-heap A* core (AStarCore) with persistent, reused buffers —
    // zero heap allocation per FindPath() query after the first call for a given grid size.
    private AStarCore.Buffers _buffers;
    private Func<int, int, bool> _isWalkableFn;

    // Tile-space turn points of the last AStarCore search; converted to world-space waypoints below.
    private readonly List<Vector2Int> _tilePath = new List<Vector2Int>(64);
    private readonly List<Vector3> _resultPath = new List<Vector3>(64);

    /// <summary>Half-width (m) of the strip a straight path segment keeps on walkable tiles: the same
    /// distance the obstacle push keeps, so a walking unit hugs a wall without being shoved by it.</summary>
    public const float PathClearance = GridManager.ObstacleClearance;

    // Reused BFS scratch for FindClosestWalkableNode — avoids a fresh Queue/HashSet per call.
    private readonly Queue<Node> _bfsQueue = new Queue<Node>(64);
    private readonly HashSet<Node> _bfsVisited = new HashSet<Node>();

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        // Cached method-group delegate — created once, so passing it into AStarCore every
        // FindPath call never allocates a new closure.
        _isWalkableFn = GridIsWalkable;
    }

    // Set at the start of every search: the hot delegate then skips Unity's native null checks (~2x faster A*).
    private GridManager _grid;
    private bool GridIsWalkable(int x, int y) => _grid.IsWalkable(x, y);

    // ── Section 139: A* Request Queue & Stale Command Protection ───────────
    public class PathRequest
    {
        public string requestId;
        public string requesterId;
        public Vector3 startPos;
        public Vector3 targetPos;
        public int navigationRevision;
        public System.Action<List<Vector3>> callback;
        public bool isCancelled;

        public PathRequest(string reqId, string requester, Vector3 start, Vector3 target, int rev, System.Action<List<Vector3>> cb)
        {
            requestId = reqId;
            requesterId = requester;
            startPos = start;
            targetPos = target;
            navigationRevision = rev;
            callback = cb;
            isCancelled = false;
        }
    }

    private readonly Queue<PathRequest> requestQueue = new Queue<PathRequest>();
    // NAV-05: a march's shared route goes ahead of unit paths, so a group starts walking together instead of first
    // fanning out along its members' own routes.
    private readonly Queue<PathRequest> priorityQueue = new Queue<PathRequest>();
    private readonly Dictionary<string, PathRequest> pendingByRequester = new Dictionary<string, PathRequest>();
    public int QueueDepth => requestQueue.Count + priorityQueue.Count;
    // One queue serves every unit path. A 50-unit group order cost ~76 ms of A* in one frame, so searches stop once
    // this frame's time budget is spent (always at least one, so the queue keeps moving) or the count cap is hit.
    public int maxPathsPerFrame = 32;
    public float frameBudgetMs = 2f;

    public PathRequest RequestPath(string requesterId, Vector3 startPos, Vector3 targetPos, System.Action<List<Vector3>> callback,
        bool priority = false)
    {
        if (string.IsNullOrEmpty(requesterId)) requesterId = System.Guid.NewGuid().ToString();

        // Stale command protection: Cancel any pending request for this requester so old paths don't overwrite new commands
        if (pendingByRequester.TryGetValue(requesterId, out PathRequest existingReq))
        {
            existingReq.isCancelled = true;
        }

        int currentRev = (GridManager.Instance != null && GridManager.Instance.Context != null)
            ? GridManager.Instance.Context.NavigationRevision : 0;

        string reqId = "REQ_" + System.Guid.NewGuid().ToString().Substring(0, 8);
        var req = new PathRequest(reqId, requesterId, startPos, targetPos, currentRev, callback);
        pendingByRequester[requesterId] = req;
        (priority ? priorityQueue : requestQueue).Enqueue(req);
        return req;
    }

    public void CancelRequest(string requesterId)
    {
        if (string.IsNullOrEmpty(requesterId)) return;
        if (pendingByRequester.TryGetValue(requesterId, out PathRequest req))
        {
            req.isCancelled = true;
            pendingByRequester.Remove(requesterId);
        }
    }

    private void Update()
    {
        ProcessQueue(maxPathsPerFrame, frameBudgetMs);
    }

    public int ProcessQueue(int maxCount, float budgetMs = float.PositiveInfinity)
    {
        int processed = 0;
        long budgetTicks = float.IsPositiveInfinity(budgetMs) ? long.MaxValue
            : (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (QueueDepth > 0 && processed < maxCount
            && (processed == 0 || System.Diagnostics.Stopwatch.GetTimestamp() - start < budgetTicks))
        {
            var req = priorityQueue.Count > 0 ? priorityQueue.Dequeue() : requestQueue.Dequeue();
            if (req.isCancelled)
            {
                if (pendingByRequester.TryGetValue(req.requesterId, out var active) && active == req)
                {
                    pendingByRequester.Remove(req.requesterId);
                }
                continue;
            }

            if (pendingByRequester.TryGetValue(req.requesterId, out var curr) && curr == req)
            {
                pendingByRequester.Remove(req.requesterId);
            }

            var path = FindPath(req.startPos, req.targetPos);
            req.callback?.Invoke(path);
            processed++;
        }
        return processed;
    }

    public List<Vector3> FindPath(Vector3 startPos, Vector3 targetPos)
    {
        var gm = GridManager.Instance;
        if (gm == null) return null;
        _grid = gm;

        // Defensive lazy-init: Awake() normally sets these, but a Pathfinding component created and
        // used within the same synchronous call (Editor tooling, test harnesses) can run before
        // Unity's own Awake scheduling reaches it — never leave these null on first real use.
        _isWalkableFn ??= GridIsWalkable;

        Node startNode = gm.NodeFromWorldPoint(startPos);
        Node targetNode = gm.NodeFromWorldPoint(targetPos);
        if (startNode == null || targetNode == null) return null;

        // Tracks whether targetNode still IS the caller's actual requested tile — once it has been
        // substituted for any reason (unwalkable click, disconnected region) the exact sub-tile
        // targetPos must never be spliced back onto the end of the path (P3/P4: that would send the
        // unit's final waypoint into a building or across the water it couldn't actually reach).
        // NodeFromWorldPoint clamps an off-map point to the edge tile; that tile is a substitute, not the target
        // (else the exact off-map point was appended and the unit walked off the map).
        bool targetSubstituted = !CoordinateUtility.IsInBounds(
            CoordinateUtility.WorldToGrid(targetPos, gm.gridSizeX, gm.gridSizeY, gm.nodeRadius * 2f), gm.gridSizeX, gm.gridSizeY);

        // If start node is unwalkable (e.g. standing right against obstacle collider), find closest walkable start node
        if (!startNode.isWalkable)
        {
            Node closestStart = FindClosestWalkableNode(startNode);
            if (closestStart != null) startNode = closestStart;
        }

        // If target node is unwalkable (e.g. clicking on a building/resource), find closest walkable perimeter node
        if (!targetNode.isWalkable)
        {
            Node closestWalkable = FindClosestWalkableNode(targetNode, -1, startPos);
            if (closestWalkable == null) return null;
            targetNode = closestWalkable;
            targetSubstituted = true;
        }

        if (startNode == targetNode)
        {
            return new List<Vector3> { targetSubstituted ? targetNode.worldPosition : targetPos };
        }

        // P4: start/target sit in disconnected regions (opposite riverbank, sealed-off area) — jump
        // straight to the nearest reachable tile in the START's region instead of burning the whole
        // iteration budget discovering that the exact target can never be reached.
        if (startNode.region >= 0 && targetNode.region >= 0 && startNode.region != targetNode.region)
        {
            Node reachable = FindClosestWalkableNode(targetNode, startNode.region, startPos);
            if (reachable == null) return null;
            targetNode = reachable;
            targetSubstituted = true;
            if (startNode == targetNode) return new List<Vector3> { targetNode.worldPosition };
        }

        int width = gm.gridSizeX, height = gm.gridSizeY;
        _buffers ??= new AStarCore.Buffers(width, height);
        _tilePath.Clear();

        // Any-angle search over distance only: terrain does not change a unit's actual speed, so a
        // terrain-weighted route was a visible detour (around every resource ring) that saved no time.
        int maxIterations = width * height; // safety net only — the heap stops once the reachable
                                             // component is exhausted (P3), this just bounds worst case.
        var result = AStarCore.FindPathAnyAngle(_buffers, width, height,
            startNode.gridX, startNode.gridY, targetNode.gridX, targetNode.gridY,
            _isWalkableFn, TileClearance(gm), maxIterations, _tilePath);

        if (!result.found) return null;

        _resultPath.Clear();
        foreach (var tile in _tilePath)
        {
            Node n = gm.GetNode(tile.x, tile.y);
            _resultPath.Add(n != null ? n.worldPosition : CoordinateUtility.GridToWorld(tile.x, tile.y, width, height, gm.nodeRadius * 2f));
        }

        // Leave from where the unit actually stands when it can see the first turn, instead of stepping
        // back to its tile centre first.
        if (_resultPath.Count > 1 && startNode == gm.NodeFromWorldPoint(startPos) && HasClearLine(startPos, _resultPath[1]))
            _resultPath[0] = startPos;

        // The exact sub-tile targetPos is used only when the caller's own requested tile was walkable AND
        // actually reached — never for a substituted or fallen-back-to destination (that would send the
        // unit's last step into a building or the unreachable side of a river it never actually crossed).
        if (!targetSubstituted && result.exactTarget)
        {
            int last = _resultPath.Count - 1;
            if (last > 0 && HasClearLine(_resultPath[last - 1], targetPos)) _resultPath[last] = targetPos;
            else if (HasClearLine(_resultPath[last], targetPos)) _resultPath.Add(targetPos);
        }

        return Prune(_resultPath);
    }

    /// <summary>
    /// True if a unit can walk the straight segment a→b: the line and a <see cref="PathClearance"/> strip
    /// to each side stay on walkable tiles. Grid-only (no Physics), so host and client always agree.
    /// </summary>
    public bool HasClearLine(Vector3 a, Vector3 b)
    {
        var gm = GridManager.Instance;
        if (gm == null) return false;
        _grid = gm;
        _isWalkableFn ??= GridIsWalkable;
        float cell = gm.nodeRadius * 2f;
        Vector3 origin = CoordinateUtility.GetWorldOrigin(gm.gridSizeX, gm.gridSizeY, cell);
        return AStarCore.ClearLine((a.x - origin.x) / cell, (a.z - origin.z) / cell,
            (b.x - origin.x) / cell, (b.z - origin.z) / cell, TileClearance(gm), _isWalkableFn);
    }

    private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(b.x - a.x, b.z - a.z).magnitude;

    private static float TileClearance(GridManager gm) => Mathf.Min(PathClearance / (gm.nodeRadius * 2f), 0.45f);

    // Drops every waypoint the unit can skip in a straight line (the start/end adjustments above can
    // make a turn point redundant). Furthest-first, so one blocked shortcut never hides a longer clear one.
    private List<Vector3> Prune(List<Vector3> path)
    {
        var pruned = new List<Vector3>(path.Count) { path[0] };
        int current = 0, last = path.Count - 1;
        while (current < last)
        {
            int next = last;
            while (next > current + 1 && !HasClearLine(path[current], path[next])) next--;
            pruned.Add(path[next]);
            current = next;
        }
        return pruned;
    }

    /// <summary>Finds the closest walkable node to targetNode via BFS (P5), optionally restricted to
    /// a required connected-component region so the result is guaranteed reachable from a given
    /// start. Among equally close nodes, the one nearest <paramref name="preferNear"/> wins, so a click
    /// on a building sends the unit to the side facing it instead of whichever side BFS met first.
    /// Reuses pooled Queue/HashSet — no per-call allocation.</summary>
    public Node FindClosestWalkableNode(Node targetNode, int requiredRegion = -1, Vector3? preferNear = null)
    {
        var gm = GridManager.Instance;
        if (gm == null || targetNode == null) return null;

        _bfsQueue.Clear();
        _bfsVisited.Clear();

        _bfsQueue.Enqueue(targetNode);
        _bfsVisited.Add(targetNode);

        // 8-connected BFS from one node dequeues in rings of equal Chebyshev distance.
        Node best = null;
        int bestRing = -1;
        float bestSq = float.MaxValue;

        while (_bfsQueue.Count > 0)
        {
            Node current = _bfsQueue.Dequeue();
            int ring = Mathf.Max(Mathf.Abs(current.gridX - targetNode.gridX), Mathf.Abs(current.gridY - targetNode.gridY));
            if (best != null && ring > bestRing) return best;

            if (current.isWalkable && (requiredRegion < 0 || current.region == requiredRegion))
            {
                if (!preferNear.HasValue) return current;
                float sq = FlatDistance(current.worldPosition, preferNear.Value);
                sq *= sq;
                if (sq < bestSq) { best = current; bestRing = ring; bestSq = sq; }
            }

            // Inline neighbour walk: GetAllNeighborsRaw allocates a List per visited node.
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    Node neighbor = gm.GetNode(current.gridX + dx, current.gridY + dy);
                    if (neighbor != null && _bfsVisited.Add(neighbor))
                    {
                        _bfsQueue.Enqueue(neighbor);
                    }
                }
            }
        }

        return best;
    }
}
