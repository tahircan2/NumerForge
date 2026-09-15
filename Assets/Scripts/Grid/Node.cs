using UnityEngine;

namespace RTS.Grid
{
    public class Node
    {
        public int gridX;
        public int gridY;
        public Vector3 worldPosition;
        public bool isWalkable;
        public GameObject occupant;

        // A* Pathfinding variables
        public int gCost;
        public int hCost;
        public Node parent;

        public int FCost => gCost + hCost;

        public Node(bool walkable, Vector3 worldPos, int x, int y)
        {
            isWalkable = walkable;
            worldPosition = worldPos;
            gridX = x;
            gridY = y;
        }
    }
}
