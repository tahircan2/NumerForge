using PrimeTween;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// MiniMapController: Renders an interactive Age of Empires style mini-map radar.
/// Shows friendly bases, discovered enemy units, resource nodes, and active camera viewport.
/// Supports clicking/dragging to pan the main camera.
/// </summary>
public class MiniMapController : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerEnterHandler, IPointerExitHandler
{
    [Header("MiniMap Settings")]
    public RectTransform miniMapRect;
    public RawImage miniMapImage;
    public RectTransform cameraViewportBox;

    // One texel per grid tile (texture = gridSizeX × gridSizeY); world rect from the grid, per axis.
    private Texture2D mapTexture;
    private Color32[] mapPixels;
    private Color32[] terrainPixels, exploredPixels;
    private float exploredGrade = -1f;
    private GameObject bakedRoot;
    private int texW, texH, markerScale = 1;
    private float cellSize = 1f, worldW = 1f, worldH = 1f;

    // 10 Hz mini-map radar update ticker
    private const float MiniMapInterval = 0.1f;
    private float updateTimer = 0f;

    private static readonly Color32 VisibleColor = new Color32(61, 56, 43, 255);
    private static readonly Color32 ColWood = new Color32(51, 204, 76, 255);
    private static readonly Color32 ColFood = new Color32(230, 153, 51, 255);
    private static readonly Color32 ColGold = new Color32(255, 217, 38, 255);
    private static readonly Color32 ColDefaultRes = new Color32(255, 255, 0, 255);
    private static readonly Color32 ColFriendlyBld = new Color32(51, 166, 255, 255);
    private static readonly Color32 ColEnemyBld = new Color32(255, 64, 64, 255);
    private static readonly Color32 ColEnemyGhost = new Color32(204, 90, 90, 255);
    private static readonly Color32 ColFriendlyUnit = new Color32(102, 204, 255, 255);
    private static readonly Color32 ColEnemyUnit = new Color32(255, 89, 89, 255);

    private void Awake()
    {
        Current = this;
        if (miniMapRect == null) miniMapRect = GetComponent<RectTransform>();
        if (miniMapImage == null) miniMapImage = GetComponent<RawImage>();
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
        if (mapTexture != null) Destroy(mapTexture);
    }

    // Follows the grid: a new map (any size or aspect) rebuilds the texture.
    private void SyncToGrid()
    {
        var gm = GridManager.Instance;
        int w = gm != null ? gm.gridSizeX : 1, h = gm != null ? gm.gridSizeY : 1;
        cellSize = gm != null ? gm.nodeRadius * 2f : 1f;
        worldW = w * cellSize;
        worldH = h * cellSize;
        if (mapTexture != null && texW == w && texH == h) return;

        if (mapTexture != null) Destroy(mapTexture);
        texW = w;
        texH = h;
        markerScale = Mathf.Max(1, Mathf.Max(w, h) / 128);
        mapTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        mapPixels = new Color32[w * h];
        terrainPixels = exploredPixels = null;
        bakedRoot = null;
        if (miniMapImage != null) miniMapImage.texture = mapTexture;
    }

    // One top-down orthographic render of the ground, river and bridges per generated map; fog only darkens it afterwards.
    private void BakeTerrain()
    {
        var root = GameObject.Find("MapVisuals");
        if (root == null || root == bakedRoot || mapTexture == null) return;
        bakedRoot = root;

        const int layer = 31;
        var shown = new List<(Transform t, int layer)>();
        foreach (var n in new[] { "TerrainChunks", "RiverWaterVisual", "Bridges" })
        {
            var t = root.transform.Find(n);
            if (t == null) continue;
            foreach (var x in t.GetComponentsInChildren<Transform>(true)) { shown.Add((x, x.gameObject.layer)); x.gameObject.layer = layer; }
        }

        var camGo = new GameObject("MiniMapBake");
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = worldH * 0.5f;
        cam.aspect = worldW / worldH;
        cam.cullingMask = 1 << layer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.1f, 0.1f, 0.12f);
        cam.nearClipPlane = 1f;
        cam.farClipPlane = 600f;
        cam.allowHDR = cam.allowMSAA = false;
        camGo.transform.SetPositionAndRotation(new Vector3(0f, 300f, 0f), Quaternion.Euler(90f, 0f, 0f));

