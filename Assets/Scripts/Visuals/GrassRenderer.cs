using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Dense GPU-instanced grass for one map. Tufts live in ~16 m chunks (one ComputeBuffer + indirect draw each);
/// per frame only a frustum and distance cull of chunks. Far chunks draw a lighter tuft (fewer, broader blades) and only
/// a leading share of their shuffled instances, so the cost of wide views follows what can be seen. Chunks still
/// under the local team's unexplored (opaque) fog are skipped until any of their tiles is explored. Visual only.
/// </summary>
public class GrassRenderer : MonoBehaviour
{
    public static GrassRenderer Instance { get; private set; }

    private const float ChunkSize = 16f;
    private const float DrawDistance = 80f;
    private const float TuftHeight = 0.35f;
    private const int BladeStride = 10 * sizeof(float);

    // LOD 0 / 1 / 2: blades per tuft (LOD 0 curved, 3 triangles each; far levels one triangle each), share of the chunk's
    // tufts drawn, xz widening (in the shader) that keeps ground coverage, and the camera distance (m) where the level
    // starts. Tufts are shuffled once per chunk, so a leading share is an even thinning.
    private static readonly int[] LodBlades = { 7, 6, 3 };
    private static readonly float[] LodShare = { 1f, 0.7f, 0.42f };
    private static readonly float[] LodWiden = { 1f, 1.4f, 1.9f };
    private static readonly float[] LodStart = { 0f, 30f, 54f };
    private static readonly int LodScaleId = Shader.PropertyToID("_LodScale");

    private struct Blade { public Vector3 pos; public float scale; public Vector2 rotation; public float hash; public Vector3 color; }

    private class Chunk
    {
        public Bounds bounds;
        public Blade[] blades;
        public ComputeBuffer data;
        public ComputeBuffer[] args = new ComputeBuffer[3];
        public MaterialPropertyBlock props = new MaterialPropertyBlock();
        public bool explored; // exploration never reverts, so once true the chunk is never re-checked
    }

    private readonly List<Chunk> chunks = new List<Chunk>();
    private readonly Dictionary<Vector2Int, List<Blade>> building = new Dictionary<Vector2Int, List<Blade>>();
    private readonly Mesh[] meshes = new Mesh[3];
    private Material material;
    private readonly Plane[] frustum = new Plane[6];
    private static readonly int BladesId = Shader.PropertyToID("_Blades");
    private const float ExploreCheckInterval = 0.2f;
    private float nextExploreCheck;

    public static GrassRenderer Build(Transform parent)
    {
        if (Instance != null) Destroy(Instance.gameObject);
        var go = new GameObject("GrassRenderer");
        go.transform.SetParent(parent, false);
        var g = go.AddComponent<GrassRenderer>();
        var shader = Shader.Find("Custom/GrassBlade");
        if (shader == null || !SystemInfo.supportsComputeShaders) { Destroy(go); return null; }
        g.material = new Material(shader);
        for (int i = 0; i < g.meshes.Length; i++) g.meshes[i] = MakeTuftMesh(LodBlades[i], i > 0);
        Instance = g;
        return g;
    }

