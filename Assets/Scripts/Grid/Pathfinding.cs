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

    // ── G8-1: Preallocated A* buffers — zero heap allocation per FindPath() query ──
    // All search structures are allocated ONCE on Awake and reused via Clear().
    private readonly List<Node>               _openSet   = new List<Node>(512);
    private readonly HashSet<Node>            _closedSet = new HashSet<Node>();
    private readonly Dictionary<Node, Node>   _cameFrom  = new Dictionary<Node, Node>(512);
    private readonly Dictionary<Node, int>    _gScore    = new Dictionary<Node, int>(512);
    private readonly Dictionary<Node, int>    _fScore    = new Dictionary<Node, int>(512);
    // Result list preallocated and returned by reference — caller must NOT cache across frames
    private readonly List<Vector3>            _resultPath = new List<Vector3>(256);
    private readonly List<Vector3>            _smoothPath = new List<Vector3>(256);

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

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
        if (GridManager.Instance == null) return null;

        Node startNode = GridManager.Instance.NodeFromWorldPoint(startPos);
        Node targetNode = GridManager.Instance.NodeFromWorldPoint(targetPos);

        if (startNode == null || targetNode == null) return null;

        // If start node is unwalkable (e.g. standing right against obstacle collider), find closest walkable start node
        if (!startNode.isWalkable)
        {
            Node closestStart = FindClosestWalkableNode(startNode);
            if (closestStart != null) startNode = closestStart;
        }

        // If target node is unwalkable (e.g. clicking on a building/resource), find closest walkable perimeter node
        if (!targetNode.isWalkable)
        {
            Node closestWalkable = FindClosestWalkableNode(targetNode);
            if (closestWalkable != null)
            {
                targetNode = closestWalkable;
            }
            else
            {
                return null;
            }
        }

        // If start and target are the exact same node, return direct sub-tile move
        if (startNode == targetNode)
        {
            return new List<Vector3> { targetPos };
        }

        // G8-1: Reuse preallocated search structures — NO heap allocation here
        _openSet.Clear();
        _closedSet.Clear();
        _cameFrom.Clear();
        _gScore.Clear();
        _fScore.Clear();

        _openSet.Add(startNode);
        _gScore[startNode] = 0;
        _fScore[startNode] = GetDistance(startNode, targetNode);

        Node closestToTarget = startNode;
        int closestDistance = GetDistance(startNode, targetNode);

        // P1-1: Dynamic iteration limit based on grid size (larger maps need more iterations to find bridge-crossing paths)
        int gridArea = (GridManager.Instance != null) ? GridManager.Instance.gridSizeX * GridManager.Instance.gridSizeY : 1600;
        int maxIterations = Mathf.Clamp(gridArea / 5, 3000, 12000);
        int currentIterations = 0;

        while (_openSet.Count > 0 && currentIterations < maxIterations)
        {
            currentIterations++;

            // Find node in openSet with lowest fScore
            Node currentNode = _openSet[0];
            int currentF = _fScore.ContainsKey(currentNode) ? _fScore[currentNode] : int.MaxValue;

            for (int i = 1; i < _openSet.Count; i++)
            {
                int nodeF = _fScore.ContainsKey(_openSet[i]) ? _fScore[_openSet[i]] : int.MaxValue;
                if (nodeF < currentF)
                {
                    currentNode = _openSet[i];
                    currentF = nodeF;
                }
            }

            _openSet.Remove(currentNode);
            _closedSet.Add(currentNode);

            int distToTarget = GetDistance(currentNode, targetNode);
            if (distToTarget < closestDistance)
            {
                closestDistance = distToTarget;
                closestToTarget = currentNode;
            }

            if (currentNode == targetNode)
            {
                var pulled = StringPull(RetracePath(startNode, targetNode));
                return new List<Vector3>(pulled);
            }

            int currentG = _gScore.ContainsKey(currentNode) ? _gScore[currentNode] : int.MaxValue;

            foreach (Node neighbor in GridManager.Instance.GetNeighbors(currentNode))
            {
                if (!neighbor.isWalkable || _closedSet.Contains(neighbor)) continue;

                int moveCost = Mathf.RoundToInt(GetDistance(currentNode, neighbor) * neighbor.movementCostMultiplier);
                int tentativeG = currentG + moveCost;
                int neighborG = _gScore.ContainsKey(neighbor) ? _gScore[neighbor] : int.MaxValue;

                if (tentativeG < neighborG)
                {
                    _cameFrom[neighbor] = currentNode;
                    _gScore[neighbor] = tentativeG;
                    _fScore[neighbor] = tentativeG + GetDistance(neighbor, targetNode);

                    if (!_openSet.Contains(neighbor))
                    {
                        _openSet.Add(neighbor);
                    }
                }
            }
        }

        // Fallback: If exact path to target couldn't be reached, return best-effort path to closest reachable node
        if (closestToTarget != null && closestToTarget != startNode && _cameFrom.ContainsKey(closestToTarget))
        {
            var fallback = StringPull(RetracePath(startNode, closestToTarget));
            return new List<Vector3>(fallback);
        }

        return null;
    }

    private List<Vector3> RetracePath(Node startNode, Node endNode)
    {
        _resultPath.Clear();
        Node currentNode = endNode;

        int safetyGuard = 1000;
        while (currentNode != startNode && _cameFrom.ContainsKey(currentNode) && safetyGuard > 0)
        {
            safetyGuard--;
            _resultPath.Add(currentNode.worldPosition);
            currentNode = _cameFrom[currentNode];
        }
        _resultPath.Reverse();
        if (_resultPath.Count == 0 && endNode != null)
        {
            _resultPath.Add(endNode.worldPosition);
        }
        return _resultPath;
    }

    /// <summary>
    /// P1-1: String-Pulling / Waypoint Pruning via Grid Clearance & Physics SphereCast.
    /// Removes redundant intermediate waypoints where the unit has direct walkable line-of-sight
    /// with full agent radius clearance (0.45m), preventing units from clipping corners or wall obstacles.
    /// </summary>
    private List<Vector3> StringPull(List<Vector3> path)
    {
        if (path == null || path.Count <= 2) return path;

        _smoothPath.Clear();
        _smoothPath.Add(path[0]);
        int current = 0;

        while (current < path.Count - 1)
        {
            int furthest = current + 1;
            for (int i = current + 2; i < path.Count; i++)
            {
                Vector3 from = path[current]; from.y = 1.0f;
                Vector3 to   = path[i];      to.y   = 1.0f;
                if (!IsLineWalkableWithClearance(from, to))
                    break;
                furthest = i;
            }
            current = furthest;
            _smoothPath.Add(path[current]);
        }

        return _smoothPath;
    }

    private bool IsLineWalkableWithClearance(Vector3 from, Vector3 to)
    {
        if (GridManager.Instance == null) return false;

        float dist = Vector3.Distance(from, to);
        if (dist < 0.05f) return true;

        Vector3 dir = (to - from).normalized;
        Vector3 perp = new Vector3(-dir.z, 0, dir.x) * 0.45f; // 0.45m clearance width

        // 1. Grid-based multi-point clearance sampling (Center, Left, Right)
        int steps = Mathf.CeilToInt(dist / 0.4f);
        for (int s = 1; s <= steps; s++)
        {
            Vector3 pt = Vector3.Lerp(from, to, (float)s / steps);

            Node nCenter = GridManager.Instance.NodeFromWorldPoint(pt);
            if (nCenter == null || !nCenter.isWalkable) return false;

            Node nLeft = GridManager.Instance.NodeFromWorldPoint(pt + perp);
            if (nLeft == null || !nLeft.isWalkable) return false;

            Node nRight = GridManager.Instance.NodeFromWorldPoint(pt - perp);
            if (nRight == null || !nRight.isWalkable) return false;
        }

        // 2. Physics 3D SphereCast (0.4m radius) against any non-ground obstacles
        if (Physics.SphereCast(from, 0.4f, dir, out RaycastHit hit, dist, LayerMask.GetMask("Default")))
        {
            if (hit.collider != null)
            {
                string cn = hit.collider.name;
                if (!cn.Contains("Ground") && !cn.Contains("Fog") && !cn.Contains("Selection"))
                {
                    Building b = hit.collider.GetComponentInParent<Building>();
                    if (b != null && !b.IsDestroyed) return false;
                    if (hit.collider.GetComponentInParent<ResourceNode>() != null || hit.collider.GetComponentInParent<ArithmeticObelisk>() != null) return false;
                }
            }
        }

        return true;
    }

    private int GetDistance(Node nodeA, Node nodeB)
    {
        return PathCostPolicy.OctileDistanceInt(nodeA.gridX, nodeA.gridY, nodeB.gridX, nodeB.gridY);
    }

    public Node FindClosestWalkableNode(Node targetNode)
    {
        if (GridManager.Instance == null || targetNode == null) return null;

        Queue<Node> queue = new Queue<Node>();
        HashSet<Node> visited = new HashSet<Node>();

        queue.Enqueue(targetNode);
        visited.Add(targetNode);

        while (queue.Count > 0)
        {
            Node current = queue.Dequeue();
            if (current.isWalkable) return current;

            foreach (Node neighbor in GridManager.Instance.GetAllNeighborsRaw(current))
            {
                if (neighbor != null && !visited.Contains(neighbor))
                {
                    visited.Add(neighbor);
                    queue.Enqueue(neighbor);
                }
            }
        }

        return null;
    }
}