        var rt = RenderTexture.GetTemporary(texW, texH, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rt;
        bool fog = RenderSettings.fog;
        RenderSettings.fog = false; // distance fog at the 300 m bake height would wash the map toward the fog colour
        cam.Render();
        RenderSettings.fog = fog;
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var read = new Texture2D(texW, texH, TextureFormat.RGBA32, false);
        read.ReadPixels(new Rect(0, 0, texW, texH), 0, 0);
        terrainPixels = read.GetPixels32();
        exploredGrade = -1f;
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        Destroy(read);
        Destroy(camGo);
        foreach (var (t, l) in shown) if (t != null) t.gameObject.layer = l;
    }

    private void LateUpdate()
    {
        SyncToGrid();
        BakeTerrain();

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
        if (mapTexture == null) return;
        var fog = FogOfWarManager.Instance;

        // Dynamic player team resolution
        string localTeam = "Player1";
        if (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam))
            localTeam = SelectionManager.Instance.playerTeam;
        else if (fog != null && !string.IsNullOrEmpty(fog.localPlayerTeam))
            localTeam = fog.localPlayerTeam;

        // Explored terrain graded like the main view (FogComposite); recomputed only when the bake or the setting changes.
        if (terrainPixels != null && exploredGrade != GameSettings.FogExplored)
        {
            exploredGrade = GameSettings.FogExplored;
            exploredPixels ??= new Color32[terrainPixels.Length];
            for (int i = 0; i < terrainPixels.Length; i++) exploredPixels[i] = FogComposite.GradeExplored(terrainPixels[i]);
        }
        Color32 exploredFlat = FogComposite.GradeExplored(VisibleColor);

        // 1. Shroud: pixel (x, y) is fog tile (x, y).
        for (int y = 0; y < texH; y++)
        {
            int row = y * texW;
            for (int x = 0; x < texW; x++)
            {
                FogState fs = fog != null ? fog.GetTileState(localTeam, x, y) : FogState.Visible;
                mapPixels[row + x] = fs switch
                {
                    FogState.Unexplored => FogComposite.ShroudOnScreen,
                    FogState.Explored   => terrainPixels != null ? exploredPixels[row + x] : exploredFlat,
                    _                   => terrainPixels != null ? terrainPixels[row + x] : VisibleColor
                };
            }
        }

        // 2. Resource nodes once discovered, with the stock last seen (a node depleted out of sight stays marked).
        foreach (var r in fog != null ? (IEnumerable<ResourceNode>)fog.LastSeenStock(localTeam).Keys : FogOfWarManager.RegisteredResources)
        {
            if (r == null || (fog != null ? fog.KnownStock(localTeam, r) : r.amountRemaining) <= 0) continue;

            Color32 rCol = r.resourceType switch
            {
                ResourceType.Wood => ColWood,
                ResourceType.Food => ColFood,
                ResourceType.Gold => ColGold,
                _ => ColDefaultRes
            };

            PlotMarker(r.transform.position, rCol, 2);
        }

