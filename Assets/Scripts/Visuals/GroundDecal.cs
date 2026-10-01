using UnityEngine;

/// <summary>
/// Soft-edged ground decal for buildings (footprint dirt, construction mud, ruin soot): a small grid draped over the
/// terrain with vertex alpha falling off at the border. Presentation only — no collider, no grid stamp.
/// </summary>
public static class GroundDecal
{
    private const int Cells = 10;
    private const float TileMetres = 3f;
    private const float Lift = 0.04f;

    /// <param name="material">Resources path under Materials/, e.g. "M_Decal_Footprint".</param>
    public static void Create(Transform parent, Vector3 center, float size, string material)
    {
        var mat = Resources.Load<Material>($"Materials/{material}");
        if (mat == null) return;

        var go = new GameObject($"Decal_{material}");
        go.transform.SetParent(parent, false);
        float half = size * 0.5f;

        var verts = new Vector3[(Cells + 1) * (Cells + 1)];
        var uvs = new Vector2[verts.Length];
        var cols = new Color[verts.Length];
        for (int z = 0, i = 0; z <= Cells; z++)
            for (int x = 0; x <= Cells; x++, i++)
            {
                float u = x / (float)Cells * 2f - 1f, v = z / (float)Cells * 2f - 1f;
                var world = new Vector3(center.x + u * half, 0f, center.z + v * half);
                world.y = MapVisualBuilder.GetTerrainHeightAtWorld(world) + Lift;
                verts[i] = go.transform.InverseTransformPoint(world);
                uvs[i] = new Vector2(world.x, world.z) / TileMetres;
                cols[i] = new Color(1f, 1f, 1f, Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.55f, 1f, Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)))));
            }

        var tris = new int[Cells * Cells * 6];
        for (int z = 0, t = 0; z < Cells; z++)
            for (int x = 0; x < Cells; x++, t += 6)
            {
                int a = z * (Cells + 1) + x, b = a + 1, c = a + Cells + 1, d = c + 1;
                tris[t] = a; tris[t + 1] = c; tris[t + 2] = b;
                tris[t + 3] = b; tris[t + 4] = c; tris[t + 5] = d;
            }

        var mesh = new Mesh { name = "GroundDecal", vertices = verts, uv = uvs, colors = cols, triangles = tris };
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshOwner>();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    // A runtime mesh is not freed with its GameObject.
    private class MeshOwner : MonoBehaviour
    {
        private void OnDestroy() { if (TryGetComponent(out MeshFilter f)) Destroy(f.sharedMesh); }
    }
}
