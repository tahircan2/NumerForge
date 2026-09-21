using UnityEngine;

public class ArcheryRange : Building
{
    public GameObject archerPrefab;

    protected override void Start()
    {
        buildingType = BuildingType.ArcheryRange;
        maxHealth = 500;
        currentHealth = 500;
        cost = new ResourceCost(0, 150, 0); // 150 Wood
        base.Start();
    }

    public bool TrainArcher()
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority && NetworkedActionRequest.Instance != null)
        {
            return NetworkedActionRequest.Instance.RequestTrainUnitAuthoritative(teamId, BuildingType.ArcheryRange);
        }
        ResourceCost cost = new ResourceCost(40, 0, 40); // 40 Food, 40 Gold (Master Spec 8.1 & units.json)
        return QueueUnit(UnitType.Archer, cost, 6.0f, popCost: 1);
    }

    protected override void SpawnUnit(UnitType type)
    {
        Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.5f;

        GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        capsule.name = $"{teamId}_Archer";
        capsule.transform.position = spawnPos;

        Unit unit = capsule.AddComponent<Unit>();
        unit.teamId = teamId;
        unit.unitType = UnitType.Archer;
        unit.counterType = CounterType.Ranged;
        unit.maxHealth = 80;
        unit.currentHealth = 80;
        unit.attackDamage = 12;
        unit.armor = 0;
        unit.attackRange = 5.5f;
        unit.moveSpeed = 3.4f;
        unit.unitValue = 5;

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

        Debug.Log($"[ArcheryRange] Trained Archer (HP:{unit.maxHealth}, ATK:{unit.attackDamage}, Range:{unit.attackRange}) for {teamId}");
    }
}
