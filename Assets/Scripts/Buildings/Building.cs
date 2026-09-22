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
        GridManager.Instance?.RefreshGrid();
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
        Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2f;
        Debug.Log($"[Building] Spawned {type} at {spawnPos}");
    }

    // ── Health Bar ───────────────────────────────────────────────────────
    private GameObject hpBarBG;
    private GameObject hpBarFill;
    private bool hpBarBuilt = false;

    private void EnsureHPBar()
    {
        if (hpBarBuilt) return;
        hpBarBuilt = true;

        hpBarBG = GameObject.CreatePrimitive(PrimitiveType.Cube);
        hpBarBG.name = "Building_HPBar_BG";
        hpBarBG.transform.SetParent(transform, false);
        hpBarBG.transform.localPosition = new Vector3(0f, 1.7f, 0f);
        hpBarBG.transform.localScale = new Vector3(1.2f, 0.12f, 0.05f);
        hpBarBG.GetComponent<Renderer>().material.color = new Color(0.2f, 0.2f, 0.2f);
        Destroy(hpBarBG.GetComponent<Collider>());

        hpBarFill = GameObject.CreatePrimitive(PrimitiveType.Cube);
        hpBarFill.name = "Building_HPBar_Fill";
        hpBarFill.transform.SetParent(hpBarBG.transform, false);
        hpBarFill.transform.localPosition = new Vector3(-0.5f, 0f, -0.05f);
        hpBarFill.transform.localScale = new Vector3(1f, 1f, 0.8f);
        hpBarFill.GetComponent<Renderer>().material.color = Color.green;
        Destroy(hpBarFill.GetComponent<Collider>());
    }

    private void UpdateHPBar()
    {
        if (!hpBarBuilt || hpBarFill == null) return;
        float pct = (float)currentHealth / Mathf.Max(1, maxHealth);
        hpBarFill.transform.localScale = new Vector3(pct, 1f, 0.8f);
        hpBarFill.transform.localPosition = new Vector3(-0.5f + pct * 0.5f - 0.5f, 0f, -0.05f);
        hpBarFill.GetComponent<Renderer>().material.color = pct > 0.5f ? Color.green : (pct > 0.25f ? Color.yellow : Color.red);
    }

    private Coroutine flashRoutine;

    public virtual void TakeDamage(int damage)
    {
        if (IsDestroyed) return;

        EnsureHPBar();
        currentHealth -= damage;

        if (gameObject.activeInHierarchy)
        {
            if (flashRoutine != null) StopCoroutine(flashRoutine);
            flashRoutine = StartCoroutine(HitFlash());
        }

        if (currentHealth <= 0)
        {
            currentHealth = 0;
            UpdateHPBar();
            DestroyBuilding();
        }
        else
        {
            UpdateHPBar();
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

        // Disable colliders immediately so pathing, raycasts, and movement pass through destroyed building
        Collider[] colliders = GetComponentsInChildren<Collider>();
        foreach (var col in colliders)
        {
            if (col != null) col.enabled = false;
        }

        // Visual: flash red
        Renderer rend = GetComponent<Renderer>();
        if (rend != null) rend.material.color = Color.red;

        // Spawn simple debris particles effect
        for (int i = 0; i < 6; i++)
        {
            GameObject debris = GameObject.CreatePrimitive(PrimitiveType.Cube);
            debris.name = "Debris";
            debris.transform.position = transform.position + UnityEngine.Random.insideUnitSphere * 1.5f;
            debris.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.15f, 0.4f);
            Renderer dr = debris.GetComponent<Renderer>();
            if (dr != null) dr.material.color = new Color(0.3f, 0.2f, 0.1f);
            Destroy(debris, 1.5f);
        }

        GridManager.Instance?.RefreshGrid();
        Destroy(gameObject, 0.1f);
    }

    protected virtual void OnDestroy()
    {
        GridManager.Instance?.RefreshGrid();
    }
}

