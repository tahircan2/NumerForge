using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Dense GPU-instanced grass for one map. Tufts live in ~16 m chunks (one ComputeBuffer + indirect draw each);
/// per frame only a frustum and distance cull of chunks. Visual only.
/// </summary>
public class GrassRenderer : MonoBehaviour
{
    public static GrassRenderer Instance { get; private set; }

    private const float ChunkSize = 16f;
    private const float DrawDistance = 80f;
    private const float TuftHeight = 0.35f;
    private const int BladeStride = 8 * sizeof(float);

    private struct Blade { public Vector3 pos; public float yaw; public float scale; public Vector3 color; }

    private class Chunk
    {
        public Bounds bounds;
        public Blade[] blades;
        public ComputeBuffer data, args;
        public MaterialPropertyBlock props = new MaterialPropertyBlock();
    }

    private readonly List<Chunk> chunks = new List<Chunk>();
    private readonly Dictionary<Vector2Int, List<Blade>> building = new Dictionary<Vector2Int, List<Blade>>();
    private Mesh mesh;
    private Material material;
    private readonly Plane[] frustum = new Plane[6];
    private static readonly int BladesId = Shader.PropertyToID("_Blades");

    public static GrassRenderer Build(Transform parent)
    {
        if (Instance != null) Destroy(Instance.gameObject);
        var go = new GameObject("GrassRenderer");
        go.transform.SetParent(parent, false);
        var g = go.AddComponent<GrassRenderer>();
        var shader = Shader.Find("Custom/GrassBlade");
        if (shader == null || !SystemInfo.supportsComputeShaders) { Destroy(go); return null; }
        g.material = new Material(shader);
        g.mesh = MakeTuftMesh();
        Instance = g;
        return g;
    }

    public void Add(Vector3 pos, Color tint)
    {
        var key = new Vector2Int(Mathf.FloorToInt(pos.x / ChunkSize), Mathf.FloorToInt(pos.z / ChunkSize));
        if (!building.TryGetValue(key, out var list)) building[key] = list = new List<Blade>();
        list.Add(new Blade
        {
            pos = pos, yaw = Random.value * Mathf.PI * 2f, scale = Random.Range(0.75f, 1.5f),
            color = new Vector3(tint.r, tint.g, tint.b)
        });
    }

    public void Finish()
    {
        foreach (var kv in building)
        {
            var c = new Chunk { blades = kv.Value.ToArray() };
            var min = new Vector3(kv.Key.x * ChunkSize, -5f, kv.Key.y * ChunkSize);
            c.bounds = new Bounds(min + new Vector3(ChunkSize, 20f, ChunkSize) * 0.5f, new Vector3(ChunkSize, 20f, ChunkSize));
            c.data = new ComputeBuffer(c.blades.Length, BladeStride);
            c.data.SetData(c.blades);
            c.args = new ComputeBuffer(1, 5 * sizeof(uint), ComputeBufferType.IndirectArguments);
            c.args.SetData(new uint[] { mesh.GetIndexCount(0), (uint)c.blades.Length, 0, 0, 0 });
            c.props.SetBuffer(BladesId, c.data);
            chunks.Add(c);
        }
        building.Clear();
    }

    /// <summary>Zero the tufts inside a footprint plus a ragged margin (event-driven, one chunk upload per touched chunk).</summary>
    public void ClearBounds(Bounds footprint)
    {
        const float Margin = 1.2f;
        var wide = footprint;
        wide.Expand(Margin * 2f);
        foreach (var c in chunks)
        {
            if (!c.bounds.Intersects(wide)) continue;
            bool dirty = false;
            for (int i = 0; i < c.blades.Length; i++)
            {
                var p = c.blades[i].pos;
                if (c.blades[i].scale == 0f) continue;
                float m = Margin * Mathf.PerlinNoise(p.x * 0.9f + 3.7f, p.z * 0.9f + 9.1f) * (Random.value < 0.15f ? 0.4f : 1f);
                if (p.x < footprint.min.x - m || p.x > footprint.max.x + m || p.z < footprint.min.z - m || p.z > footprint.max.z + m) continue;
                c.blades[i].scale = 0f;
                dirty = true;
            }
            if (dirty) c.data.SetData(c.blades);
        }
    }

    /// <summary>Zero the tufts that a new dirt stamp (pad or road) now covers.</summary>
    public void ClearWhereDirt(Vector2 min, Vector2 max)
    {
        var region = new Bounds(new Vector3((min.x + max.x) * 0.5f, 0f, (min.y + max.y) * 0.5f), new Vector3(max.x - min.x, 400f, max.y - min.y));
        foreach (var c in chunks)
        {
            if (!c.bounds.Intersects(region)) continue;
            bool dirty = false;
            for (int i = 0; i < c.blades.Length; i++)
            {
                var p = c.blades[i].pos;
                if (c.blades[i].scale == 0f || p.x < min.x || p.x > max.x || p.z < min.y || p.z > max.y || !TerrainPathGenerator.Blocks(p.x, p.z)) continue;
                c.blades[i].scale = 0f;
                dirty = true;
            }
            if (dirty) c.data.SetData(c.blades);
        }
    }

    private void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null || chunks.Count == 0) return;
        GeometryUtility.CalculateFrustumPlanes(cam, frustum);
        Vector3 cp = cam.transform.position;
        float maxSqr = DrawDistance * DrawDistance;
        foreach (var c in chunks)
        {
            if (c.bounds.SqrDistance(cp) > maxSqr || !GeometryUtility.TestPlanesAABB(frustum, c.bounds)) continue;
            Graphics.DrawMeshInstancedIndirect(mesh, 0, material, c.bounds, c.args, 0, c.props, UnityEngine.Rendering.ShadowCastingMode.Off, false);
        }
    }

    private void OnDestroy()
    {
        foreach (var c in chunks) { c.data?.Release(); c.args?.Release(); }
        chunks.Clear();
        if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
        if (Instance == this) Instance = null;
    }

    private static Mesh MakeTuftMesh()
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var rng = new System.Random(7);
        const int blades = 7;
        for (int b = 0; b < blades; b++)
        {
            float a = (b / (float)blades) * Mathf.PI * 2f + (float)rng.NextDouble();
            float dx = Mathf.Cos(a), dz = Mathf.Sin(a);
            float h = TuftHeight * (0.65f + 0.35f * (float)rng.NextDouble());
            float r = b == 0 ? 0f : 0.07f;
            float lean = 0.10f * h / TuftHeight;
            Vector3 root = new Vector3(dx * r, 0f, dz * r);
            Vector3 side = new Vector3(-dz, 0f, dx);
            Vector3 outward = new Vector3(dx, 0f, dz);
            int o = verts.Count;
            verts.Add(root - side * 0.045f);
            verts.Add(root + side * 0.045f);
            verts.Add(root + outward * lean * 0.4f + Vector3.up * h * 0.5f - side * 0.032f);
            verts.Add(root + outward * lean * 0.4f + Vector3.up * h * 0.5f + side * 0.032f);
            verts.Add(root + outward * lean + Vector3.up * h);
            tris.AddRange(new[] { o, o + 2, o + 1, o + 1, o + 2, o + 3, o + 2, o + 4, o + 3 });
        }
        var m = new Mesh { name = "GrassTuft" };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.bounds = new Bounds(Vector3.up * TuftHeight * 0.5f, new Vector3(1f, TuftHeight, 1f));
        return m;
    }
}
