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
        mapTexture = new Texture2D(TexRes, TexRes, TextureFormat.RGBA32, false);
        mapTexture.filterMode = FilterMode.Point;
        mapPixels = new Color[TexRes * TexRes];
        if (miniMapImage != null)
        {
            miniMapImage.texture = mapTexture;
        }
    }

    private void LateUpdate()
    {
        RenderMiniMap();
        UpdateCameraViewportBox();
    }

    private void RenderMiniMap()
    {
        if (mapTexture == null || mapPixels == null) return;

        // 1. Clear background to dark parchment/earth color
        Color earthColor = new Color(0.18f, 0.16f, 0.12f, 0.95f);
        Color centerZoneColor = new Color(0.24f, 0.20f, 0.28f, 0.95f); // Contested Center tint

        for (int y = 0; y < TexRes; y++)
        {
            for (int x = 0; x < TexRes; x++)
            {
                // Highlight central circle/diamond
                float dx = (x - TexRes / 2f) / (TexRes / 2f);
                float dy = (y - TexRes / 2f) / (TexRes / 2f);
                if (dx * dx + dy * dy < 0.12f)
                {
                    mapPixels[y * TexRes + x] = centerZoneColor;
                }
                else
                {
                    mapPixels[y * TexRes + x] = earthColor;
                }
            }
        }

        // 2. Plot Resource Nodes
        ResourceNode[] resources = FindObjectsByType<ResourceNode>();
        foreach (var r in resources)
        {
            if (r == null || r.IsDepleted) continue;
            Color rCol = Color.yellow;
            if (r.resourceType == ResourceType.Wood) rCol = new Color(0.2f, 0.8f, 0.3f);
            else if (r.resourceType == ResourceType.Food) rCol = new Color(0.9f, 0.6f, 0.2f);
            else if (r.resourceType == ResourceType.Gold) rCol = new Color(1f, 0.85f, 0.15f);

            PlotMarker(r.transform.position, rCol, 2);
        }

        // 3. Plot Buildings
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            if (b == null || b.IsDestroyed) continue;
            Color bCol = (b.teamId == "Player1") ? new Color(0.2f, 0.65f, 1f) : new Color(1f, 0.25f, 0.25f);
            PlotMarker(b.transform.position, bCol, 3);
        }

        // 4. Plot Units
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u == null || u.IsDead) continue;
            Color uCol = (u.teamId == "Player1") ? new Color(0.4f, 0.8f, 1f) : new Color(1f, 0.35f, 0.35f);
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
            float normX = (localPoint.x / miniMapRect.rect.width) + 0.5f;
            float normY = (localPoint.y / miniMapRect.rect.height) + 0.5f;

            float worldX = (normX - 0.5f) * worldSize;
            float worldZ = (normY - 0.5f) * worldSize;

            Vector3 currentCam = Camera.main.transform.position;
            Camera.main.transform.position = new Vector3(worldX, currentCam.y, worldZ - 8f); // Offset for isometric angle
        }
    }
}
