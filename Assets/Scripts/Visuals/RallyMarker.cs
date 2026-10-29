using UnityEngine;

/// <summary>Shows where a selected production building sends its new units: a small banner on the rally tile and a line back to the building.</summary>
public sealed class RallyMarker : MonoBehaviour
{
    private LineRenderer line;
    private Transform flag;
    private Building shown;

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

        flag = new GameObject("Flag").transform;
        flag.SetParent(transform, false);
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.transform.SetParent(flag, false);
        pole.transform.localScale = new Vector3(0.1f, 1.2f, 0.1f);
        pole.transform.localPosition = new Vector3(0f, 1.2f, 0f);
        var banner = GameObject.CreatePrimitive(PrimitiveType.Cube);
        banner.transform.SetParent(flag, false);
        banner.transform.localScale = new Vector3(1.0f, 0.62f, 0.05f);
        banner.transform.localPosition = new Vector3(0.52f, 2.1f, 0f);
        var poleMat = new Material(Shader.Find("Standard")) { color = new Color(0.35f, 0.24f, 0.14f) };
        var bannerMat = new Material(Shader.Find("Standard")) { color = new Color(0.25f, 0.65f, 0.95f) };
        pole.GetComponent<Renderer>().sharedMaterial = poleMat;
        banner.GetComponent<Renderer>().sharedMaterial = bannerMat;
        foreach (var c in flag.GetComponentsInChildren<Collider>()) Destroy(c); // never block clicks
        foreach (var r in flag.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
        if (cam != null) flag.rotation = Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f);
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
