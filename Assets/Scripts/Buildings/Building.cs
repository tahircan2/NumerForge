using System;
using System.Collections.Generic;
using UnityEngine;

public class Building : MonoBehaviour
{
    [Header("Building Identity")]
    public string buildingId;
    public string teamId = "Player1";
    public BuildingType buildingType = BuildingType.TownCenter;

    [Header("Stats (Section 8.2 Data Contract)")]
    public int maxHealth = 500;
    public int currentHealth = 500;
    public int armor = 5;
    public ResourceCost cost = new ResourceCost(0, 150, 0);

    [Header("Spawn Settings")]
    public Transform spawnPoint;

    protected Queue<UnitType> buildQueue = new Queue<UnitType>();
    protected float buildTimer;
    protected bool isTraining;

    public bool IsDestroyed => currentHealth <= 0;
    public bool IsTraining => isTraining;
    public int QueueCount => buildQueue != null ? buildQueue.Count : 0;
    public event Action<Building> OnBuildingDestroyed;

    protected virtual void Start()
    {
        if (string.IsNullOrEmpty(buildingId))
            buildingId = System.Guid.NewGuid().ToString();
        currentHealth = maxHealth;
        // Register in FogOfWar Entity Registry (replaces FindObjectsByType every frame)
        FogOfWarManager.RegisterBuilding(this);
        // Stamp this building's footprint locally — much faster than full RefreshGrid
        GridManager.Instance?.StampBuildingObstacle(this);
    }

    protected virtual void Update()
    {
        if (IsDestroyed) return;
        ProcessTrainingQueue();
    }

    protected virtual void ProcessTrainingQueue()
    {
        if (buildQueue.Count == 0) return;

        buildTimer -= Time.deltaTime;
        if (buildTimer <= 0)
        {
            UnitType unitToSpawn = buildQueue.Dequeue();
            SpawnUnit(unitToSpawn);

            if (buildQueue.Count > 0)
            {
                buildTimer = GetUnitTrainTime(buildQueue.Peek());
            }
            else
            {
                isTraining = false;
            }
        }
    }

    public virtual bool QueueUnit(UnitType type, ResourceCost unitCost, float trainTime, int popCost = 1)
    {
        if (PlayerEconomy.Instance == null)
        {
            Debug.LogError("[Building.QueueUnit] PlayerEconomy.Instance is NULL!");
            return false;
        }

        bool canAfford = PlayerEconomy.Instance.CanAfford(unitCost, popCost, teamId);
        if (!canAfford)
        {
            var eco = PlayerEconomy.Instance.GetEconomy(teamId);
            Debug.LogWarning($"[Building.QueueUnit] CanAfford failed for {teamId}! Food: {eco.food}/{unitCost.food}, Wood: {eco.wood}/{unitCost.wood}, Gold: {eco.gold}/{unitCost.gold}, Pop: {eco.currentPopulation}+{popCost}/{eco.maxPopulation}");
            return false;
        }

        if (PlayerEconomy.Instance.DeductResources(unitCost, popCost, teamId))
        {
            buildQueue.Enqueue(type);
            if (!isTraining)
            {
                isTraining = true;
                buildTimer = trainTime;
            }
            return true;
        }

        return false;
    }

    protected virtual float GetUnitTrainTime(UnitType type) => 5.0f;

    protected virtual void SpawnUnit(UnitType type)
    {
        // P1-4: Spiral spawn clearing — find nearest free grid cell to avoid unit stacking at same position
        Vector3 baseSpawn = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.5f;
        Vector3 spawnPos = FindSpiralSpawnPosition(baseSpawn);
        Debug.Log($"[Building] Spawned {type} at {spawnPos}");
    }