    public void Add(Vector3 pos, Color tint)
    {
        var key = new Vector2Int(Mathf.FloorToInt(pos.x / ChunkSize), Mathf.FloorToInt(pos.z / ChunkSize));
        if (!building.TryGetValue(key, out var list)) building[key] = list = new List<Blade>();
        float yaw = Random.value * Mathf.PI * 2f;
        float hash = Mathf.Repeat(yaw * 12.9898f + pos.x * 78.233f + pos.z * 37.719f, 1f);
        list.Add(new Blade
        {
            pos = pos, rotation = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw)), hash = hash, scale = Random.Range(0.75f, 1.5f),
            color = new Vector3(tint.r, tint.g, tint.b) * (0.8f + 0.4f * hash)
        });
    }

    public void Finish()
    {
        foreach (var kv in building)
        {
            var c = new Chunk { blades = kv.Value.ToArray() };
            var rng = new System.Random(kv.Key.x * 73856093 ^ kv.Key.y * 19349663);
            for (int i = c.blades.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (c.blades[i], c.blades[j]) = (c.blades[j], c.blades[i]);
            }
            c.bounds = new Bounds(c.blades[0].pos, Vector3.zero);
            foreach (var blade in c.blades) c.bounds.Encapsulate(blade.pos);
            c.bounds.Expand(2f); // One metre each way covers maximum tuft height, lean and wind, including mountain slopes.
            c.data = new ComputeBuffer(c.blades.Length, BladeStride);
            c.data.SetData(c.blades);
            for (int l = 0; l < c.args.Length; l++)
            {
                c.args[l] = new ComputeBuffer(1, 5 * sizeof(uint), ComputeBufferType.IndirectArguments);
                c.args[l].SetData(new uint[] { meshes[l].GetIndexCount(0), (uint)Mathf.Max(1, Mathf.CeilToInt(c.blades.Length * LodShare[l])), 0, 0, 0 });
            }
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
        bool recheck = Time.unscaledTime >= nextExploreCheck;
        if (recheck) nextExploreCheck = Time.unscaledTime + ExploreCheckInterval;
        foreach (var c in chunks)
        {
            if (c.bounds.SqrDistance(cp) > maxSqr || !GeometryUtility.TestPlanesAABB(frustum, c.bounds)) continue;
            if (!c.explored && !(recheck && (c.explored = Explored(c.bounds)))) continue;
            // Distance to the chunk's footprint at camera height, so a camera high above a chunk still counts as near.
            var b = c.bounds;
            float dx = Mathf.Max(b.min.x - cp.x, 0f, cp.x - b.max.x), dz = Mathf.Max(b.min.z - cp.z, 0f, cp.z - b.max.z);
            float d = Mathf.Sqrt(dx * dx + dz * dz + cp.y * cp.y);
            int lod = d >= LodStart[2] ? 2 : d >= LodStart[1] ? 1 : 0;
            c.props.SetFloat(LodScaleId, LodWiden[lod]);
            Graphics.DrawMeshInstancedIndirect(meshes[lod], 0, material, c.bounds, c.args[lod], 0, c.props, UnityEngine.Rendering.ShadowCastingMode.Off, false);
        }
    }

    // Any tile of the chunk (plus a one-tile margin for the blurred fog edge) not Unexplored for the local team.
    private static bool Explored(Bounds b)
    {
        var fog = FogOfWarManager.Instance;
        var sel = SelectionManager.Instance;
        var grid = GridManager.Instance;
        if (fog == null || sel == null || grid == null || grid.Context == null) return true;
        // The slope apron outside the map sits under thin edge haze, never opaque fog.
        float halfX = grid.Context.Width * grid.Context.CellSize * 0.5f, halfZ = grid.Context.Height * grid.Context.CellSize * 0.5f;
        if (b.min.x < -halfX || b.max.x > halfX || b.min.z < -halfZ || b.max.z > halfZ) return true;
        var lo = grid.NodeFromWorldPoint(b.min);
        var hi = grid.NodeFromWorldPoint(b.max);
        if (lo == null || hi == null) return true;
        for (int x = Mathf.Min(lo.gridX, hi.gridX) - 1; x <= Mathf.Max(lo.gridX, hi.gridX) + 1; x++)
            for (int y = Mathf.Min(lo.gridY, hi.gridY) - 1; y <= Mathf.Max(lo.gridY, hi.gridY) + 1; y++)
                if (fog.GetTileState(sel.playerTeam, x, y) != FogState.Unexplored) return true;
        return false;
    }

    private void OnDestroy()
    {
        foreach (var c in chunks) { c.data?.Release(); foreach (var a in c.args) a?.Release(); }
        chunks.Clear();
        foreach (var m in meshes) if (m != null) Destroy(m);
        if (material != null) Destroy(material);
        if (Instance == this) Instance = null;
    }

    private static Mesh MakeTuftMesh(int blades, bool flat)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var rng = new System.Random(7);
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
            if (flat)
            {
                // far tuft: one tapered triangle per blade, leaning out like the curved blade's chord
                verts.Add(root - side * 0.05f);
                verts.Add(root + side * 0.05f);
                verts.Add(root + outward * lean + Vector3.up * h);
                tris.AddRange(new[] { o, o + 2, o + 1 });
                continue;
            }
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
