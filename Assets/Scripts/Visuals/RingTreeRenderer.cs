using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Mountain-ring trees outside the playable map, drawn with GPU instancing instead of one LODGroup GameObject each.
/// Per frame only chunks in the camera frustum are walked; each tree is frustum-tested and picks its prefab's authored LOD from screen height
/// (lodBias applied, no cross-fade) and every prefab/LOD/sub-mesh becomes one instanced draw. Visual only.
/// </summary>
public class RingTreeRenderer : MonoBehaviour
{
    private const float ChunkSize = 32f;
    private const int MaxPerDraw = 1023;

    private class Part
    {
        public Mesh mesh; public Matrix4x4 local; public RenderParams[] rp;
        public Matrix4x4[] batch = new Matrix4x4[256]; public int count;
    }
    private class Kind { public float size, scale; public Vector3 reference; public float[] transition; public Part[][] lods; }
    private struct Tree { public Matrix4x4 world; public Vector3 reference; public float size; public Kind kind; }
    private class Chunk { public Bounds bounds; public readonly List<Tree> trees = new List<Tree>(); }

    private readonly Dictionary<GameObject, Kind> kinds = new Dictionary<GameObject, Kind>();
    private readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
    private readonly List<Part> parts = new List<Part>();
    private readonly Plane[] frustum = new Plane[6];
    private Camera lastCamera;
    private Matrix4x4 lastView, lastProjection;
    private float lastLodBias, lastFieldOfView;
    private bool dirty = true;

    public int Count { get; private set; }

    public void Add(GameObject prefab, Vector3 pos, Quaternion rot, float scale)
    {
        if (!kinds.TryGetValue(prefab, out var kind)) kinds[prefab] = kind = Register(prefab);
        var world = Matrix4x4.TRS(pos, rot, prefab.transform.localScale * scale);
        var tree = new Tree { world = world, reference = world.MultiplyPoint3x4(kind.reference), size = kind.size * kind.scale * scale, kind = kind };
        var key = new Vector2Int(Mathf.FloorToInt(pos.x / ChunkSize), Mathf.FloorToInt(pos.z / ChunkSize));
        var treeBounds = new Bounds(tree.reference, Vector3.one * tree.size);
        if (!chunks.TryGetValue(key, out var chunk)) chunks[key] = chunk = new Chunk { bounds = treeBounds };
        chunk.trees.Add(tree);
        chunk.bounds.Encapsulate(treeBounds);
        Count++;
        dirty = true;
    }

    private Kind Register(GameObject prefab)
    {
        var root = prefab.transform;
        var group = prefab.GetComponentInChildren<LODGroup>();
        var lods = group.GetLODs();
        var kind = new Kind
        {
            reference = root.InverseTransformPoint(group.transform.TransformPoint(group.localReferencePoint)),
            size = group.size * MaxAbs(group.transform.lossyScale) / MaxAbs(root.lossyScale),
            scale = MaxAbs(root.localScale),
            transition = new float[lods.Length],
            lods = new Part[lods.Length][]
        };
        for (int l = 0; l < lods.Length; l++)
        {
            kind.transition[l] = lods[l].screenRelativeTransitionHeight;
            var list = new List<Part>();
            foreach (var r in lods[l].renderers)
            {
                if (r == null || !r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) continue;
                var mats = r.sharedMaterials;
                var part = new Part { mesh = mf.sharedMesh, local = root.worldToLocalMatrix * r.transform.localToWorldMatrix, rp = new RenderParams[mats.Length] };
                for (int s = 0; s < mats.Length; s++)
                {
                    mats[s].enableInstancing = true;
                    part.rp[s] = new RenderParams(mats[s])
                    {
                        layer = r.gameObject.layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = r.receiveShadows,
                        lightProbeUsage = LightProbeUsage.BlendProbes, worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000f)
                    };
                }
                list.Add(part);
                parts.Add(part);
            }
            kind.lods[l] = list.ToArray();
        }
        return kind;
    }

    private void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null || Count == 0 || !SystemInfo.supportsInstancing) return;   // a -nographics host draws nothing
        var view = cam.worldToCameraMatrix;
        var projection = cam.projectionMatrix;
        float lodBias = QualitySettings.lodBias;
        if (dirty || cam != lastCamera || view != lastView || projection != lastProjection || lodBias != lastLodBias || cam.fieldOfView != lastFieldOfView)
        {
            dirty = false;
            lastCamera = cam;
            lastView = view;
            lastProjection = projection;
            lastLodBias = lodBias;
            lastFieldOfView = cam.fieldOfView;
            foreach (var p in parts) p.count = 0;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            Vector3 cp = cam.transform.position;
            float metric = lodBias / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            foreach (var c in chunks.Values)
            {
                if (!GeometryUtility.TestPlanesAABB(frustum, c.bounds)) continue;
                foreach (var t in c.trees)
                {
                    float rel = t.size * metric / Mathf.Max(Vector3.Distance(cp, t.reference), 0.01f);
                    var tr = t.kind.transition;
                    int l = 0;
                    while (l < tr.Length && rel < tr[l]) l++;
                    if (l == tr.Length || !InFrustum(t.reference, t.size)) continue;
                    foreach (var p in t.kind.lods[l])
                    {
                        if (p.count == p.batch.Length) System.Array.Resize(ref p.batch, p.count * 2);
                        p.batch[p.count++] = t.world * p.local;
                    }
                }
            }
        }
        foreach (var p in parts)
        {
            for (int start = 0; start < p.count; start += MaxPerDraw)
                for (int s = 0; s < p.rp.Length; s++)
                    Graphics.RenderMeshInstanced(p.rp[s], p.mesh, Mathf.Min(s, p.mesh.subMeshCount - 1), p.batch, Mathf.Min(MaxPerDraw, p.count - start), start);
        }
    }

    // Sphere of the LOD size's diameter; managed so thousands of trees per frame avoid a native call each.
    private bool InFrustum(Vector3 c, float size)
    {
        float r = size * 0.5f;
        for (int i = 0; i < 6; i++)
            if (frustum[i].GetDistanceToPoint(c) < -r) return false;
        return true;
    }

    private static float MaxAbs(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
}
