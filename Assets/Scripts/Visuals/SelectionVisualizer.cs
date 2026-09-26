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

    private readonly Dictionary<GameObject, GameObject> activeRings = new Dictionary<GameObject, GameObject>();
    private Material ringMaterial;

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
    }

    private void LateUpdate()
    {
        UpdateSelectionRings();
        AnimateRings();
    }

    private void UpdateSelectionRings()
    {
        if (SelectionManager.Instance == null) return;

        HashSet<GameObject> currentlySelected = new HashSet<GameObject>();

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
        List<GameObject> toRemove = new List<GameObject>();
        foreach (var kvp in activeRings)
        {
            if (kvp.Key == null || !currentlySelected.Contains(kvp.Key))
            {
                toRemove.Add(kvp.Key);
            }
        }

        foreach (var key in toRemove)
        {
            if (activeRings.TryGetValue(key, out GameObject ringObj))
            {
                if (ringObj != null) Destroy(ringObj);
                activeRings.Remove(key);
            }
        }
    }

    private void EnsureRing(GameObject target, float radius, Color color)
    {
        if (activeRings.ContainsKey(target))
        {
            // Position follow — track the real terrain height (hills/riverbanks), never a fixed
            // world Y, otherwise the ring floats above hills or sinks below the ground/riverbed.
            if (activeRings[target] != null)
            {
                float groundY = MapVisualBuilder.GetTerrainHeightAtWorld(target.transform.position);
                activeRings[target].transform.position = new Vector3(target.transform.position.x, groundY + 0.08f, target.transform.position.z);
            }
            return;
        }

        // Create ring decal GameObject
        GameObject ring = new GameObject($"SelectionRing_{target.name}");
        float initialGroundY = MapVisualBuilder.GetTerrainHeightAtWorld(target.transform.position);
        ring.transform.position = new Vector3(target.transform.position.x, initialGroundY + 0.08f, target.transform.position.z);
        ring.transform.localScale = Vector3.one * 1.35f; // Initial selection pop scale

        LineRenderer lr = ring.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.startWidth = 0.12f;
        lr.endWidth = 0.12f;
        lr.material = ringMaterial;
        lr.startColor = color;
        lr.endColor = color;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;

        int segments = 32;
        Vector3[] points = new Vector3[segments];
        float angleStep = 360f / segments;
        for (int i = 0; i < segments; i++)
        {
            float rad = Mathf.Deg2Rad * (i * angleStep);
            points[i] = new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
        }
        lr.positionCount = segments;
        lr.SetPositions(points);

        activeRings[target] = ring;
    }

    private void AnimateRings()
    {
        float pulse = 1f + Mathf.Sin(Time.time * 4f) * 0.04f;
        foreach (var kvp in activeRings)
        {
            if (kvp.Value != null)
            {
                // Smoothly decay any initial scale pop down to the rhythmic pulse
                Vector3 curScale = kvp.Value.transform.localScale;
                float targetScale = pulse;
                float newScale = Mathf.Lerp(curScale.x, targetScale, Time.deltaTime * 12f);
                kvp.Value.transform.localScale = new Vector3(newScale, 1f, newScale);
            }
        }
    }
}
