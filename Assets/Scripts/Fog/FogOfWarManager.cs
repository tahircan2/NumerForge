using UnityEngine;

public class FogOfWarManager : MonoBehaviour
{
    public static FogOfWarManager Instance { get; private set; }

    public int visionRadiusTiles = 4;
    public string localPlayerTeam = "Player1";

    private FogState[,] player1Fog;
    private FogState[,] player2Fog;

    private int sizeX = 28;
    private int sizeY = 28;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }
        Instance = this;

        InitializeFog();
    }

    private void InitializeFog()
    {
        if (sizeX <= 0) sizeX = 28;
        if (sizeY <= 0) sizeY = 28;

        player1Fog = new FogState[sizeX, sizeY];
        player2Fog = new FogState[sizeX, sizeY];

        for (int x = 0; x < sizeX; x++)
        {
            for (int y = 0; y < sizeY; y++)
            {
                player1Fog[x, y] = FogState.Unexplored;
                player2Fog[x, y] = FogState.Unexplored;
            }
        }
    }

    private void Update()
    {
        if (player1Fog == null || player2Fog == null)
        {
            InitializeFog();
        }

        UpdateFogForTeam("Player1", player1Fog);
        UpdateFogForTeam("Player2", player2Fog);

        ApplyEntityVisibility();
    }

    private void UpdateFogForTeam(string team, FogState[,] fogGrid)
    {
        if (fogGrid == null) return;

        for (int x = 0; x < sizeX; x++)
        {
            for (int y = 0; y < sizeY; y++)
            {
                if (fogGrid[x, y] == FogState.Visible)
                {
                    fogGrid[x, y] = FogState.Explored;
                }
            }
        }

        // Units grant vision
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u == null || u.teamId != team || u.IsDead) continue;

            if (GridManager.Instance == null) continue;
            Node centerNode = GridManager.Instance.NodeFromWorldPoint(u.transform.position);
            if (centerNode == null) continue;

            int uRadius = (u.visionRange > 0) ? (int)u.visionRange : visionRadiusTiles;
            RevealVisionRadius(centerNode.gridX, centerNode.gridY, uRadius, fogGrid);
        }

        // Buildings grant vision
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            if (b == null || b.teamId != team || b.IsDestroyed) continue;

            if (GridManager.Instance == null) continue;
            Node centerNode = GridManager.Instance.NodeFromWorldPoint(b.transform.position);
            if (centerNode == null) continue;

            int bRadius = (b is TownCenter) ? 7 : 5;
            RevealVisionRadius(centerNode.gridX, centerNode.gridY, bRadius, fogGrid);
        }
    }

    private void ApplyEntityVisibility()
    {
        // 1. Enemy Units: strictly visible ONLY if tile is FogState.Visible to localPlayerTeam
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u == null) continue;
            if (u.teamId == localPlayerTeam)
            {
                SetEntityVisible(u.gameObject, true);
            }
            else
            {
                bool isVisible = IsTileVisible(localPlayerTeam, u.transform.position);
                SetEntityVisible(u.gameObject, isVisible);
            }
        }

        // 2. Enemy Buildings: visible if Explored or Visible (discovered by scout), hidden if Unexplored
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            if (b == null) continue;
            if (b.teamId == localPlayerTeam)
            {
                SetEntityVisible(b.gameObject, true);
            }
            else
            {
                FogState fs = GetTileStateAtWorldPos(localPlayerTeam, b.transform.position);
                bool isDiscovered = (fs == FogState.Visible || fs == FogState.Explored);
                SetEntityVisible(b.gameObject, isDiscovered);
            }
        }
    }

    private void SetEntityVisible(GameObject go, bool visible)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].enabled != visible)
            {
                renderers[i].enabled = visible;
            }
        }

        Canvas[] canvases = go.GetComponentsInChildren<Canvas>(true);
        for (int i = 0; i < canvases.Length; i++)
        {
            if (canvases[i] != null && canvases[i].enabled != visible)
            {
                canvases[i].enabled = visible;
            }
        }
    }

    private void RevealVisionRadius(int cx, int cy, int radius, FogState[,] fogGrid)
    {
        for (int x = -radius; x <= radius; x++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                if (x * x + y * y <= radius * radius)
                {
                    int tx = cx + x;
                    int ty = cy + y;

                    if (tx >= 0 && tx < sizeX && ty >= 0 && ty < sizeY)
                    {
                        fogGrid[tx, ty] = FogState.Visible;
                    }
                }
            }
        }
    }

    public FogState GetTileState(string team, int gridX, int gridY)
    {
        if (player1Fog == null || player2Fog == null) InitializeFog();
        if (gridX < 0 || gridX >= sizeX || gridY < 0 || gridY >= sizeY) return FogState.Unexplored;
        FogState[,] grid = team == "Player1" ? player1Fog : player2Fog;
        if (grid == null) return FogState.Unexplored;
        return grid[gridX, gridY];
    }

    public FogState GetTileStateAtWorldPos(string team, Vector3 worldPos)
    {
        if (GridManager.Instance == null) return FogState.Unexplored;
        Node node = GridManager.Instance.NodeFromWorldPoint(worldPos);
        if (node == null) return FogState.Unexplored;
        return GetTileState(team, node.gridX, node.gridY);
    }

    public bool IsTileVisible(string team, Vector3 worldPos)
    {
        if (GridManager.Instance == null) return false;
        Node node = GridManager.Instance.NodeFromWorldPoint(worldPos);
        if (node == null) return false;
        return GetTileState(team, node.gridX, node.gridY) == FogState.Visible;
    }
}
