using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// W-01: sun shafts through the forest belt along the map edge. Each is a pair of crossed soft cards leaning
/// along the sun, so they stay readable from any camera yaw; they swing with <see cref="WorldLighting"/>'s sun path, glow
/// where the drifting cloud map lets light through, and fade with overcast weather. Medium quality and up. Visual only.
/// </summary>
public class LightShafts : MonoBehaviour
{
    private const int MinQuality = 2;
    private const float Length = 30f, Spacing = 8f, EdgeInset = 2f;
    private const float Intensity = 0.3f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    private readonly List<Transform> shafts = new List<Transform>();
    private Material material;
    private Mesh mesh;
    private MapRuntimeContext builtFor;
    private Light sun;

    private void Start()
    {
        var shader = Shader.Find("NumerForge/LightShaft");
        if (shader == null) { enabled = false; return; }
        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        mesh = CrossCard();
        sun = RenderSettings.sun;
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (mesh != null) Destroy(mesh);
    }

    private void Update()
    {
        var context = GridManager.Instance != null ? GridManager.Instance.Context : null;
        if (context != builtFor) Rebuild(context);
        if (sun == null) sun = RenderSettings.sun;
        bool on = shafts.Count > 0 && sun != null && QualitySettings.GetQualityLevel() >= MinQuality;
        if (shafts.Count > 0 && shafts[0].gameObject.activeSelf != on) foreach (var s in shafts) s.gameObject.SetActive(on);
        if (!on) return;

        // Low sun throws longer, stronger shafts; overcast sky (WorldLighting.WeatherCloud) thins them out.
        float lean = Mathf.Clamp01(Mathf.InverseLerp(65f, 30f, sun.transform.eulerAngles.x));
        material.SetFloat(IntensityId, Intensity * Mathf.Lerp(0.55f, 1f, lean) * (1f - Mathf.Clamp01(WorldLighting.WeatherCloud) * 0.9f));
        var up = -sun.transform.forward;
        var rot = Quaternion.FromToRotation(Vector3.up, up);
        foreach (var s in shafts) s.rotation = rot;
    }

    private void Rebuild(MapRuntimeContext context)
    {
        builtFor = context;
        foreach (var s in shafts) if (s != null) Destroy(s.gameObject);
        shafts.Clear();
        if (context == null || material == null) return;

        float halfX = context.Width * context.CellSize * 0.5f, halfZ = context.Height * context.CellSize * 0.5f;
        var rng = new System.Random(context.Width * 73856093 ^ context.Height * 19349663);
        float perimeter = 4f * (halfX + halfZ);
        int count = Mathf.Max(8, Mathf.RoundToInt(perimeter / Spacing));
        for (int i = 0; i < count; i++)
        {
            // along the map edge, a few metres in: that is where the forest belt stands
            Vector3 p;
            float t = (float)rng.NextDouble() * perimeter, inset = EdgeInset + Rand(rng, 0f, 16f);
            float w = 2f * halfX, h = 2f * halfZ;
            if (t < w) p = new Vector3(-halfX + t, 0f, -halfZ + inset);
            else if ((t -= w) < h) p = new Vector3(halfX - inset, 0f, -halfZ + t);
            else if ((t -= h) < w) p = new Vector3(halfX - t, 0f, halfZ - inset);
            else p = new Vector3(-halfX + inset, 0f, halfZ - (t - w - h));
            p.y = MapVisualBuilder.GetTerrainHeightAtWorld(p);
            float width = Rand(rng, 10f, 20f);
            var go = new GameObject("Shaft");
            go.transform.SetParent(transform, false);
            go.transform.position = p;
            go.transform.localScale = new Vector3(width, Length * Rand(rng, 0.8f, 1.15f), width);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            shafts.Add(go.transform);
        }
    }

    private static float Rand(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

    // Two unit quads crossed along y: x in [-0.5, 0.5] (u 0..1 across), y in [0, 1] (v 0..1 along).
    private static Mesh CrossCard()
    {
        var m = new Mesh { name = "LightShaftCard" };
        m.vertices = new[]
        {
            new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f),
            new Vector3(0f, 0f, -0.5f), new Vector3(0f, 0f, 0.5f), new Vector3(0f, 1f, -0.5f), new Vector3(0f, 1f, 0.5f),
        };
        m.uv = new[]
        {
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1),
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1),
        };
        m.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 6, 5, 5, 6, 7 };
        m.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(1f, 1f, 1f));
        return m;
    }
}
