using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Worker tools in the Polytope axe's local frame (handle along Y, head at -Y, edge toward +X; the baked work clips move the
/// axe child, so any mesh in that frame follows the same grip). Writes Resources/Props/Tool_{Pickaxe,Hammer}.asset with
/// submesh 0 = wood and 1 = steel, plus the two flat materials; <see cref="WorkerUnit"/> swaps them onto the axe renderer.
/// </summary>
public static class WorkToolArtBuilder
{
    private const string Dir = "Assets/Art/Resources/Props/";

    private sealed class Builder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<int>[] tris = { new List<int>(), new List<int>() };

        // A flat-shaded frustum between two points: elliptical (or rectangular for n=4) rings of radii ra and rb.
        public void Frustum(int sub, Vector3 a, Vector3 b, Vector2 ra, Vector2 rb, int n, Vector3 up)
        {
            Vector3 dir = (b - a).normalized;
            Vector3 u = Vector3.Cross(up, dir).normalized, w = Vector3.Cross(dir, u);
            float off = n == 4 ? Mathf.PI * 0.25f : 0f;
            Vector3 Ring(Vector3 c, Vector2 r, int i) { float t = off + i * Mathf.PI * 2f / n; return c + u * (Mathf.Cos(t) * r.x) + w * (Mathf.Sin(t) * r.y); }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Quad(sub, Ring(a, ra, i), Ring(a, ra, j), Ring(b, rb, j), Ring(b, rb, i));
            }
            Cap(sub, a, ra, n, Ring, false);
            Cap(sub, b, rb, n, Ring, true);
        }

        private void Cap(int sub, Vector3 c, Vector2 r, int n, System.Func<Vector3, Vector2, int, Vector3> ring, bool flip)
        {
            if (r.x < 0.0015f && r.y < 0.0015f) return;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = ring(c, r, i), q = ring(c, r, (i + 1) % n);
                if (flip) Tri(sub, c, q, p); else Tri(sub, c, p, q);
            }
        }

        private void Quad(int sub, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3) { Tri(sub, p0, p1, p2); Tri(sub, p0, p2, p3); }

        private void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            tris[sub].Add(i); tris[sub].Add(i + 1); tris[sub].Add(i + 2);
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name, subMeshCount = 2 };
            m.SetVertices(v);
            m.SetTriangles(tris[0], 0);
            m.SetTriangles(tris[1], 1);
            m.RecalculateNormals(); // unshared triangles: flat facets, the look of the Polytope props
            m.RecalculateBounds();
            return m;
        }
    }

    [MenuItem("Tools/CSE377/Art/Build Worker Tools")]
    public static void Build()
    {
        System.IO.Directory.CreateDirectory(Dir);
        Save(Pickaxe(), "Tool_Pickaxe");
        Save(Hammer(), "Tool_Hammer");
        Mat("M_Tool_Wood", new Color(0.40f, 0.26f, 0.15f), 0.18f, 0f);
        Mat("M_Tool_Steel", new Color(0.52f, 0.54f, 0.58f), 0.45f, 0.3f);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[WorkToolArtBuilder] worker tools built");
    }

    private static Mesh Pickaxe()
    {
        var b = new Builder();
        Vector3 up = Vector3.forward;
        b.Frustum(0, new Vector3(0f, 0.10f, 0f), new Vector3(0f, -0.40f, 0f), new Vector2(0.014f, 0.014f), new Vector2(0.018f, 0.018f), 8, Vector3.forward);
        // The head: a hub on the handle and two arms that sweep down to points, so the strike lands tip-first.
        Vector3 hub = new Vector3(0f, -0.33f, 0f);
        // Full-body KayKit work poses roll the wrist: local X is the authored pick-head strike plane.
        b.Frustum(1, hub + Vector3.left * 0.045f, hub + Vector3.right * 0.045f, new Vector2(0.026f, 0.03f), new Vector2(0.026f, 0.03f), 4, up);
        foreach (float s in new[] { 1f, -1f })
        {
            Vector3 p0 = hub + Vector3.right * (0.045f * s), p1 = hub + new Vector3(0.115f * s, 0.016f, 0f), p2 = hub + new Vector3(0.195f * s, 0.062f, 0f);
            b.Frustum(1, p0, p1, new Vector2(0.026f, 0.03f), new Vector2(0.019f, 0.021f), 4, up);
            b.Frustum(1, p1, p2, new Vector2(0.019f, 0.021f), new Vector2(0.003f, 0.003f), 4, up);
        }
        return b.Build("Tool_Pickaxe");
    }

    private static Mesh Hammer()
    {
        var b = new Builder();
        b.Frustum(0, new Vector3(0f, 0.10f, 0f), new Vector3(0f, -0.36f, 0f), new Vector2(0.015f, 0.015f), new Vector2(0.019f, 0.019f), 8, Vector3.forward);
        Vector3 head = new Vector3(0f, -0.31f, 0f);
        // A squared mallet head, faces slightly flared toward the striking ends. The head's axis runs along Z, across the swing
        // plane of HammerSwing, so a face lands flat on the board and the head stands upright at the strike.
        b.Frustum(1, head + Vector3.back * 0.085f, head + Vector3.forward * 0.085f, new Vector2(0.048f, 0.052f), new Vector2(0.048f, 0.052f), 4, Vector3.right);
        b.Frustum(1, head + Vector3.forward * 0.085f, head + Vector3.forward * 0.1f, new Vector2(0.048f, 0.052f), new Vector2(0.056f, 0.06f), 4, Vector3.right);
        b.Frustum(1, head + Vector3.back * 0.085f, head + Vector3.back * 0.1f, new Vector2(0.048f, 0.052f), new Vector2(0.056f, 0.06f), 4, Vector3.right);
        return b.Build("Tool_Hammer");
    }

    private static void Save(Mesh mesh, string name)
    {
        string path = Dir + name + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
    }

    private static void Mat(string name, Color c, float smooth, float metal)
    {
        string path = Dir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, path); }
        m.color = c;
        m.SetFloat("_Glossiness", smooth);
        m.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(m);
    }
}
