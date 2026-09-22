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

        // Isolated search structures per query to guarantee zero dirty state or cyclic parent links
        List<Node> openSet = new List<Node>();
        HashSet<Node> closedSet = new HashSet<Node>();
        Dictionary<Node, Node> cameFrom = new Dictionary<Node, Node>();
        Dictionary<Node, int> gScore = new Dictionary<Node, int>();
        Dictionary<Node, int> fScore = new Dictionary<Node, int>();

        openSet.Add(startNode);
        gScore[startNode] = 0;
        fScore[startNode] = GetDistance(startNode, targetNode);

        Node closestToTarget = startNode;
        int closestDistance = GetDistance(startNode, targetNode);

        int maxIterations = 2000;
        int currentIterations = 0;

        while (openSet.Count > 0 && currentIterations < maxIterations)
        {
            currentIterations++;

            // Find node in openSet with lowest fScore
            Node currentNode = openSet[0];
            int currentF = fScore.ContainsKey(currentNode) ? fScore[currentNode] : int.MaxValue;

            for (int i = 1; i < openSet.Count; i++)
            {
                int nodeF = fScore.ContainsKey(openSet[i]) ? fScore[openSet[i]] : int.MaxValue;
                if (nodeF < currentF)
                {
                    currentNode = openSet[i];
                    currentF = nodeF;
                }
            }

            openSet.Remove(currentNode);
            closedSet.Add(currentNode);

            int distToTarget = GetDistance(currentNode, targetNode);
            if (distToTarget < closestDistance)
            {
                closestDistance = distToTarget;
                closestToTarget = currentNode;
            }

            if (currentNode == targetNode)
            {
                return RetracePath(startNode, targetNode, cameFrom);
            }

            int currentG = gScore.ContainsKey(currentNode) ? gScore[currentNode] : int.MaxValue;

            foreach (Node neighbor in GridManager.Instance.GetNeighbors(currentNode))
            {
                if (!neighbor.isWalkable || closedSet.Contains(neighbor)) continue;

                int moveCost = Mathf.RoundToInt(GetDistance(currentNode, neighbor) * neighbor.movementCostMultiplier);
                int tentativeG = currentG + moveCost;
                int neighborG = gScore.ContainsKey(neighbor) ? gScore[neighbor] : int.MaxValue;

                if (tentativeG < neighborG)
                {
                    cameFrom[neighbor] = currentNode;
                    gScore[neighbor] = tentativeG;
                    fScore[neighbor] = tentativeG + GetDistance(neighbor, targetNode);

                    if (!openSet.Contains(neighbor))
                    {
                        openSet.Add(neighbor);
                    }
                }
            }
        }

        // Fallback: If exact path to target couldn't be reached, return best-effort path to closest reachable node
        if (closestToTarget != null && closestToTarget != startNode && cameFrom.ContainsKey(closestToTarget))
        {
            return RetracePath(startNode, closestToTarget, cameFrom);
        }

        return null;
    }

    private List<Vector3> RetracePath(Node startNode, Node endNode, Dictionary<Node, Node> cameFrom)
    {
        List<Vector3> path = new List<Vector3>();
        Node currentNode = endNode;

        int safetyGuard = 1000;
        while (currentNode != startNode && cameFrom.ContainsKey(currentNode) && safetyGuard > 0)
        {
            safetyGuard--;
            path.Add(currentNode.worldPosition);
            currentNode = cameFrom[currentNode];
        }
        path.Reverse();
        return path;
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
