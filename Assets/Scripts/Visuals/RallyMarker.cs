using UnityEngine;

/// <summary>Shows where a selected production building sends its new units: a small banner on the rally tile and a line back to the building.</summary>
public sealed class RallyMarker : MonoBehaviour
{
    private LineRenderer line;
    private Transform flag;
    private Building shown;
    private Renderer clothRenderer;
    private MaterialPropertyBlock block;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Application.isBatchMode) return;
        new GameObject("RallyMarker").AddComponent<RallyMarker>();
    }

    private void Awake()
    {
        var mat = new Material(Shader.Find("Sprites/Default"));
        var lineGo = new GameObject("Line");
        lineGo.transform.SetParent(transform, false);
        line = lineGo.AddComponent<LineRenderer>();
        line.useWorldSpace = true; line.positionCount = 0; line.widthMultiplier = 0.2f; line.material = mat;
        line.startColor = new Color(0.4f, 0.9f, 1f, 0.35f); line.endColor = new Color(0.4f, 0.9f, 1f, 1f);
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var prefab = Resources.Load<GameObject>("Props/PF_PROP_Rally_Banner");
        flag = prefab != null ? Instantiate(prefab, transform).transform : new GameObject("Flag").transform;
        flag.name = "Flag";
        flag.localScale = Vector3.one * 1.2f; // readable at the RTS camera distance
        foreach (var c in flag.GetComponentsInChildren<Collider>()) Destroy(c); // never block clicks
        foreach (var r in flag.GetComponentsInChildren<Renderer>()) if (r.name == "Banner_Team") { clothRenderer = r; }
        flag.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        var sel = SelectionManager.Instance;
        var b = sel != null ? sel.SelectedBuilding : null;
        bool show = b != null && !b.IsDestroyed && b.teamId == sel.playerTeam && b.HasRallyPoint && !b.IsUnderConstruction;
        if (!show) { if (shown != null || flag.gameObject.activeSelf) { shown = null; line.positionCount = 0; flag.gameObject.SetActive(false); } return; }
        shown = b;
        Vector3 to = b.RallyPoint;
        to.y = MapVisualBuilder.GetTerrainHeightAtWorld(to);
        flag.position = to;
        var cam = Camera.main; // the banner faces the camera, so it reads from any angle
        if (cam != null) flag.rotation = Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f); // cloth plane faces the view
        if (clothRenderer != null)
        {
            block ??= new MaterialPropertyBlock();
            block.SetColor("_Color", TeamColors.Of(b.teamId));
            clothRenderer.SetPropertyBlock(block);
        }
        flag.gameObject.SetActive(true);
        Vector3 from = b.transform.position;
        const int steps = 14;
        line.positionCount = steps + 1;
        for (int i = 0; i <= steps; i++)
        {
            Vector3 p = Vector3.Lerp(from, to, i / (float)steps);
            p.y = MapVisualBuilder.GetTerrainHeightAtWorld(p) + 0.4f;
            line.SetPosition(i, p);
        }
    }
}
