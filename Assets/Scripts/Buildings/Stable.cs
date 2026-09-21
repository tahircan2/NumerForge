using UnityEngine;

/// <summary>
/// Stable — Feudal Age (Age II) Military Building (Section 8.2 & 13.4).
/// Trains high-mobility Cavalry units (2 Population, 70F, 50G).
/// </summary>
public class Stable : Building
{
    protected override void Start()
    {
        buildingType = BuildingType.Stable;
        maxHealth = 700;
        currentHealth = 700;
        cost = new ResourceCost(0, 180, 60); // 180 Wood, 60 Gold per Section 8.2
        base.Start();
    }

    public bool TrainCavalry()
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority && NetworkedActionRequest.Instance != null)
        {
            return NetworkedActionRequest.Instance.RequestTrainUnitAuthoritative(teamId, BuildingType.Stable);
        }
        ResourceCost cavalryCost = new ResourceCost(70, 0, 50); // 70 Food, 50 Gold (Section 8.1)
        return QueueUnit(UnitType.Cavalry, cavalryCost, 7.5f, popCost: 2); // 2 Population
    }

    protected override void SpawnUnit(UnitType type)
    {
        Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.8f;
        spawnPos.y = 1.0f;

        GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        capsule.name = $"{teamId}_Cavalry";
        capsule.transform.position = spawnPos;

        Unit unit = capsule.AddComponent<Unit>();
        unit.teamId = teamId;
        unit.unitType = UnitType.Cavalry;
        unit.counterType = CounterType.Cavalry;
        unit.maxHealth = 180;
        unit.currentHealth = 180;
        unit.attackDamage = 18;
        unit.armor = 3;
        unit.attackRange = 1.5f;
        unit.moveSpeed = 4.8f;
        unit.populationCost = 2; // 2 Population
        unit.unitValue = 8;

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

        Debug.Log($"[Stable] 🐎 Trained Cavalry for {teamId} at {spawnPos}! Pop: 2, HP: 180, ATK: 18, Armor: 3, Spd: 4.8");
    }
}
