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
    private Renderer ghostRenderer;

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

        if (type == BuildingType.TownCenter)
        {
            if (AoEHUDManager.Instance != null)
                AoEHUDManager.Instance.ShowStatusMessage("ℹ️ Town Center is a unique initial fortress and cannot be constructed.");
            return;
        }

        // Section 13.8: Building Age Gating Check (Stable, Siege, Observatory, Academy require Age II)
        int reqAge = GetRequiredAgeForBuilding(type);
        int curAge = (PlayerEconomy.Instance != null) ? PlayerEconomy.Instance.GetEconomy(worker.teamId).currentAge : 1;
        if (curAge < reqAge)
        {
            string ageName = reqAge switch { 2 => "Feudal Age (Age II)", 3 => "Imperial Age (Age III)", _ => $"Age {reqAge}" };
            if (AoEHUDManager.Instance != null)
                AoEHUDManager.Instance.ShowStatusMessage($"❌ {type} requires {ageName}! (Current: Age {curAge})");
            Debug.LogWarning($"[BuildingPlacement] ❌ Cannot place {type}! Requires Age {reqAge}, but {worker.teamId} is Age {curAge}");
            return;
        }

        ResourceCost cost = WorkerUnit.GetBuildingCost(type);
        if (!PlayerEconomy.Instance.CanAfford(cost, 0, worker.teamId))
        {
            if (AoEHUDManager.Instance != null)
                AoEHUDManager.Instance.ShowStatusMessage($"❌ Insufficient resources for {type}! Requires: {FormatCost(cost)}");
            return;
        }

        CancelPlacement();

        activeBuildingType = type;
        activeWorker = worker;
        IsPlacing = true;

        Vector3 scale = (type == BuildingType.TownCenter) ? new Vector3(3f, 2f, 3f) : new Vector3(2.5f, 2f, 2.5f);
        ghostObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ghostObj.name = "Building_Placement_Ghost";
        ghostObj.transform.localScale = scale;
        
        // Remove collider so raycasts pass through ghost
        Collider c = ghostObj.GetComponent<Collider>();
        if (c != null) Destroy(c);

        ghostRenderer = ghostObj.GetComponent<Renderer>();
        if (ghostRenderer != null)
        {
            ghostRenderer.material = validMaterial;
        }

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
        if (!IsPlacing || ghostObj == null || Mouse.current == null) return;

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

            bool isValid = CheckPlacementValidity(snappedPos, ghostObj.transform.localScale);
            if (ghostRenderer != null)
            {
                ghostRenderer.material = isValid ? validMaterial : invalidMaterial;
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

    private bool CheckPlacementValidity(Vector3 center, Vector3 size)
    {
        // 1. Dynamic Map boundaries (Section 134 & G14)
        float halfW = GridManager.Instance != null ? (GridManager.Instance.gridSizeX * 0.5f - 2f) : 17f;
        float halfH = GridManager.Instance != null ? (GridManager.Instance.gridSizeY * 0.5f - 2f) : 17f;
        if (Mathf.Abs(center.x) > halfW || Mathf.Abs(center.z) > halfH) return false;

        // 2. Obstacle / entity overlap check
        Collider[] overlaps = Physics.OverlapBox(center, size * 0.45f);
        foreach (var col in overlaps)
        {
            if (col == null || col.gameObject == ghostObj) continue;
            string n = col.name;
            if (n.Contains("Ground") || n.Contains("Fog") || n.Contains("Selection") || n.Contains("Ghost")) continue;

            if (col.GetComponentInParent<Building>() != null ||
                col.GetComponentInParent<ResourceNode>() != null ||
                col.GetComponentInParent<ArithmeticObelisk>() != null ||
                n.Contains("TownCenter") || n.Contains("Barracks") || n.Contains("Node") || n.Contains("Forest"))
            {
                return false;
            }
        }

        // 3. Terrain check: scan ALL grid cells in the building footprint (not just center)
        // A building 2.5x2.5m occupies ~3x3 grid cells; any water/bridge/unwalkable blocks placement
        if (GridManager.Instance != null)
        {
            float footprintHalfX = size.x * 0.5f;
            float footprintHalfZ = size.z * 0.5f;
            float nodeDiam = GridManager.Instance.nodeRadius * 2f;
            int stepsX = Mathf.CeilToInt(footprintHalfX / nodeDiam);
            int stepsZ = Mathf.CeilToInt(footprintHalfZ / nodeDiam);

            for (int ix = -stepsX; ix <= stepsX; ix++)
            {
                for (int iz = -stepsZ; iz <= stepsZ; iz++)
                {
                    Vector3 samplePos = center + new Vector3(ix * nodeDiam, 0, iz * nodeDiam);
                    Node n = GridManager.Instance.NodeFromWorldPoint(samplePos);
                    if (n != null)
                    {
                        if (!n.isWalkable || n.terrainType == TerrainType.Water || n.terrainType == TerrainType.Bridge)
                        {
                            return false;
                        }
                    }
                }
            }
        }

        // 3. Economy check
        if (activeWorker != null && !PlayerEconomy.Instance.CanAfford(WorkerUnit.GetBuildingCost(activeBuildingType), 0, activeWorker.teamId))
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

    private string FormatCost(ResourceCost cost)
    {
        string s = "";
        if (cost.wood > 0) s += $"{cost.wood} Wood ";
        if (cost.food > 0) s += $"{cost.food} Food ";
        if (cost.gold > 0) s += $"{cost.gold} Gold ";
        return s.Trim();
    }

    public static int GetRequiredAgeForBuilding(BuildingType type)
    {
        switch (type)
        {
            case BuildingType.TownCenter:    return 1;
            case BuildingType.Barracks:      return 1;
            case BuildingType.ArcheryRange:  return 1;
            case BuildingType.Stable:        return 2;
            case BuildingType.SiegeWorkshop: return 2;
            case BuildingType.Observatory:   return 1;
            case BuildingType.Academy:       return 1;
            default: return 1;
        }
    }
}
