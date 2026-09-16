using UnityEngine;

public class Barracks : Building
{
    public GameObject spearmanPrefab;

    protected override void Start()
    {
        buildingType = BuildingType.Barracks;
        maxHealth = 600;
        currentHealth = 600;
        cost = new ResourceCost(0, 150, 0); // 150 Wood
        base.Start();
    }

    public bool TrainSpearman()
    {
        ResourceCost cost = new ResourceCost(60, 20, 0); // 60 Food, 20 Wood
        return QueueUnit(UnitType.Spearman, cost, 6.0f);
    }

    public bool TrainArcher()
    {
        ResourceCost cost = new ResourceCost(40, 0, 40); // 40 Food, 40 Gold
        return QueueUnit(UnitType.Archer, cost, 6.0f);
    }

    protected override void SpawnUnit(UnitType type)
    {
        Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.5f;

        if (spearmanPrefab != null && type == UnitType.Spearman)
        {
            GameObject obj = Instantiate(spearmanPrefab, spawnPos, Quaternion.identity);
            Unit unit = obj.GetComponent<Unit>();
            if (unit != null)
            {
                unit.teamId = teamId;
                unit.unitType = UnitType.Spearman;
                unit.counterType = CounterType.Spear;
            }
        }
        else
        {
            GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.transform.position = spawnPos;
            Unit unit = capsule.AddComponent<Unit>();
            unit.teamId = teamId;
            unit.unitType = type;
            unit.counterType = (type == UnitType.Archer) ? CounterType.Ranged : CounterType.Spear;
        }

        Debug.Log($"[Barracks] Trained {type} for {teamId}");
    }
}
