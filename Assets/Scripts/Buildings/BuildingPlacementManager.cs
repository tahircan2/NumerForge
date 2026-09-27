using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

/// <summary>
/// Handles real-time RTS building placement mode.
/// Displays a grid-snapped ghost building that turns green when placement is valid
/// and red when obstructed or out of bounds. Left-click places, Right-click/ESC cancels.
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
    private Renderer[] ghostRenderers;
    private bool ghostTintValid;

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

        if (AoEHUDManager.Instance != null)
        {
            AoEHUDManager.Instance.ShowStatusMessage($"📍 Left-click to place {type}. Right-click or ESC to cancel.");
        }
    }

    public void CancelPlacement()
    {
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
            float gy = MapVisualBuilder.GetTerrainHeightAtWorld(hitPoint);
            Vector3 snappedPos = new Vector3(Mathf.Round(hitPoint.x), gy, Mathf.Round(hitPoint.z));
            ghostObj.transform.position = snappedPos;

            bool isValid = CheckPlacementValidity(snappedPos);
            if (isValid != ghostTintValid) SetGhostTint(isValid);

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
            if (AoEHUDManager.Instance != null)
            {
                AoEHUDManager.Instance.ShowStatusMessage($"🏗️ {workerToUse.teamId} Worker dispatched to construct {typeToBuild} at ({position.x:F0}, {position.z:F0})!");
            }
            return;
        }

        bool success = workerToUse.CommandBuildBuilding(typeToBuild, position);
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
        reason = null;
        var gm = GridManager.Instance;
        int mapW = gm != null ? gm.gridSizeX : 112;
        int mapH = gm != null ? gm.gridSizeY : 112;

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
        int half = footprint / 2;
        for (int fx = tile.x - half; fx <= tile.x + (footprint - 1 - half); fx++)
        {
            for (int fy = tile.y - half; fy <= tile.y + (footprint - 1 - half); fy++)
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

        return true;
    }

    /// <summary>World-space convenience overload of IsPlacementLocationValid.</summary>
    public static bool IsPlacementLocationValid(BuildingType type, Vector3 worldPos, string teamId, out string reason)
    {
        var gm = GridManager.Instance;
        float cellSize = gm != null ? gm.nodeRadius * 2f : 1f;
        int mapW = gm != null ? gm.gridSizeX : 112;
        int mapH = gm != null ? gm.gridSizeY : 112;
        Vector2Int tile = CoordinateUtility.WorldToGrid(worldPos, mapW, mapH, cellSize);
        return IsPlacementLocationValid(type, tile, teamId, out reason);
    }
}
