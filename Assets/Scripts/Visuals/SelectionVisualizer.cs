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
        public LineRenderer lineRenderer;
        public float radius;
        public Transform circle;
        public float currentScale = 1.35f; // Initial selection pop scale
    }

    private const int RingSegments = 32;
    private readonly Dictionary<GameObject, RingInfo> activeRings = new Dictionary<GameObject, RingInfo>();
    private readonly Vector3[] ringPointsScratch = new Vector3[RingSegments];
    private readonly HashSet<GameObject> currentlySelected = new HashSet<GameObject>();
    private readonly List<GameObject> toRemove = new List<GameObject>();
    private Material ringMaterial, circleMaterial;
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
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Standard");

        ringMaterial = new Material(shader);
        ringMaterial.color = Color.white;
        ringMaterial.renderQueue = 3050; // Render on top of fog overlay (Queue 3000)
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
                activeRings.Remove(key);
            }
        }
    }

    private void EnsureRing(GameObject target, float radius, Color color)
    {
        // AnimateRings() rebuilds every active ring's geometry unconditionally each LateUpdate
        // (right after this call), so an already-tracked ring needs no work here.
        if (activeRings.ContainsKey(target)) return;

        // Create ring decal GameObject. World-space positions (rebuilt every frame, see
        // RebuildRingGeometry) so each vertex around the circle samples its OWN terrain height —
        // a single flat world-space Y (the old approach) made the ring visibly clip below the
        // surface on any slope/hill wide enough to intersect the ring's own footprint.
        GameObject ring = new GameObject($"SelectionRing_{target.name}");

        LineRenderer lr = ring.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.startWidth = 0.2f;
        lr.endWidth = 0.2f;
        lr.material = ringMaterial;
        lr.startColor = color;
        lr.endColor = color;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.positionCount = RingSegments;

        var info = new RingInfo { ringObject = ring, lineRenderer = lr, radius = radius, currentScale = 1.35f };
        if (circleMaterial != null) info.circle = MakeCircle(ring.transform, color);
        activeRings[target] = info;
        RebuildRingGeometry(target, info);
    }

    // Hovl magic-circle texture on a flat quad under the line ring; one material per team colour.
    private Transform MakeCircle(Transform parent, Color color)
    {
        if (!circleMaterials.TryGetValue(color, out var mat))
        {
            mat = new Material(circleMaterial);
            // the rune texture is sparse (7% bright), so push the tint well past white
            mat.SetColor("_TintColor", new Color(color.r, color.g, color.b, 1f) * 2.5f);
            circleMaterials[color] = mat;
        }
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(parent, false);
        var r = quad.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return quad.transform;
    }

    /// <summary>
    /// Recomputes every vertex of the ring in world space, each sampling the real terrain height
    /// directly beneath it, so the ring hugs slopes/hills instead of clipping into them.
    /// </summary>
    private void RebuildRingGeometry(GameObject target, RingInfo info)
    {
        if (target == null || info.lineRenderer == null) return;

        Vector3 center = target.transform.position;
        float scaledRadius = info.radius * info.currentScale;
        float angleStep = 360f / RingSegments;

        for (int i = 0; i < RingSegments; i++)
        {
            float rad = Mathf.Deg2Rad * (i * angleStep);
            float x = center.x + Mathf.Cos(rad) * scaledRadius;
            float z = center.z + Mathf.Sin(rad) * scaledRadius;
            Vector3 sample = new Vector3(x, 0f, z);
            float groundY = BridgeCrossing.TryGetBridgeSurfaceY(sample, out float bridgeY)
                ? bridgeY
                : MapVisualBuilder.GetTerrainHeightAtWorld(sample);
            ringPointsScratch[i] = new Vector3(x, groundY + 0.08f, z);
        }

        info.lineRenderer.SetPositions(ringPointsScratch);

        if (info.circle != null)
        {
            float groundY = MapVisualBuilder.GetTerrainHeightAtWorld(center);
            info.circle.position = new Vector3(center.x, groundY + 0.1f, center.z);
            info.circle.rotation = Quaternion.Euler(90f, Time.time * 20f, 0f);
            info.circle.localScale = Vector3.one * (scaledRadius * 2.3f);
        }
    }

    private void AnimateRings()
    {
        float pulse = 1f + Mathf.Sin(Time.time * 4f) * 0.04f;
        foreach (var kvp in activeRings)
        {
            RingInfo info = kvp.Value;
            if (info.ringObject == null) continue;

            // Smoothly decay any initial scale pop down to the rhythmic pulse, then rebuild
            // geometry every frame anyway (the target may be moving across uneven terrain).
            info.currentScale = Mathf.Lerp(info.currentScale, pulse, Time.deltaTime * 12f);
            RebuildRingGeometry(kvp.Key, info);
        }
    }
}