        // 3. Own buildings live; enemy buildings from the same last-seen record the world draws.
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed) continue;
            if (b.teamId == localTeam || fog == null) PlotMarker(b.transform.position, b.teamId == localTeam ? ColFriendlyBld : ColEnemyBld, 3, b.teamId != localTeam);
        }
        if (fog != null)
        {
            // Seen now: live marker; a ghost (last seen, out of sight) is a hollow, muted diamond: same hue, reads as memory.
            foreach (var s in fog.LastSeenBuildings(localTeam).Values)
            {
                bool live = fog.IsFootprintVisible(localTeam, s.type, s.position);
                PlotMarker(s.position, live ? ColEnemyBld : ColEnemyGhost, 3, true, live);
            }
        }

        // 4. Enemy units only on a Visible tile.
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned) continue;
            if (u.teamId != localTeam && fog != null && !fog.IsTileVisible(localTeam, u.transform.position)) continue;

            Color32 uCol = (u.teamId == localTeam) ? ColFriendlyUnit : ColEnemyUnit;
            PlotMarker(u.transform.position, uCol, 2, u.teamId != localTeam);
        }

        mapTexture.SetPixels32(mapPixels);
        mapTexture.Apply(false);
    }

    private void PlotMarker(Vector3 worldPos, Color32 color, int size, bool enemy = false, bool live = true)
    {
        Vector2Int p = CoordinateUtility.ClampToBounds(CoordinateUtility.WorldToGrid(worldPos, texW, texH, cellSize), texW, texH);
        size *= markerScale;
        for (int x = Mathf.Max(0, p.x - size); x <= Mathf.Min(texW - 1, p.x + size); x++)
            for (int y = Mathf.Max(0, p.y - size); y <= Mathf.Min(texH - 1, p.y + size); y++)
            {
                int r = Mathf.Abs(x - p.x) + Mathf.Abs(y - p.y);
                if (enemy && (r > size || !live && r < size - markerScale)) continue;
                mapPixels[y * texW + x] = enemy && live && x == p.x && y == p.y ? new Color32(255,255,255,255) : color;
            }
    }

    private static Vector3 GroundPoint(Camera cam, Plane ground, float vx, float vy)
    {
        Ray ray = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
        return ground.Raycast(ray, out float enter) ? ray.GetPoint(enter) : ray.GetPoint(cam.farClipPlane);
    }

    private void UpdateCameraViewportBox()
    {
        if (cameraViewportBox == null || Camera.main == null || miniMapRect == null || worldW <= 0f || worldH <= 0f) return;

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
        float halfX = worldW * 0.5f, halfZ = worldH * 0.5f;
        minX = Mathf.Clamp(minX, -halfX, halfX); maxX = Mathf.Clamp(maxX, -halfX, halfX);
        minZ = Mathf.Clamp(minZ, -halfZ, halfZ); maxZ = Mathf.Clamp(maxZ, -halfZ, halfZ);

        cameraViewportBox.sizeDelta = new Vector2((maxX - minX) / worldW * mmW, (maxZ - minZ) / worldH * mmH);
        cameraViewportBox.anchoredPosition = new Vector2((minX + maxX) * 0.5f / worldW * mmW, (minZ + maxZ) * 0.5f / worldH * mmH);
    }

    public static MiniMapController Current { get; private set; }

    // Expanding, fading square at the world position; presentation only.
    public void Ping(Vector3 worldPos, Color color)
    {
        if (cameraViewportBox == null || worldW <= 0f || worldH <= 0f) return;
        var go = new GameObject("MiniMapPing", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(cameraViewportBox.parent, false);
        rt.anchoredPosition = new Vector2(worldPos.x / worldW * miniMapRect.rect.width, worldPos.z / worldH * miniMapRect.rect.height);
        rt.sizeDelta = new Vector2(10f, 10f);
        var img = go.GetComponent<UnityEngine.UI.Image>();
        img.raycastTarget = false;
        img.color = color;
        Tween.Custom(rt, new TweenSettings<float>(0f, 1f, PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiSlow * 3f, Ease.OutQuad)), (t, k) =>
        {
            t.localScale = Vector3.one * (1f + 2f * k);
            img.color = new Color(color.r, color.g, color.b, color.a * (1f - k));
        }).OnComplete(go, g => Destroy(g));
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        PanCameraToMiniMapPoint(eventData);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!EscMenuUI.IsOpen) HudOverlay.ShowTip(UiText.Format("minimap.legend"));
    }

    public void OnPointerExit(PointerEventData eventData) => HudOverlay.HideTip();

    public void OnDrag(PointerEventData eventData)
    {
        PanCameraToMiniMapPoint(eventData);
    }

    private void PanCameraToMiniMapPoint(PointerEventData eventData)
    {
        if (EscMenuUI.IsOpen || SelectionManager.IsTypingInField || miniMapRect == null || Camera.main == null) return;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(miniMapRect, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
        {
            float normX = Mathf.Clamp01((localPoint.x / miniMapRect.rect.width) + 0.5f);
            float normY = Mathf.Clamp01((localPoint.y / miniMapRect.rect.height) + 0.5f);

            float worldX = (normX - 0.5f) * worldW;
            float worldZ = (normY - 0.5f) * worldH;

            Vector3 currentCam = Camera.main.transform.position;
            float zOffset = currentCam.z - GroundPoint(Camera.main, new Plane(Vector3.up, Vector3.zero), 0.5f, 0.5f).z;
            var rtsCam = FindAnyObjectByType<RTSCameraController>();
            float minX = rtsCam != null ? rtsCam.minBounds.x : -worldW * 0.5f;
            float maxX = rtsCam != null ? rtsCam.maxBounds.x : worldW * 0.5f;
            float minZ = rtsCam != null ? rtsCam.minBounds.y : -worldH * 0.5f;
            float maxZ = rtsCam != null ? rtsCam.maxBounds.y : worldH * 0.5f;

            Camera.main.transform.position = new Vector3(
                Mathf.Clamp(worldX, minX, maxX),
                currentCam.y,
                Mathf.Clamp(worldZ - zOffset, minZ, maxZ)
            );
        }
    }
}
