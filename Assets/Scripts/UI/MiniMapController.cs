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
    private Color[] mapPixels;
    private const int TexRes = 128;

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
            mapPixels = new Color[TexRes * TexRes];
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
        RenderMiniMap();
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

        // 1. Shroud background by local player's Fog of War
        Color shroudColor = new Color(0.04f, 0.04f, 0.05f, 1f); // Deep fog of war black
        Color exploredColor = new Color(0.13f, 0.12f, 0.10f, 1f); // Scouted territory parchment
        Color visibleColor = new Color(0.24f, 0.22f, 0.17f, 1f); // Active sight terrain

        string localTeam = (FogOfWarManager.Instance != null) ? FogOfWarManager.Instance.localPlayerTeam : "Player1";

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

                if (fs == FogState.Unexplored)
                {
                    mapPixels[y * TexRes + x] = shroudColor;
                }
                else if (fs == FogState.Explored)
                {
                    mapPixels[y * TexRes + x] = exploredColor;
                }
                else
                {
                    mapPixels[y * TexRes + x] = visibleColor;
                }
            }
        }

        // 2. Plot Resource Nodes (Only if Explored or Visible)
        ResourceNode[] resources = FindObjectsByType<ResourceNode>();
        foreach (var r in resources)
        {
            if (r == null || r.IsDepleted) continue;

            if (FogOfWarManager.Instance != null)
            {
                FogState fs = FogOfWarManager.Instance.GetTileStateAtWorldPos(localTeam, r.transform.position);
                if (fs == FogState.Unexplored) continue; // Hidden in shroud
            }

            Color rCol = Color.yellow;
            if (r.resourceType == ResourceType.Wood) rCol = new Color(0.2f, 0.8f, 0.3f);
            else if (r.resourceType == ResourceType.Food) rCol = new Color(0.9f, 0.6f, 0.2f);
            else if (r.resourceType == ResourceType.Gold) rCol = new Color(1f, 0.85f, 0.15f);

            PlotMarker(r.transform.position, rCol, 2);
        }

        // 3. Plot Buildings (Friendly always; Enemy only if Explored or Visible)
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            if (b == null || b.IsDestroyed) continue;

            if (b.teamId != localTeam && FogOfWarManager.Instance != null)
            {
                FogState fs = FogOfWarManager.Instance.GetTileStateAtWorldPos(localTeam, b.transform.position);
                if (fs == FogState.Unexplored) continue; // Uncharted enemy building hidden!
            }

            Color bCol = (b.teamId == localTeam) ? new Color(0.2f, 0.65f, 1f) : new Color(1f, 0.25f, 0.25f);
            PlotMarker(b.transform.position, bCol, 3);
        }

        // 4. Plot Units (Friendly always; Enemy ONLY if actively Visible)
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u == null || u.IsDead) continue;

            if (u.teamId != localTeam && FogOfWarManager.Instance != null)
            {
                bool isVis = FogOfWarManager.Instance.IsTileVisible(localTeam, u.transform.position);
                if (!isVis) continue; // Enemy unit hidden in fog!
            }

            Color uCol = (u.teamId == localTeam) ? new Color(0.4f, 0.8f, 1f) : new Color(1f, 0.35f, 0.35f);
            PlotMarker(u.transform.position, uCol, 1);
        }

        mapTexture.SetPixels(mapPixels);
        mapTexture.Apply();
    }

    private void PlotMarker(Vector3 worldPos, Color color, int size)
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

    private void UpdateCameraViewportBox()
    {
        if (cameraViewportBox == null || Camera.main == null || miniMapRect == null) return;

        Vector3 camPos = Camera.main.transform.position;
        float u = Mathf.Clamp01((camPos.x + worldSize * 0.5f) / worldSize);
        float v = Mathf.Clamp01((camPos.z + worldSize * 0.5f) / worldSize);

        float mmW = miniMapRect.rect.width;
        float mmH = miniMapRect.rect.height;

        cameraViewportBox.anchoredPosition = new Vector2((u - 0.5f) * mmW, (v - 0.5f) * mmH);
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
            float zOffset = currentCam.y * 0.78f; // ~52-degree isometric pitch offset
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
