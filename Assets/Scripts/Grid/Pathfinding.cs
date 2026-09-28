using System;
using System.Collections.Generic;
using UnityEngine;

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
    private Func<int, int, float> _costFn;

    // Tile-space result of the last AStarCore search; converted to world-space waypoints below.
    private readonly List<Vector2Int> _tilePath = new List<Vector2Int>(256);
    private readonly List<Vector3> _resultPath = new List<Vector3>(256);
    private readonly List<Vector3> _smoothPath = new List<Vector3>(256);
    private readonly List<float> _cumCost = new List<float>(256); // A* path cost up to each waypoint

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

        // Cached method-group delegates — created once, so passing them into AStarCore every
        // FindPath call never allocates a new closure.
        _isWalkableFn = GridIsWalkable;
        _costFn = GridCostMultiplier;
    }

    private bool GridIsWalkable(int x, int y) => GridManager.Instance != null && GridManager.Instance.IsWalkable(x, y);
    private float GridCostMultiplier(int x, int y) => GridManager.Instance != null ? GridManager.Instance.GetCostMultiplier(x, y) : 1f;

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
    private readonly Dictionary<string, PathRequest> pendingByRequester = new Dictionary<string, PathRequest>();
    public int QueueDepth => requestQueue.Count;
    public int maxPathsPerFrame = 8;

    public PathRequest RequestPath(string requesterId, Vector3 startPos, Vector3 targetPos, System.Action<List<Vector3>> callback)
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
        requestQueue.Enqueue(req);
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
        ProcessQueue(maxPathsPerFrame);
    }

    public int ProcessQueue(int maxCount)
    {
        int processed = 0;
        while (requestQueue.Count > 0 && processed < maxCount)
        {
            var req = requestQueue.Dequeue();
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

        // Defensive lazy-init: Awake() normally sets these, but a Pathfinding component created and
        // used within the same synchronous call (Editor tooling, test harnesses) can run before
        // Unity's own Awake scheduling reaches it — never leave these null on first real use.
        _isWalkableFn ??= GridIsWalkable;
        _costFn ??= GridCostMultiplier;

        Node startNode = gm.NodeFromWorldPoint(startPos);
        Node targetNode = gm.NodeFromWorldPoint(targetPos);
        if (startNode == null || targetNode == null) return null;

        // Tracks whether targetNode still IS the caller's actual requested tile — once it has been
        // substituted for any reason (unwalkable click, disconnected region) the exact sub-tile
        // targetPos must never be spliced back onto the end of the path (P3/P4: that would send the
        // unit's final waypoint into a building or across the water it couldn't actually reach).
        bool targetSubstituted = false;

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

        int maxIterations = width * height; // safety net only — the heap naturally stops once the
                                             // reachable component is exhausted (P3), this just bounds worst case.
        var result = AStarCore.FindPath(_buffers, width, height,
            startNode.gridX, startNode.gridY, targetNode.gridX, targetNode.gridY,
            _isWalkableFn, _costFn, maxIterations, _tilePath);

        if (!result.found) return null;

        _resultPath.Clear();
        foreach (var tile in _tilePath)
        {
            Node n = gm.GetNode(tile.x, tile.y);
            _resultPath.Add(n != null ? n.worldPosition : CoordinateUtility.GridToWorld(tile.x, tile.y, width, height, gm.nodeRadius * 2f));
        }

        var smoothed = StringPull(_resultPath, _tilePath);
        var pathOut = new List<Vector3>(smoothed);

        // Only override the final waypoint with the exact sub-tile targetPos when the caller's own
        // requested tile was walkable AND actually reached — never for a substituted or
        // fallen-back-to destination (that would send the unit's last step into a building or the
        // unreachable side of a river it never actually crossed).
        if (!targetSubstituted && result.exactTarget && pathOut.Count > 0)
        {
            pathOut[pathOut.Count - 1] = targetPos;
        }
        return pathOut;
    }

    /// <summary>
    /// Grid-based line-of-sight smoothing (P6): no Physics calls, so host and client always agree. A
    /// shortcut is taken when its centre line and a ±0.45 m clearance strip stay on walkable tiles and
    /// its terrain cost is no higher than the A* waypoints it replaces, so it never cuts through terrain
    /// the search deliberately avoided, yet crosses forest/farmland in a straight line when that is the
    /// cheaper route anyway (rejecting every cost > 1 tile left zig-zags wherever a resource was nearby).
    /// </summary>
    private List<Vector3> StringPull(List<Vector3> path, List<Vector2Int> tiles)
    {
        if (path == null || path.Count <= 2) return path;

        var gm = GridManager.Instance;
        _cumCost.Clear();
        _cumCost.Add(0f);
        for (int i = 1; i < path.Count; i++)
            _cumCost.Add(_cumCost[i - 1] + FlatDistance(path[i - 1], path[i]) * gm.GetCostMultiplier(tiles[i].x, tiles[i].y));

        _smoothPath.Clear();
        _smoothPath.Add(path[0]);
        int current = 0, last = path.Count - 1;

        while (current < last)
        {
            int furthest = current + 1;
            if (last > current + 1 && ShortcutOk(path, current, last))
            {
                furthest = last; // open ground: one check instead of a scan
            }
            else
            {
                for (int i = current + 2; i < last; i++)
                {
                    if (!ShortcutOk(path, current, i)) break;
                    furthest = i;
                }
            }
            current = furthest;
            _smoothPath.Add(path[current]);
        }

        return _smoothPath;
    }

    private bool ShortcutOk(List<Vector3> path, int from, int to)
    {
        float cost = LineCost(path[from], path[to]);
        return cost >= 0f && cost <= _cumCost[to] - _cumCost[from] + 0.001f;
    }

    private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(b.x - a.x, b.z - a.z).magnitude;

    // Terrain cost of the straight segment, or -1 if it or its clearance strip touches an unwalkable tile.
    private float LineCost(Vector3 from, Vector3 to)
    {
        var gm = GridManager.Instance;
        float dist = FlatDistance(from, to);
        if (dist < 0.05f) return 0f;

        Vector3 dir = new Vector3(to.x - from.x, 0f, to.z - from.z) / dist;
        Vector3 perp = new Vector3(-dir.z, 0, dir.x) * 0.45f;

        int steps = Mathf.CeilToInt(dist / 0.4f);
        float stepLen = dist / steps, cost = 0f;
        for (int s = 1; s <= steps; s++)
        {
            Vector3 pt = Vector3.Lerp(from, to, (s - 0.5f) / steps);
            Node n = gm.NodeFromWorldPoint(pt);
            if (n == null || !n.isWalkable || !IsWalkableAt(pt + perp) || !IsWalkableAt(pt - perp)) return -1f;
            cost += stepLen * PathCostPolicy.GetTerrainCostMultiplier(n.terrainType);
        }
        return cost;
    }

    private static bool IsWalkableAt(Vector3 worldPos)
    {
        Node n = GridManager.Instance.NodeFromWorldPoint(worldPos);
        return n != null && n.isWalkable;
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
