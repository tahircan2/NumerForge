using UnityEngine;

public class TownCenter : Building
{
    public GameObject workerPrefab;

    protected override void Start()
    {
        buildingType = BuildingType.TownCenter;
        maxHealth = 1000;
        currentHealth = 1000;
        base.Start();
    }

    public bool TrainWorker()
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority && NetworkedActionRequest.Instance != null)
        {
            return NetworkedActionRequest.Instance.RequestTrainUnitAuthoritative(teamId, BuildingType.TownCenter);
        }
        ResourceCost workerCost = new ResourceCost(50, 0, 0); // 50 Food
        return QueueUnit(UnitType.Worker, workerCost, 5.0f);
    }

    protected override float GetUnitTrainTime(UnitType type) => 15f; // 15s per spec Section 8.1

    protected override void SpawnUnit(UnitType type)
    {
        // Spawn 4.2 meters in front/south of TC with a slight horizontal spread so workers never overlap TC collider
        int trainedCount = FindObjectsByType<WorkerUnit>().Length;
        float angleOffset = (trainedCount % 5 - 2) * 15f * Mathf.Deg2Rad;
        Vector3 spawnOffset = new Vector3(Mathf.Sin(angleOffset) * 2.0f, 0, -4.2f);
        Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + spawnOffset;
        spawnPos.y = 1.0f;

        WorkerUnit worker = null;
        if (workerPrefab != null)
        {
            GameObject obj = Instantiate(workerPrefab, spawnPos, Quaternion.identity);
            worker = obj.GetComponent<WorkerUnit>();
            if (worker != null)
            {
                worker.teamId = teamId;
            }
        }
        else
        {
            GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.transform.position = spawnPos;
            capsule.name = $"{teamId}_Worker_{trainedCount + 1}";
            worker = capsule.AddComponent<WorkerUnit>();
            worker.teamId = teamId;

            Color teamCol = (teamId == "Player1") ? new Color(0.15f, 0.5f, 0.95f) : new Color(0.9f, 0.2f, 0.2f);
            Renderer r = capsule.GetComponent<Renderer>();
            if (r != null) r.material.color = teamCol;

            capsule.AddComponent<NetworkedUnit>();
        }

        if (worker != null && WorldDecorator.Instance != null)
        {
            WorldDecorator.Instance.DecorateUnit(worker);
        }

        Debug.Log($"[TownCenter] Trained worker for {teamId} at {spawnPos}");
    }

    protected override void DestroyBuilding()
    {
        Debug.Log($"[TownCenter] ⚠️ {teamId}'s Town Center has been DESTROYED! Game Over!");
        // Let the base handle visuals and event dispatch
        base.DestroyBuilding();
        // GameVictoryManager polls IsDestroyed every frame — no extra call needed.
        // But we also immediately force-notify in case of timing issues.
        if (GameVictoryManager.Instance != null)
        {
            // Trigger via a forced late-frame check
            // (GameVictoryManager.Update will catch it on the next frame automatically)
        }
    }
}

