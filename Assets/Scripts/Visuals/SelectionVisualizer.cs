using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Renders ground selection rings around selected units, buildings, and resource nodes.
/// Supports team-colored rings (Friendly: Royal Azure, Enemy: Crimson, Resource: Golden Amber).
/// </summary>
public class SelectionVisualizer : MonoBehaviour
{
    private static SelectionVisualizer instance;
    public static SelectionVisualizer Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<SelectionVisualizer>();
            return instance;
        }
        private set => instance = value;
    }

    private class RingInfo
    {
        public GameObject ringObject;
        public float radius;
        public Mesh mesh;
        public SelectionTween pop;
    }

    private const int RingSegments = 24, RingBands = 4;
    private readonly Dictionary<GameObject, RingInfo> activeRings = new Dictionary<GameObject, RingInfo>();
    private readonly Vector3[] verts = new Vector3[1 + RingSegments * RingBands];
    private readonly Vector2[] uvs = new Vector2[1 + RingSegments * RingBands];
    private int[] tris;
    private readonly HashSet<GameObject> currentlySelected = new HashSet<GameObject>();
    private readonly List<GameObject> toRemove = new List<GameObject>();
    private Material circleMaterial;
    private readonly Dictionary<Color, Material> circleMaterials = new Dictionary<Color, Material>();

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        CreateRingMaterial();
    }

    private void CreateRingMaterial()
    {
        circleMaterial = Resources.Load<Material>("VFX/M_R9_SelectCircle");
    }

    private void LateUpdate()
    {
        UpdateSelectionRings();
        AnimateRings();
    }

    private void UpdateSelectionRings()
    {
        if (SelectionManager.Instance == null) return;

        currentlySelected.Clear();

        // 1. Friendly Selected Units
        foreach (var unit in SelectionManager.Instance.SelectedUnits)
        {
            if (unit != null && !unit.IsDead)
            {
                currentlySelected.Add(unit.gameObject);
                EnsureRing(unit.gameObject, 1.2f, new Color(0.1f, 0.65f, 1f, 0.85f)); // Royal Azure
            }
        }

        // 2. Selected Friendly or Enemy Building
        if (SelectionManager.Instance.SelectedBuilding != null && !SelectionManager.Instance.SelectedBuilding.IsDestroyed)
        {
            var b = SelectionManager.Instance.SelectedBuilding;
            bool isFriendly = (b.teamId == SelectionManager.Instance.playerTeam);
            bool inFog = !isFriendly && FogOfWarManager.Instance != null && !FogOfWarManager.Instance.IsTileVisible(SelectionManager.Instance.playerTeam, b.transform.position);

            if (!inFog)
            {
                currentlySelected.Add(b.gameObject);
                Color bColor = isFriendly
                    ? new Color(0.1f, 0.65f, 1f, 0.85f)
                    : new Color(1f, 0.2f, 0.2f, 0.85f);
                EnsureRing(b.gameObject, 3.8f, bColor);
            }
        }

        // 3. Selected Resource Node
        if (SelectionManager.Instance.SelectedResourceNode != null && !SelectionManager.Instance.SelectedResourceNode.IsDepleted)
        {
            var r = SelectionManager.Instance.SelectedResourceNode;
            currentlySelected.Add(r.gameObject);
            EnsureRing(r.gameObject, 2.2f, new Color(1f, 0.85f, 0.2f, 0.85f)); // Gold Amber
        }

        // 4. Selected Enemy Unit
        if (SelectionManager.Instance.SelectedEnemyUnit != null && !SelectionManager.Instance.SelectedEnemyUnit.IsDead)
        {
            var e = SelectionManager.Instance.SelectedEnemyUnit;
            bool inFog = FogOfWarManager.Instance != null && !FogOfWarManager.Instance.IsTileVisible(SelectionManager.Instance.playerTeam, e.transform.position);

            if (!inFog)
            {
                currentlySelected.Add(e.gameObject);
                EnsureRing(e.gameObject, 1.3f, new Color(1f, 0.2f, 0.2f, 0.85f)); // Crimson
            }
        }

        // Remove rings for entities no longer selected
        toRemove.Clear();
        foreach (var kvp in activeRings)
        {
            if (kvp.Key == null || !currentlySelected.Contains(kvp.Key))
            {
                toRemove.Add(kvp.Key);
            }
        }

        foreach (var key in toRemove)
        {
            if (activeRings.TryGetValue(key, out RingInfo info))
            {
                if (info.ringObject != null) Destroy(info.ringObject);
                if (info.mesh != null) Destroy(info.mesh);
                activeRings.Remove(key);
            }
        }
    }

    private void EnsureRing(GameObject target, float radius, Color color)
    {
        if (activeRings.ContainsKey(target) || circleMaterial == null) return;

        var ring = new GameObject($"SelectionRing_{target.name}");
        if (!circleMaterials.TryGetValue(color, out var mat))
        {
            mat = new Material(circleMaterial);
            // the rune texture is sparse (7% bright), so push the tint well past white
            mat.SetColor("_TintColor", new Color(color.r, color.g, color.b, 1f) * 2.5f);
            circleMaterials[color] = mat;
        }
        var mesh = new Mesh { name = "SelectionDisc" };
        mesh.MarkDynamic();
        if (tris == null) tris = BuildTriangles();
        mesh.vertices = verts;
        mesh.triangles = tris;
        ring.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = ring.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        var info = new RingInfo { ringObject = ring, radius = radius, mesh = mesh, pop = ring.AddComponent<SelectionTween>() };
        activeRings[target] = info;
        RebuildRingGeometry(target, info);
    }

    private static int[] BuildTriangles()
    {
        var t = new List<int>();
        for (int i = 0; i < RingSegments; i++)
        {
            int n = (i + 1) % RingSegments;
            t.AddRange(new[] { 0, 1 + n, 1 + i });
            for (int b = 0; b < RingBands - 1; b++)
            {
                int a0 = 1 + b * RingSegments + i, a1 = 1 + b * RingSegments + n;
                int c0 = a0 + RingSegments, c1 = a1 + RingSegments;
                t.AddRange(new[] { a0, a1, c1, a0, c1, c0 });
            }
        }
        return t.ToArray();
    }

    // The disc is a world-space grid whose every vertex samples the terrain (or bridge deck) beneath it, so it hugs
    // slopes instead of floating or clipping; the rune texture spins through the UVs.
    private void RebuildRingGeometry(GameObject target, RingInfo info, float pulse = 1f)
    {
        if (target == null || info.mesh == null) return;

        Vector3 c = target.transform.position;
        float R = info.radius * info.pop.Scale * pulse * 1.15f;
        float spin = Time.time * 0.35f, cs = Mathf.Cos(spin), sn = Mathf.Sin(spin);
        verts[0] = new Vector3(c.x, Height(c.x, c.z), c.z);
        uvs[0] = new Vector2(0.5f, 0.5f);
        for (int b = 0; b < RingBands; b++)
        {
            float f = (b + 1f) / RingBands;
            for (int i = 0; i < RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments, dx = Mathf.Cos(a), dz = Mathf.Sin(a);
                int k = 1 + b * RingSegments + i;
                float x = c.x + dx * R * f, z = c.z + dz * R * f;
                verts[k] = new Vector3(x, Height(x, z), z);
                uvs[k] = new Vector2(0.5f + (dx * cs - dz * sn) * f * 0.5f, 0.5f + (dx * sn + dz * cs) * f * 0.5f);
            }
        }
        info.mesh.vertices = verts;
        info.mesh.uv = uvs;
        info.mesh.RecalculateBounds();
    }

    private static float Height(float x, float z)
    {
        var p = new Vector3(x, 0f, z);
        float y = BridgeCrossing.TryGetBridgeSurfaceY(p, out float by) ? by : MapVisualBuilder.GetTerrainHeightAtWorld(p);
        return y + 0.4f; // above the 0.35 m grass blades
    }

    private void AnimateRings()
    {
        float pulse = 1f + Mathf.Sin(Time.time * 4f) * 0.04f;
        foreach (var kvp in activeRings)
        {
            if (kvp.Value.ringObject == null) continue;
            RebuildRingGeometry(kvp.Key, kvp.Value, pulse);
        }
    }
}
