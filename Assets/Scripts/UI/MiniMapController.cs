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

    // Cartography is sharper than the fog grid; every sample still uses the authoritative tile state.
    private Texture2D mapTexture;
    private Color32[] mapPixels;
    private Color32[] terrainPixels, exploredPixels;
    private float exploredGrade = -1f;
    private GameObject bakedRoot;
    private int texW, texH, gridW, gridH;
    private readonly HashSet<int> resourceClusters = new HashSet<int>();
    private static Sprite pingRing;
    private float cellSize = 1f, worldW = 1f, worldH = 1f;

    // 10 Hz mini-map radar update ticker
    private const float MiniMapInterval = 0.1f;
    private float updateTimer = 0f;
    private FogState[] tileFog;

    private static readonly Color32 VisibleColor = new Color32(61, 56, 43, 255);
    private static readonly Color32 UnchartedColor = new Color32(13, 24, 41, 255);
    private static readonly Color32 ColWood = new Color32(131, 181, 119, 255);
    private static readonly Color32 ColFood = new Color32(231, 190, 122, 255);
    private static readonly Color32 ColGold = new Color32(250, 211, 102, 255);
    private static readonly Color32 ColDefaultRes = new Color32(199, 149, 235, 255);
    private static readonly Color32 ColFriendlyBld = new Color32(51, 166, 255, 255);
    private static readonly Color32 ColFriendlyUnit = new Color32(102, 204, 255, 255);
    // Red enemies read like the green woods for red-green colour blindness; the colour-blind map swaps them to orange (Okabe-Ito).
    private static Color32 ColEnemyBld => GameSettings.ColorblindMap ? new Color32(230, 120, 0, 255) : new Color32(255, 64, 64, 255);
    private static Color32 ColEnemyGhost => GameSettings.ColorblindMap ? new Color32(200, 140, 70, 255) : new Color32(204, 90, 90, 255);
    private static Color32 ColEnemyUnit => GameSettings.ColorblindMap ? new Color32(245, 165, 20, 255) : new Color32(255, 89, 89, 255);
    private static readonly string[] Tree = {"    #    ","   ###   ","  #####  ","   ###   ","  #####  "," ####### ","    #    ","    #    "};
    private static readonly string[] Wheat = {" #   # ","  # #  ","#  #  #"," # # # ","  ###  ","   #   ","   #   "};
    private static readonly string[] Ore = {"   ##   ","  ####  "," ##  ## ","###  ###"," ##  ## "};
    private static readonly string[] Essence = {"  ###  "," #   # ","#  #  #","# ##  #","#   ## "," #     ","  ###  "};
    private static readonly string[] Home = {"    #    ","   ###   ","  #####  "," ####### ","## ### ##","   # #   ","   # #   "};
    private static readonly string[] Castle = {"# #   # #","### # ###","### # ###","#########","#########","###   ###","###   ###"};
    private static readonly string[] Tower = {" # # # "," ##### ","  ###  ","  # #  ","  ###  ","  ###  "," ##### "};
    private static readonly string[] Friendly = {"   ###   "," ####### "," ####### ","#########","#########","#########"," ####### "," ####### ","   ###   "};
    private static readonly string[] Hostile = {"    #    ","   ###   ","  #####  "," ####### ","### # ###","    #    ","    #    ","    #    ","   ###   "};

    private void Awake()
    {
        Current = this;
        if (miniMapRect == null) miniMapRect = GetComponent<RectTransform>();
        if (miniMapImage == null) miniMapImage = GetComponent<RawImage>();
    }

    private void OnEnable() => Current = this;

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
        if (mapTexture != null && gridW == w && gridH == h) return;

        if (mapTexture != null) Destroy(mapTexture);
        gridW = w; gridH = h;
        var fit = miniMapRect != null ? miniMapRect.GetComponent<AspectRatioFitter>() : null;
        if (fit != null) fit.aspectRatio = worldW / worldH;
        float scale = Mathf.Max(2f, 384f / Mathf.Max(w,h));
        texW = Mathf.RoundToInt(w * scale); texH = Mathf.RoundToInt(h * scale);
        mapTexture = new Texture2D(texW, texH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        mapPixels = new Color32[texW * texH];
        tileFog = new FogState[w * h];
        terrainPixels = exploredPixels = null;
        bakedRoot = null;
        if (miniMapImage != null) miniMapImage.texture = mapTexture;
    }

    // One top-down orthographic render of the ground, river and bridges per generated map; fog only darkens it afterwards.
    private void BakeTerrain()
    {
        // A destroyed root compares null, so a regenerated map is still re-baked; Find scans the whole scene, so not per frame.
        if (bakedRoot != null || mapTexture == null) return;
        var root = GameObject.Find("MapVisuals");
        if (root == null) return;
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
            float gain = FogComposite.ExploredGain;
            for (int i = 0; i < terrainPixels.Length; i++) exploredPixels[i] = FogComposite.GradeExplored(terrainPixels[i], gain);
        }
        Color32 exploredFlat = FogComposite.GradeExplored(VisibleColor);

        // 1. Supersampled terrain never bypasses the player's fog tile. One fog query per tile, not per pixel.
        if (fog != null)
            for (int ty = 0; ty < gridH; ty++)
                for (int tx = 0; tx < gridW; tx++)
                    tileFog[ty * gridW + tx] = fog.GetTileState(localTeam, tx, ty);
        for (int y = 0; y < texH; y++)
        {
            int row = y * texW, tileRow = y * gridH / texH * gridW;
            for (int x = 0; x < texW; x++)
            {
                FogState fs = fog != null ? tileFog[tileRow + x * gridW / texW] : FogState.Visible;
                mapPixels[row + x] = fs switch
                {
                    FogState.Unexplored => UnchartedColor,
                    FogState.Explored   => terrainPixels != null ? exploredPixels[row + x] : exploredFlat,
                    _                   => terrainPixels != null ? terrainPixels[row + x] : VisibleColor
                };
            }
        }

        DrawCameraFootprint();

        // 2. Resource nodes once discovered, with the stock last seen (a node depleted out of sight stays marked).
        resourceClusters.Clear();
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

            var p = MapPoint(r.transform.position);
            int across = (texW + 13) / 14, rows = (texH + 13) / 14;
            int cluster = p.x / 14 + p.y / 14 * across + (int)r.resourceType * across * rows;
            if (resourceClusters.Add(cluster)) PlotSymbol(p, rCol, r.resourceType == ResourceType.Wood ? Tree : r.resourceType == ResourceType.Food ? Wheat : r.resourceType == ResourceType.Gold ? Ore : Essence);
        }

        // 3. Own buildings live; enemy buildings from the same last-seen record the world draws.
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed) continue;
            if (b.teamId == localTeam || fog == null) PlotSymbol(MapPoint(b.transform.position), b.teamId == localTeam ? ColFriendlyBld : ColEnemyBld, BuildingSymbol(b.buildingType));
        }
        if (fog != null)
        {
            // Memory is an outlined silhouette at its last known position, never the hidden live building.
            foreach (var s in fog.LastSeenBuildings(localTeam).Values)
            {
                bool live = fog.IsFootprintVisible(localTeam, s.type, s.position);
                PlotSymbol(MapPoint(s.position), live ? ColEnemyBld : ColEnemyGhost, BuildingSymbol(s.type), !live);
            }
        }

        // 4. Enemy units only on a Visible tile.
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned) continue;
            if (u.teamId != localTeam && fog != null && !fog.IsTileVisible(localTeam, u.transform.position)) continue;

            Color32 uCol = (u.teamId == localTeam) ? ColFriendlyUnit : ColEnemyUnit;
            PlotSymbol(MapPoint(u.transform.position), uCol, u.teamId == localTeam ? Friendly : Hostile);
        }

        mapTexture.SetPixels32(mapPixels);
        mapTexture.Apply(false);
    }

    private static string[] BuildingSymbol(BuildingType type) => type == BuildingType.TownCenter ? Castle : type == BuildingType.Tower || type == BuildingType.Wall ? Tower : type == BuildingType.Farm ? Wheat : Home;

    private Vector2Int MapPoint(Vector3 worldPos) => new Vector2Int(
        Mathf.Clamp(Mathf.RoundToInt((worldPos.x / worldW + .5f) * (texW-1)),0,texW-1),
        Mathf.Clamp(Mathf.RoundToInt((worldPos.z / worldH + .5f) * (texH-1)),0,texH-1));

    private void PlotSymbol(Vector2Int p, Color32 color, string[] symbol, bool outline = false)
    {
        int scale = Mathf.Max(1,Mathf.RoundToInt(Mathf.Max(texW,texH)/384f));
        bool Ink(int x,int y) => y >= 0 && y < symbol.Length && x >= 0 && x < symbol[y].Length && symbol[y][x] == '#';
        // A dark keyline keeps the silhouette readable over grass, stone, water and the explored grade.
        for (int pass = 0; pass < 2; pass++)
            for (int y = -1; y <= symbol.Length; y++)
                for (int x = -1; x <= symbol[0].Length; x++)
                {
                    bool ink = Ink(x,y);
                    bool edge = ink && (!Ink(x-1,y) || !Ink(x+1,y) || !Ink(x,y-1) || !Ink(x,y+1));
                    bool halo = !ink && (Ink(x-1,y) || Ink(x+1,y) || Ink(x,y-1) || Ink(x,y+1));
                    if (pass == 0 ? !halo : !ink || outline && !edge) continue;
                    for(int sy=0;sy<scale;sy++) for(int sx=0;sx<scale;sx++)
                    {
                        int px=p.x+(x-symbol[0].Length/2)*scale+sx, py=p.y+(symbol.Length/2-y)*scale+sy;
                        if (px >= 0 && py >= 0 && px < texW && py < texH) mapPixels[py*texW+px] = pass == 0 ? new Color32(18,24,29,255) : color;
                    }
                }
    }

    private void DrawCameraFootprint()
    {
        var cam = Camera.main;
        if (cam == null) return;
        var look = GroundPoint(cam,new Plane(Vector3.up,Vector3.zero),.5f,.5f);
        var ground = new Plane(Vector3.up,new Vector3(0,MapVisualBuilder.GetTerrainHeightAtWorld(look),0));
        var min=new Vector2Int(texW-1,texH-1);var max=Vector2Int.zero;
        for(int i=0;i<4;i++)
        {
            var p=MapPoint(GroundPoint(cam,ground,i&1,i>>1));
            min=Vector2Int.Min(min,p);max=Vector2Int.Max(max,p);
        }
        var color=new Color32(229,209,153,255);
        for(int x=min.x;x<=max.x;x++){mapPixels[min.y*texW+x]=color;mapPixels[max.y*texW+x]=color;}
        for(int y=min.y;y<=max.y;y++){mapPixels[y*texW+min.x]=color;mapPixels[y*texW+max.x]=color;}
    }

    private static Vector3 GroundPoint(Camera cam, Plane ground, float vx, float vy)
    {
        Ray ray = cam.ViewportPointToRay(new Vector3(vx, vy, 0f));
        return ground.Raycast(ray, out float enter) ? ray.GetPoint(enter) : ray.GetPoint(cam.farClipPlane);
    }

    public static MiniMapController Current { get; private set; }

    // Expanding ring at the world position; presentation only.
    public void Ping(Vector3 worldPos, Color color)
    {
        if (miniMapRect == null || worldW <= 0f || worldH <= 0f) return;
        var go = new GameObject("MiniMapPing", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(miniMapRect, false);
        rt.anchoredPosition = new Vector2(worldPos.x / worldW * miniMapRect.rect.width, worldPos.z / worldH * miniMapRect.rect.height);
        rt.sizeDelta = new Vector2(10f, 10f);
        var img = go.GetComponent<UnityEngine.UI.Image>();
        if (pingRing == null)
        {
            var tex = new Texture2D(32,32,TextureFormat.RGBA32,false);
            for (int y=0;y<32;y++) for(int x=0;x<32;x++)
            {
                float distance=Mathf.Abs(new Vector2(x-15.5f,y-15.5f).magnitude-12f);
                tex.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(2f-distance)));
            }
            tex.Apply(); pingRing=Sprite.Create(tex,new Rect(0,0,32,32),Vector2.one*.5f);
        }
        img.sprite = pingRing;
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