    /// <summary>
    /// P1-4: Searches for the nearest walkable, physics-clear spawn position in a spiral
    /// pattern around the base spawn point, preventing unit stacking.
    /// </summary>
    protected Vector3 FindSpiralSpawnPosition(Vector3 basePos)
    {
        // Try the base position first
        if (IsSpawnPositionFree(basePos)) return basePos;

        // Spiral outward: radius 1, 2, 3 tiles in 8 compass directions
        for (int r = 1; r <= 5; r++)
        {
            float step = r * 1.0f;
            Vector3[] candidates = new Vector3[]
            {
                basePos + new Vector3( step, 0,  0),
                basePos + new Vector3(-step, 0,  0),
                basePos + new Vector3( 0,    0,  step),
                basePos + new Vector3( 0,    0, -step),
                basePos + new Vector3( step, 0,  step),
                basePos + new Vector3(-step, 0,  step),
                basePos + new Vector3( step, 0, -step),
                basePos + new Vector3(-step, 0, -step),
            };
            foreach (var pt in candidates)
            {
                if (IsSpawnPositionFree(pt)) return pt;
            }
        }
        return basePos; // Final fallback
    }

    private bool IsSpawnPositionFree(Vector3 pos)
    {
        // Check grid walkability
        if (GridManager.Instance != null)
        {
            Node n = GridManager.Instance.NodeFromWorldPoint(pos);
            if (n == null || !n.isWalkable) return false;
        }
        // Check physics: no overlapping unit or building collider
        Collider[] cols = Physics.OverlapSphere(pos, 0.6f);
        foreach (var c in cols)
        {
            if (c == null) continue;
            if (c.GetComponentInParent<Unit>() != null || c.GetComponentInParent<Building>() != null) return false;
        }
        return true;
    }

    private Coroutine flashRoutine;

    public virtual void TakeDamage(int damage)
    {
        if (IsDestroyed) return;

        currentHealth -= damage;

        if (gameObject.activeInHierarchy)
        {
            if (flashRoutine != null) StopCoroutine(flashRoutine);
            flashRoutine = StartCoroutine(HitFlash());
        }

        if (currentHealth <= 0)
        {
            currentHealth = 0;
            DestroyBuilding();
        }
    }

    private System.Collections.IEnumerator HitFlash()
    {
        Renderer rend = GetComponent<Renderer>();
        if (rend != null)
        {
            Color orig = rend.material.color;
            rend.material.color = Color.white;
            yield return new WaitForSeconds(0.1f);
            if (rend != null && !IsDestroyed) rend.material.color = orig;
        }
    }

    protected virtual void DestroyBuilding()
    {
        Debug.Log($"[Building] 💥 {buildingType} ({teamId}) has been DESTROYED!");
        OnBuildingDestroyed?.Invoke(this);
        FogOfWarManager.UnregisterBuilding(this);

        // Disable colliders immediately so pathing, raycasts, and movement pass through destroyed building
        Collider[] colliders = GetComponentsInChildren<Collider>();
        foreach (var col in colliders)
        {
            if (col != null) col.enabled = false;
        }

        // Hide renderers and destroy overhead health bar immediately
        Renderer[] rends = GetComponentsInChildren<Renderer>();
        foreach (var r in rends)
        {
            if (r != null) r.enabled = false;
        }
        WorldHealthBar hb = GetComponentInChildren<WorldHealthBar>();
        if (hb != null) Destroy(hb.gameObject);

        // Spawn visual debris particles effect (without colliders)
        for (int i = 0; i < 6; i++)
        {
            GameObject debris = GameObject.CreatePrimitive(PrimitiveType.Cube);
            debris.name = "Debris";
            Collider dc = debris.GetComponent<Collider>();
            if (dc != null) Destroy(dc);
            debris.transform.position = transform.position + UnityEngine.Random.insideUnitSphere * 1.5f;
            debris.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.15f, 0.4f);
            Renderer dr = debris.GetComponent<Renderer>();
            if (dr != null) dr.material.color = new Color(0.3f, 0.2f, 0.1f);
            Destroy(debris, 1.5f);
        }

        // P0-4 ClearBuildingObstacle: locally restore walkability for this footprint
        GridManager.Instance?.ClearBuildingObstacle(transform.position, transform.lossyScale);
        Destroy(gameObject, 0.05f);
    }

    protected virtual void OnDestroy()
    {
        FogOfWarManager.UnregisterBuilding(this);
        // Note: ClearBuildingObstacle is called in DestroyBuilding for buildings killed in combat.
        // OnDestroy covers editor-time or force-destroyed scenarios.
        GridManager.Instance?.ClearBuildingObstacle(transform.position, transform.lossyScale);
    }
}

