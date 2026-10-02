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

    // NF-04: the selection mark is a pooled Hovl magic-circle effect (Resources/VFX/PF_VFX_Select_*), tinted per kind.
    // Hovl authored sizes: circle 3 m across, healing circle 8 m.
    private class RingInfo
    {
        public ParticleSystem fx;
        public SelectionTween pop;
        public float radius, authoredDiameter;
    }

    public enum Kind { Friendly, Enemy, Resource }

    private readonly Dictionary<GameObject, RingInfo> activeRings = new Dictionary<GameObject, RingInfo>();
    private readonly HashSet<GameObject> currentlySelected = new HashSet<GameObject>();
    private readonly List<GameObject> toRemove = new List<GameObject>();

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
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
                EnsureRing(unit.gameObject, 1.2f, Kind.Friendly);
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
                EnsureRing(b.gameObject, 3.8f, isFriendly ? Kind.Friendly : Kind.Enemy);
            }
        }

        // 3. Selected Resource Node
        if (SelectionManager.Instance.SelectedResourceNode != null && !SelectionManager.Instance.SelectedResourceNode.IsDepleted)
        {
            var r = SelectionManager.Instance.SelectedResourceNode;
            currentlySelected.Add(r.gameObject);
            EnsureRing(r.gameObject, 2.2f, Kind.Resource);
        }

        // 4. Selected Enemy Unit
        if (SelectionManager.Instance.SelectedEnemyUnit != null && !SelectionManager.Instance.SelectedEnemyUnit.IsDead)
        {
            var e = SelectionManager.Instance.SelectedEnemyUnit;
            bool inFog = FogOfWarManager.Instance != null && !FogOfWarManager.Instance.IsTileVisible(SelectionManager.Instance.playerTeam, e.transform.position);

            if (!inFog)
            {
                currentlySelected.Add(e.gameObject);
                EnsureRing(e.gameObject, 1.3f, Kind.Enemy);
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
                if (info.fx != null) info.fx.Stop(true, ParticleSystemStopBehavior.StopEmitting); // the pool takes it back once the sparks die
                activeRings.Remove(key);
            }
        }
    }

    private void EnsureRing(GameObject target, float radius, Kind kind)
    {
        if (activeRings.ContainsKey(target)) return;
        Vector3 pos = GroundPoint(target.transform.position);
        var fx = VfxPool.Play("Select_" + kind, pos, 1f, true);
        if (fx == null) return;
        VfxPool.Play("Select_Pop", pos, radius * 0.5f, true);
        activeRings[target] = new RingInfo { fx = fx, pop = fx.GetComponent<SelectionTween>(), radius = radius, authoredDiameter = kind == Kind.Resource ? 8f : 3f };
    }

    private static Vector3 GroundPoint(Vector3 p) => new Vector3(p.x, Height(p.x, p.z), p.z);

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
            var info = kvp.Value;
            if (kvp.Key == null || info.fx == null) continue;
            float pop = info.pop != null ? info.pop.Scale : 1f;
            info.fx.transform.position = GroundPoint(kvp.Key.transform.position);
            info.fx.transform.localScale = Vector3.one * (info.radius * 2f * 1.15f * pulse * pop / info.authoredDiameter);
        }
    }
}
