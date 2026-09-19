using System.Collections.Generic;
using UnityEngine;

public class Pathfinding : MonoBehaviour
{
    public static Pathfinding Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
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
        int dstX = Mathf.Abs(nodeA.gridX - nodeB.gridX);
        int dstY = Mathf.Abs(nodeA.gridY - nodeB.gridY);

        if (dstX > dstY)
            return 14 * dstY + 10 * (dstX - dstY);
        return 14 * dstX + 10 * (dstY - dstX);
    }

    private Node FindClosestWalkableNode(Node targetNode)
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
