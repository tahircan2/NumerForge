using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// MiniMapController: Renders an interactive Age of Empires style mini-map radar.
/// Shows friendly bases, discovered enemy units, resource nodes, and active camera viewport.
/// Supports clicking/dragging to pan the main camera.
/// </summary>
public class MiniMapController : MonoBehaviour, IPointerDownHandler, IDragHandler
{
    [Header("MiniMap Settings")]
    public float worldSize = 24f; // Map extends from -12 to +12
    public RectTransform miniMapRect;
    public RawImage miniMapImage;
    public RectTransform cameraViewportBox;

    private Texture2D mapTexture;
    private Color32[] mapPixels;
    private const int TexRes = 128;

    // 10 Hz mini-map radar update ticker
    private const float MiniMapInterval = 0.1f;
    private float updateTimer = 0f;

    private static readonly Color32 ShroudColor = new Color32(10, 10, 13, 255);
    private static readonly Color32 ExploredColor = new Color32(33, 30, 25, 255);
    private static readonly Color32 VisibleColor = new Color32(61, 56, 43, 255);
    private static readonly Color32 ColWood = new Color32(51, 204, 76, 255);
    private static readonly Color32 ColFood = new Color32(230, 153, 51, 255);
    private static readonly Color32 ColGold = new Color32(255, 217, 38, 255);
    private static readonly Color32 ColDefaultRes = new Color32(255, 255, 0, 255);
    private static readonly Color32 ColFriendlyBld = new Color32(51, 166, 255, 255);
    private static readonly Color32 ColEnemyBld = new Color32(255, 64, 64, 255);
    private static readonly Color32 ColFriendlyUnit = new Color32(102, 204, 255, 255);
    private static readonly Color32 ColEnemyUnit = new Color32(255, 89, 89, 255);

    private void Awake()
    {
        if (miniMapRect == null) miniMapRect = GetComponent<RectTransform>();
        SetupTexture();
    }

    private void SetupTexture()
    {
        if (mapTexture == null)
        {
            mapTexture = new Texture2D(TexRes, TexRes, TextureFormat.RGBA32, false);
            mapTexture.filterMode = FilterMode.Point;
            mapTexture.wrapMode = TextureWrapMode.Clamp;
            mapPixels = new Color32[TexRes * TexRes];
        }
        if (miniMapImage == null) miniMapImage = GetComponent<RawImage>();
        if (miniMapImage != null)
        {
            miniMapImage.texture = mapTexture;
        }
    }

    private void Start()
    {
        UpdateWorldSizeFromGrid();
    }

    public void UpdateWorldSizeFromGrid()
    {
        if (GridManager.Instance != null && GridManager.Instance.Context != null)
        {
            worldSize = GridManager.Instance.Context.Width * GridManager.Instance.Context.CellSize;
        }
        else if (GridManager.Instance != null)
        {
            worldSize = GridManager.Instance.gridSizeX * GridManager.Instance.nodeRadius * 2f;
        }
    }

    private void LateUpdate()
    {
        if (GridManager.Instance != null && GridManager.Instance.Context != null && Mathf.Abs(worldSize - (GridManager.Instance.Context.Width * GridManager.Instance.Context.CellSize)) > 0.1f)
        {
            UpdateWorldSizeFromGrid();
        }

        updateTimer += Time.deltaTime;
        if (updateTimer >= MiniMapInterval)
        {
            updateTimer = 0f;
            RenderMiniMap();
        }

        UpdateCameraViewportBox();
    }

    private void RenderMiniMap()
    {
        if (mapTexture == null || mapPixels == null) SetupTexture();
        if (miniMapImage == null) miniMapImage = GetComponent<RawImage>();
        if (miniMapImage != null && miniMapImage.texture != mapTexture)
        {
            miniMapImage.texture = mapTexture;
        }
        if (mapTexture == null || mapPixels == null) return;

        // Dynamic player team resolution
        string localTeam = "Player1";
        if (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam))
            localTeam = SelectionManager.Instance.playerTeam;
        else if (FogOfWarManager.Instance != null && !string.IsNullOrEmpty(FogOfWarManager.Instance.localPlayerTeam))
            localTeam = FogOfWarManager.Instance.localPlayerTeam;

        // 1. Shroud background by local player's Fog of War
        for (int y = 0; y < TexRes; y++)
        {
            float wz = ((float)y / TexRes - 0.5f) * worldSize;
            for (int x = 0; x < TexRes; x++)
            {
                float wx = ((float)x / TexRes - 0.5f) * worldSize;

                FogState fs = FogState.Visible;
                if (FogOfWarManager.Instance != null)
                {
                    fs = FogOfWarManager.Instance.GetTileStateAtWorldPos(localTeam, new Vector3(wx, 0, wz));
                }

                int pIdx = y * TexRes + x;
                mapPixels[pIdx] = fs switch
                {
                    FogState.Unexplored => ShroudColor,
                    FogState.Explored   => ExploredColor,
                    _                   => VisibleColor
                };
            }
        }

        // 2. Plot Resource Nodes (Use FogOfWarManager entity registry instead of FindObjectsByType)
        var resources = FogOfWarManager.RegisteredResources;
        foreach (var r in resources)
        {
            if (r == null || r.IsDepleted) continue;

            if (FogOfWarManager.Instance != null)
            {
                FogState fs = FogOfWarManager.Instance.GetTileStateAtWorldPos(localTeam, r.transform.position);
                if (fs == FogState.Unexplored) continue; // Hidden in shroud
            }

            Color32 rCol = r.resourceType switch
            {
                ResourceType.Wood => ColWood,
                ResourceType.Food => ColFood,
                ResourceType.Gold => ColGold,
                _ => ColDefaultRes
            };

            PlotMarker(r.transform.position, rCol, 2);
        }

