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

        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u.teamId != team || u.IsDead) continue;

            if (GridManager.Instance == null) continue;
            Node centerNode = GridManager.Instance.NodeFromWorldPoint(u.transform.position);
            if (centerNode == null) continue;

            RevealVisionRadius(centerNode.gridX, centerNode.gridY, visionRadiusTiles, fogGrid);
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

    public bool IsTileVisible(string team, Vector3 worldPos)
    {
        if (GridManager.Instance == null) return false;
        Node node = GridManager.Instance.NodeFromWorldPoint(worldPos);
        if (node == null) return false;
        return GetTileState(team, node.gridX, node.gridY) == FogState.Visible;
    }
}
