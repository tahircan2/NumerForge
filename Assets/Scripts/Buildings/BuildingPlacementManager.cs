using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

/// <summary>
/// Handles real-time RTS building placement mode.
/// Displays a grid-snapped ghost building that turns green when placement is valid
/// and red when obstructed or out of bounds. Left-click places, Right-click/ESC cancels.
/// Walls: press, drag and release lays a straight line of segments (one worker builds them in order).
/// </summary>
public class BuildingPlacementManager : MonoBehaviour
{
    private static BuildingPlacementManager instance;
    public static BuildingPlacementManager Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<BuildingPlacementManager>();
            return instance;
        }
        private set => instance = value;
    }

    public bool IsPlacing { get; private set; }

    private BuildingType activeBuildingType;
    private WorkerUnit activeWorker;
    private GameObject ghostObj;
    private Material validMaterial;
    private Material invalidMaterial;
    private Material padValid, padInvalid;
    private Renderer[] ghostRenderers;
    private bool ghostTintValid;
    private Vector3? wallDragStart;
    private readonly List<GameObject> wallPads = new List<GameObject>();

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        CreateMaterials();
    }

    private void CreateMaterials()
    {
        Shader shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        validMaterial = new Material(shader);
        validMaterial.color = new Color(0.2f, 0.9f, 0.4f, 0.55f);

        invalidMaterial = new Material(shader);
        invalidMaterial.color = new Color(0.95f, 0.2f, 0.2f, 0.55f);

        Shader pad = Shader.Find("Custom/PlacementPad");
        padValid = pad != null ? new Material(pad) { color = validMaterial.color } : validMaterial;
        padInvalid = pad != null ? new Material(pad) { color = invalidMaterial.color } : invalidMaterial;
    }

    public void StartPlacement(BuildingType type, WorkerUnit worker)
    {
        if (worker == null || worker.IsDead)
        {
            if (AoEHUDManager.Instance != null)
                AoEHUDManager.Instance.ShowStatusMessage("❌ Select a living Worker to construct buildings!");
            return;
        }

        if (!CanStartBuilding(type, worker.teamId, out string reason))
        {
            if (AoEHUDManager.Instance != null)
                AoEHUDManager.Instance.ShowStatusMessage($"❌ {reason}");
            return;
        }

        CancelPlacement();

        activeBuildingType = type;
        activeWorker = worker;
        IsPlacing = true;

        // F3 3.4: footprint pad on the terrain + the real building model, both tinted valid/invalid.
        float cellSize = GridManager.Instance != null ? GridManager.Instance.nodeRadius * 2f : 1f;
        float size = GameData.GetBuilding(type).footprintTiles * cellSize;
        ghostObj = new GameObject("Building_Placement_Ghost");

        GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.transform.SetParent(ghostObj.transform, false);
        pad.transform.localScale = new Vector3(size, 0.1f, size);
        pad.transform.localPosition = new Vector3(0f, 0.05f, 0f);

        GameObject prefab = WorldDecorator.Instance != null ? WorldDecorator.Instance.ResolveBuildingPrefab(type, worker.teamId) : null;
        if (prefab != null) Instantiate(prefab, ghostObj.transform, false);

        // Raycasts must pass through the ghost.
        foreach (var col in ghostObj.GetComponentsInChildren<Collider>()) Destroy(col);
        ghostRenderers = ghostObj.GetComponentsInChildren<Renderer>();
        SetGhostTint(true);
        BuildingFeedbackTween.Preview(ghostObj.transform);

        if (AoEHUDManager.Instance != null)
        {
            AoEHUDManager.Instance.ShowStatusMessage(type == BuildingType.Wall
                ? "Click, or drag to lay a line of Wall. Right-click or ESC to finish."
                : $"Left-click to place {type}. Right-click or ESC to cancel.");
        }
    }

    public void CancelPlacement()
    {
        wallDragStart = null;
        ClearWallPads();
        if (ghostObj != null)
        {
            Destroy(ghostObj);
            ghostObj = null;
        }
        IsPlacing = false;
        activeWorker = null;
    }

    private void Update()
    {
        if (!IsPlacing || ghostObj == null || Mouse.current == null || EscMenuUI.IsOpen) return;

        // Cancel on Escape or Right-click
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CancelPlacement();
            if (AoEHUDManager.Instance != null)
                AoEHUDManager.Instance.ShowStatusMessage("Placement cancelled.");
            return;
        }

        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            CancelPlacement();
            if (AoEHUDManager.Instance != null)
                AoEHUDManager.Instance.ShowStatusMessage("Placement cancelled.");
            return;
        }

        // Raycast against ground plane
        Vector2 mousePos = Mouse.current.position.ReadValue();
        Ray ray = Camera.main.ScreenPointToRay(mousePos);
        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);

        if (groundPlane.Raycast(ray, out float enter))
        {
            Vector3 hitPoint = ray.GetPoint(enter);
            Vector3 snappedPos = SnapToFootprint(activeBuildingType, hitPoint);
            snappedPos.y = MapVisualBuilder.GetTerrainHeightAtWorld(snappedPos);
            ghostObj.transform.position = snappedPos;

            bool isValid = CheckPlacementValidity(snappedPos);
            if (isValid != ghostTintValid) { SetGhostTint(isValid); if (!isValid) BuildingFeedbackTween.PreviewInvalid(ghostObj.transform); }

            if (activeBuildingType == BuildingType.Wall)
            {
                UpdateWallDrag(snappedPos);
                return;
            }

            // Place on left click
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                {
                    return;
                }

                if (isValid)
                {
                    PlaceBuilding(snappedPos);
                }
                else
                {
                    if (AoEHUDManager.Instance != null)
                        AoEHUDManager.Instance.ShowStatusMessage("❌ Cannot build here! Location is occupied, obstructed, or out of bounds.");
                }
            }
        }
    }

    private void UpdateWallDrag(Vector3 cursor)
    {
        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            wallDragStart = cursor;
        }
        if (wallDragStart == null) return;

        var line = WallLine(wallDragStart.Value, cursor);
        ShowWallPads(line);
        if (!Mouse.current.leftButton.wasReleasedThisFrame) return;

        wallDragStart = null;
        ClearWallPads();
        PlaceWallLine(line);
    }

    /// <summary>Wall tile centres from <paramref name="from"/> to <paramref name="to"/>: a straight run along the longer axis.</summary>
    private static List<Vector3> WallLine(Vector3 from, Vector3 to)
    {
        float cell = GridManager.Instance != null ? GridManager.Instance.nodeRadius * 2f : 1f;
        Vector3 d = to - from;
        int n = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.z)) / cell);
        var tiles = new List<Vector3>(n + 1);
        for (int i = 0; i <= n; i++)
        {
            Vector3 p = SnapToFootprint(BuildingType.Wall, n == 0 ? from : Vector3.Lerp(from, to, (float)i / n));
            if (tiles.Count == 0 || (tiles[tiles.Count - 1] - p).sqrMagnitude > 0.01f) tiles.Add(p);
        }
        return tiles;
    }

    private void ShowWallPads(List<Vector3> line)
    {
        float cell = GridManager.Instance != null ? GridManager.Instance.nodeRadius * 2f : 1f;
        while (wallPads.Count < line.Count)
        {
            var pad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(pad.GetComponent<Collider>());
            pad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            pad.transform.localScale = new Vector3(cell * 0.9f, cell * 0.9f, 1f);
            wallPads.Add(pad);
        }
        for (int i = 0; i < wallPads.Count; i++)
        {
            bool on = i < line.Count;
            wallPads[i].SetActive(on);
            if (!on) continue;
            Vector3 p = line[i];
            p.y = MapVisualBuilder.GetTerrainHeightAtWorld(p) + 0.05f;
            wallPads[i].transform.position = p;
            wallPads[i].GetComponent<Renderer>().sharedMaterial = IsPlacementLocationValid(BuildingType.Wall, line[i], activeWorker.teamId, out _) ? padValid : padInvalid;
        }
    }

    private void ClearWallPads()
    {
        foreach (var pad in wallPads) if (pad != null) Destroy(pad);
        wallPads.Clear();
    }

    private void PlaceWallLine(List<Vector3> line)
    {
        WorkerUnit worker = activeWorker;
        if (worker == null || worker.IsDead) { CancelPlacement(); return; }
        bool client = RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority;
        var cost = GameData.GetBuilding(BuildingType.Wall).cost;
        var eco = PlayerEconomy.Instance.GetEconomy(worker.teamId);
        int placed = 0, wood = eco.wood;
        foreach (var tile in line)
        {
            Vector3 pos = tile;
            pos.y = MapVisualBuilder.GetTerrainHeightAtWorld(pos);
            if (wood < cost.wood || !IsPlacementLocationValid(BuildingType.Wall, pos, worker.teamId, out _)) continue;
            bool ok = client
                ? NetworkedActionRequest.Instance != null && NetworkedActionRequest.Instance.RequestBuildAuthoritative(worker.teamId, worker.unitId, BuildingType.Wall, pos)
                : worker.CommandBuildBuilding(BuildingType.Wall, pos);
            if (!ok) continue;
            placed++;
            wood -= cost.wood; // a client's economy updates only when the host replies
        }
        if (AoEHUDManager.Instance != null)
            AoEHUDManager.Instance.ShowStatusMessage(placed > 0
                ? $"🏗️ {placed} wall segment(s) queued. Drag again for more; right-click or ESC to finish."
                : "❌ Cannot build here! Location is occupied, obstructed, or out of bounds.");
    }

    private void SetGhostTint(bool valid)
    {
        ghostTintValid = valid;
        Material m = valid ? validMaterial : invalidMaterial;
        foreach (var r in ghostRenderers)
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int k = 0; k < mats.Length; k++) mats[k] = m;
            r.sharedMaterials = mats;
        }
    }

    private bool CheckPlacementValidity(Vector3 center)
    {
        // F3 3.3: the same grid-driven check used by the host's authoritative BUILD execution and
        // the AI validator — no more separate Physics.OverlapBox + collider-name guessing here.
        string teamId = activeWorker != null ? activeWorker.teamId : "Player1";
        if (!BuildingPlacementManager.IsPlacementLocationValid(activeBuildingType, center, teamId, out _))
        {
            return false;
        }

        if (activeWorker != null && !PlayerEconomy.Instance.CanAfford(GameData.GetBuilding(activeBuildingType).cost, 0, activeWorker.teamId))
        {
            return false;
        }

        return true;
    }

    private void PlaceBuilding(Vector3 position)
    {
        position.y = MapVisualBuilder.GetTerrainHeightAtWorld(position);
        if (activeWorker == null || activeWorker.IsDead)
        {
            CancelPlacement();
            return;
        }

        BuildingType typeToBuild = activeBuildingType;
        WorkerUnit workerToUse = activeWorker;
        CancelPlacement();

        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            NetworkedActionRequest.Instance?.RequestBuildAuthoritative(workerToUse.teamId, workerToUse.unitId, typeToBuild, position);
            if (typeToBuild == BuildingType.Wall) StartPlacement(typeToBuild, workerToUse);
            if (AoEHUDManager.Instance != null)
            {
                AoEHUDManager.Instance.ShowStatusMessage($"🏗️ {workerToUse.teamId} Worker dispatched to construct {typeToBuild} at ({position.x:F0}, {position.z:F0})!");
            }
            return;
        }

        bool success = workerToUse.CommandBuildBuilding(typeToBuild, position);
        if (success && typeToBuild == BuildingType.Wall) StartPlacement(typeToBuild, workerToUse); // keep laying the wall until cancelled or broke
        if (success && AoEHUDManager.Instance != null)
        {
            AoEHUDManager.Instance.ShowStatusMessage($"🏗️ {workerToUse.teamId} Worker dispatched to construct {typeToBuild} at ({position.x:F0}, {position.z:F0})!");
        }
    }

    /// <summary>Data-driven gate (buildings.json): constructible, age, prerequisite buildings, cost.
    /// Does NOT check position — see IsPlacementLocationValid for that (F3 3.3: kept separate so
    /// StartPlacement can gate the button before the player has even picked a spot).</summary>
    public static bool CanStartBuilding(BuildingType type, string teamId, out string reason)
    {
        var d = GameData.GetBuilding(type);
        var eco = PlayerEconomy.Instance.GetEconomy(teamId);
        reason = null;

        if (d.isStartingBuilding) reason = $"{type} cannot be constructed.";
        else if (eco.currentAge < d.minAge) reason = $"{type} requires Age {d.minAge} (current: Age {eco.currentAge}).";
        else if (!PlayerEconomy.Instance.CanAfford(d.cost, 0, teamId)) reason = $"{type} needs {GameData.FormatCost(d.cost)}.";
        else if (d.prerequisites != null)
        {
            foreach (string p in d.prerequisites)
            {
                if (System.Enum.TryParse(p, out BuildingType req) && !PlayerEconomy.TeamHasBuilding(teamId, req))
                {
                    reason = $"{type} requires a {p}.";
                    break;
                }
            }
        }
        return reason == null;
    }

    /// <summary>
    /// F3 3.3: the ONE placement-location check (map bounds, owned build region, full
    /// buildings.json footprint against water/bridge/obstruction) — shared by the human HUD ghost
    /// (this file), the network host's authoritative BUILD execution (WorkerUnit.CommandBuildBuilding,
    /// reached both from a local player and from NetworkedActionRequest on behalf of a client), and
    /// the AI action-plan validator (GameActionValidator.ValidateBuild). Before this fix, the host's
    /// BUILD path for a network CLIENT skipped position validation entirely — a client could request
    /// a build tile anywhere, including inside another building or in enemy territory.
    /// </summary>
    public static bool IsPlacementLocationValid(BuildingType type, Vector2Int tile, string teamId, out string reason)
    {
        GetGridFrame(out int mapW, out int mapH, out float cellSize);
        if (!CoordinateUtility.IsInBounds(tile, mapW, mapH))
        {
            reason = $"({tile.x}, {tile.y}) is out of map bounds.";
            return false;
        }
        // Same world centre the executor builds at (AiCommanderPanel → CommandBuildBuilding snaps it too).
        return IsPlacementLocationValid(type, CoordinateUtility.GridToWorld(tile, mapW, mapH, cellSize), teamId, out reason);
    }

    /// <summary>Valid placement tiles in square rings around <paramref name="origin"/>, nearest ring first.</summary>
    public static IEnumerable<Vector2Int> ValidTilesAround(BuildingType type, string teamId, Vector2Int origin, int maxRadius, int minRadius = 1)
    {
        for (int r = minRadius; r <= maxRadius; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue; // ring perimeter only
                    var tile = new Vector2Int(origin.x + dx, origin.y + dy);
                    if (IsPlacementLocationValid(type, tile, teamId, out _)) yield return tile;
                }
    }

    /// <summary>
    /// Aligns a building centre to the tile grid so its footprint covers whole tiles: an even footprint
    /// centres on a tile corner, an odd one on a tile centre. Placement checks, the grid stamp and the
    /// site all use this centre, so the validated tiles are exactly the tiles the building covers.
    /// </summary>
    public static Vector3 SnapToFootprint(BuildingType type, Vector3 worldPos)
    {
        GetGridFrame(out int mapW, out int mapH, out float cellSize);
        Vector3 origin = CoordinateUtility.GetWorldOrigin(mapW, mapH, cellSize);
        bool even = GameData.GetBuilding(type).footprintTiles % 2 == 0;
        float gx = (worldPos.x - origin.x) / cellSize;
        float gz = (worldPos.z - origin.z) / cellSize;
        // Floor(x + 0.5), not Mathf.Round: banker's rounding would send a tile centre to either corner by parity.
        gx = even ? Mathf.Floor(gx + 0.5f) : Mathf.Floor(gx) + 0.5f;
        gz = even ? Mathf.Floor(gz + 0.5f) : Mathf.Floor(gz) + 0.5f;
        return new Vector3(origin.x + gx * cellSize, worldPos.y, origin.z + gz * cellSize);
    }

    private static void GetGridFrame(out int mapW, out int mapH, out float cellSize)
    {
        var gm = GridManager.Instance;
        mapW = gm != null ? gm.gridSizeX : 112;
        mapH = gm != null ? gm.gridSizeY : 112;
        cellSize = gm != null ? gm.nodeRadius * 2f : 1f;
    }

    /// <summary>World-space placement check. The position is snapped with SnapToFootprint first.</summary>
    public static bool IsPlacementLocationValid(BuildingType type, Vector3 worldPos, string teamId, out string reason)
    {
        reason = null;
        var gm = GridManager.Instance;
        GetGridFrame(out int mapW, out int mapH, out float cellSize);
        Vector3 center = SnapToFootprint(type, worldPos);
        Vector2Int tile = CoordinateUtility.WorldToGrid(center, mapW, mapH, cellSize);

        if (!CoordinateUtility.IsInBounds(tile, mapW, mapH))
        {
            reason = $"({tile.x}, {tile.y}) is out of map bounds.";
            return false;
        }

        if (gm != null && gm.Context != null && gm.Context.Topology != null)
        {
            int playerIndex = (teamId == "Player2") ? 1 : 0;
            if (!gm.Context.Topology.IsInsideOwnedBuildRegion(tile, playerIndex))
            {
                reason = $"({tile.x}, {tile.y}) is outside {teamId}'s owned build region.";
                return false;
            }
        }

        int footprint = GameData.GetBuilding(type).footprintTiles;
        Vector3 origin = CoordinateUtility.GetWorldOrigin(mapW, mapH, cellSize);
        int minX = Mathf.RoundToInt((center.x - origin.x) / cellSize - footprint * 0.5f);
        int minY = Mathf.RoundToInt((center.z - origin.z) / cellSize - footprint * 0.5f);
        for (int fx = minX; fx < minX + footprint; fx++)
        {
            for (int fy = minY; fy < minY + footprint; fy++)
            {
                if (!CoordinateUtility.IsInBounds(fx, fy, mapW, mapH))
                {
                    reason = $"Footprint cell ({fx}, {fy}) extends out of map bounds.";
                    return false;
                }
                Node n = gm != null ? gm.GetNode(fx, fy) : null;
                if (n == null || !n.isWalkable)
                {
                    reason = $"Footprint cell ({fx}, {fy}) is obstructed or unwalkable.";
                    return false;
                }
                if (n.terrainType == TerrainType.Water)
                {
                    reason = $"Footprint cell ({fx}, {fy}) is on water.";
                    return false;
                }
                if (n.terrainType == TerrainType.Bridge)
                {
                    reason = $"Footprint cell ({fx}, {fy}) would block a bridge crossing.";
                    return false;
                }
            }
        }

        // The grid blocks only footprints, so keep a free ring to the next obstacle: models never merge and
        // units can always pass between two buildings.
        int gap = type == BuildingType.Wall ? 0 : GridManager.BuildingGapTiles; // wall segments are meant to touch
        for (int fx = minX - gap; fx < minX + footprint + gap; fx++)
        {
            for (int fy = minY - gap; fy < minY + footprint + gap; fy++)
            {
                Node n = gm != null ? gm.GetNode(fx, fy) : null;
                if (n != null && !n.isWalkable && n.terrainType != TerrainType.Water)
                {
                    reason = $"Too close to another building or resource at ({fx}, {fy}).";
                    return false;
                }
            }
        }

        return true;
    }
}
