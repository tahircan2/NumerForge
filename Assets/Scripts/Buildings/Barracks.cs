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
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority && NetworkedActionRequest.Instance != null)
        {
            return NetworkedActionRequest.Instance.RequestTrainUnitAuthoritative(teamId, BuildingType.Barracks);
        }
        ResourceCost cost = new ResourceCost(60, 0, 20); // 60 Food, 20 Gold (Single Source of Truth: units.json)
        return QueueUnit(UnitType.Spearman, cost, 6.0f, popCost: 1);
    }

    protected override void SpawnUnit(UnitType type)
    {
        // P1-4: Use spiral spawn position to prevent unit stacking / physics jamming
        Vector3 baseSpawn = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.5f;
        Vector3 spawnPos = FindSpiralSpawnPosition(baseSpawn);

        GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        capsule.name = $"{teamId}_{type}";
        capsule.transform.position = spawnPos;

        Unit unit = capsule.AddComponent<Unit>();
        unit.teamId = teamId;
        unit.unitType = type;

        if (type == UnitType.Spearman)
        {
            unit.counterType = CounterType.Spear;
            unit.maxHealth = 120;
            unit.currentHealth = 120;
            unit.attackDamage = 14;
            unit.armor = 2;
            unit.attackRange = 1.8f;
            unit.moveSpeed = 3.6f;
            unit.unitValue = 6;
        }
        else if (type == UnitType.Archer)
        {
            unit.counterType = CounterType.Ranged;
            unit.maxHealth = 80;
            unit.currentHealth = 80;
            unit.attackDamage = 12;
            unit.armor = 0;
            unit.attackRange = 5.5f;
            unit.moveSpeed = 3.4f;
            unit.unitValue = 5;
        }
        else if (type == UnitType.Cavalry)
        {
            unit.counterType = CounterType.Cavalry;
            unit.maxHealth = 180;
            unit.currentHealth = 180;
            unit.attackDamage = 18;
            unit.armor = 3;
            unit.attackRange = 1.5f;
            unit.moveSpeed = 4.8f;
            unit.unitValue = 8;
        }

        Renderer r = capsule.GetComponent<Renderer>();
        if (r != null)
        {
            Color teamCol = (teamId == "Player1") ? new Color(0.15f, 0.5f, 0.95f) : new Color(0.9f, 0.2f, 0.2f);
            r.material.color = teamCol;
        }

        capsule.AddComponent<NetworkedUnit>();

        if (WorldDecorator.Instance != null)
        {
            WorldDecorator.Instance.DecorateUnit(unit);
        }

        Debug.Log($"[Barracks] Trained {type} (HP:{unit.maxHealth}, ATK:{unit.attackDamage}, Counter:{unit.counterType}, Val:{unit.unitValue}) for {teamId} at {spawnPos:F1}");
    }
}