        // 3. Plot Buildings (Use FogOfWarManager entity registry)
        var buildings = FogOfWarManager.RegisteredBuildings;
        foreach (var b in buildings)
        {
            if (b == null || b.IsDestroyed) continue;

            if (b.teamId != localTeam && FogOfWarManager.Instance != null)
            {
                if (!FogOfWarManager.Instance.IsTileVisible(localTeam, b.transform.position)) continue;
            }

            Color32 bCol = (b.teamId == localTeam) ? ColFriendlyBld : ColEnemyBld;
            PlotMarker(b.transform.position, bCol, 3);
        }

        // 4. Plot Units (Use FogOfWarManager entity registry)
        var units = FogOfWarManager.RegisteredUnits;
        foreach (var u in units)
        {
            if (u == null || u.IsDead) continue;

            if (u.teamId != localTeam && FogOfWarManager.Instance != null)
            {
                bool isVis = FogOfWarManager.Instance.IsTileVisible(localTeam, u.transform.position);
                if (!isVis) continue; // Enemy unit hidden in fog!
            }

            Color32 uCol = (u.teamId == localTeam) ? ColFriendlyUnit : ColEnemyUnit;
            PlotMarker(u.transform.position, uCol, 1);
        }

        mapTexture.SetPixels32(mapPixels);
        mapTexture.Apply(false);
    }

    private void PlotMarker(Vector3 worldPos, Color32 color, int size)
    {
        // World coordinates (-worldSize/2 to +worldSize/2) to Texture (0 to TexRes)
        float u = (worldPos.x + worldSize * 0.5f) / worldSize;
        float v = (worldPos.z + worldSize * 0.5f) / worldSize;

        int px = Mathf.Clamp((int)(u * TexRes), 0, TexRes - 1);
        int py = Mathf.Clamp((int)(v * TexRes), 0, TexRes - 1);

        for (int x = px - size; x <= px + size; x++)
        {
            for (int y = py - size; y <= py + size; y++)
            {
                if (x >= 0 && x < TexRes && y >= 0 && y < TexRes)
                {
                    mapPixels[y * TexRes + x] = color;
                }
            }
        }
    }

    private static Vector3 GroundPoint(Camera cam, Plane ground, float vx, float vy)
    {
        Ray ray = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
        return ground.Raycast(ray, out float enter) ? ray.GetPoint(enter) : ray.GetPoint(cam.farClipPlane);
    }

    private void UpdateCameraViewportBox()
    {
        if (cameraViewportBox == null || Camera.main == null || miniMapRect == null || worldSize <= 0f) return;

        Camera cam = Camera.main;
        // Intersect at the terrain height under the view centre, not y = 0, so the box does not drift on hills.
        Vector3 look = GroundPoint(cam, new Plane(Vector3.up, Vector3.zero), 0.5f, 0.5f);
        var ground = new Plane(Vector3.up, new Vector3(0f, MapVisualBuilder.GetTerrainHeightAtWorld(look), 0f));
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = GroundPoint(cam, ground, i & 1, i >> 1);
            minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
            minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
        }

        float mmW = miniMapRect.rect.width;
        float mmH = miniMapRect.rect.height;
        float half = worldSize * 0.5f;
        minX = Mathf.Clamp(minX, -half, half); maxX = Mathf.Clamp(maxX, -half, half);
        minZ = Mathf.Clamp(minZ, -half, half); maxZ = Mathf.Clamp(maxZ, -half, half);

        cameraViewportBox.sizeDelta = new Vector2((maxX - minX) / worldSize * mmW, (maxZ - minZ) / worldSize * mmH);
        cameraViewportBox.anchoredPosition = new Vector2((minX + maxX) * 0.5f / worldSize * mmW, (minZ + maxZ) * 0.5f / worldSize * mmH);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        PanCameraToMiniMapPoint(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        PanCameraToMiniMapPoint(eventData);
    }

    private void PanCameraToMiniMapPoint(PointerEventData eventData)
    {
        if (miniMapRect == null || Camera.main == null) return;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(miniMapRect, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
        {
            float normX = Mathf.Clamp01((localPoint.x / miniMapRect.rect.width) + 0.5f);
            float normY = Mathf.Clamp01((localPoint.y / miniMapRect.rect.height) + 0.5f);

            float worldX = (normX - 0.5f) * worldSize;
            float worldZ = (normY - 0.5f) * worldSize;

            Vector3 currentCam = Camera.main.transform.position;
            float zOffset = currentCam.z - GroundPoint(Camera.main, new Plane(Vector3.up, Vector3.zero), 0.5f, 0.5f).z;
            var rtsCam = FindAnyObjectByType<RTSCameraController>();
            float minX = rtsCam != null ? rtsCam.minBounds.x : -worldSize * 0.5f;
            float maxX = rtsCam != null ? rtsCam.maxBounds.x : worldSize * 0.5f;
            float minZ = rtsCam != null ? rtsCam.minBounds.y : -worldSize * 0.5f;
            float maxZ = rtsCam != null ? rtsCam.maxBounds.y : worldSize * 0.5f;

            Camera.main.transform.position = new Vector3(
                Mathf.Clamp(worldX, minX, maxX),
                currentCam.y,
                Mathf.Clamp(worldZ - zOffset, minZ, maxZ)
            );
        }
    }
}
