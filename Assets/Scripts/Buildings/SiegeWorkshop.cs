using UnityEngine;

/// <summary>
/// SiegeWorkshop — Feudal Age (Age II) Military Building (Section 8.2 & 13.4).
/// Trains heavy Siege weapons / Battering Rams (3 Population, 60F, 100W, 80G).
/// </summary>
public class SiegeWorkshop : Building
{
    protected override void Start()
    {
        buildingType = BuildingType.SiegeWorkshop;
        maxHealth = 800;
        currentHealth = 800;
        armor = 5;
        cost = new ResourceCost(0, 220, 100); // 220 Wood, 100 Gold per Section 8.2 & buildings.json
        base.Start();
    }

    public bool TrainSiegeEngine()
    {
        // 60 Food, 100 Wood, 80 Gold (Single Source of Truth: units.json & Master Spec Section 8.1)
        ResourceCost siegeCost = new ResourceCost(60, 100, 80);
        return QueueUnit(UnitType.Siege, siegeCost, 9.0f, popCost: 3); // 3 Population
    }

    public bool TrainSiege() => TrainSiegeEngine();

    protected override void SpawnUnit(UnitType type)
    {
        Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.8f;
        spawnPos.y = 1.0f;

        // Visual representation: Heavy Siege Battering Ram / Wagon (Cube body with wheels)
        GameObject siegeObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        siegeObj.name = $"{teamId}_SiegeEngine";
        siegeObj.transform.position = spawnPos;
        siegeObj.transform.localScale = new Vector3(1.3f, 0.9f, 1.6f);

        Unit unit = siegeObj.AddComponent<Unit>();
        unit.teamId = teamId;
        unit.unitType = UnitType.Siege;
        unit.counterType = CounterType.None; // Siege is special siege class
        unit.maxHealth = 120;
        unit.currentHealth = 120;
        unit.attackDamage = 25; // 3x against buildings = 75 dmg!
        unit.armor = 1;
        unit.attackRange = 5.5f;
        unit.moveSpeed = 2.2f; // Slow heavy siege unit
        unit.populationCost = 3; // 3 Population per units.json
        unit.unitValue = 5;

        Renderer r = siegeObj.GetComponent<Renderer>();
        if (r != null)
        {
            Color teamCol = (teamId == "Player1") ? new Color(0.2f, 0.35f, 0.7f) : new Color(0.7f, 0.2f, 0.2f);
            r.material.color = teamCol;
        }

        // Add 4 wheel decorations
        Vector3[] wheelOffsets = new Vector3[]
        {
            new Vector3(-0.7f, -0.3f, 0.5f),
            new Vector3(0.7f, -0.3f, 0.5f),
            new Vector3(-0.7f, -0.3f, -0.5f),
            new Vector3(0.7f, -0.3f, -0.5f)
        };
        foreach (var offset in wheelOffsets)
        {
            GameObject wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = "Siege_Wheel";
            wheel.transform.SetParent(siegeObj.transform, false);
            wheel.transform.localPosition = offset;
            wheel.transform.localScale = new Vector3(0.3f, 0.1f, 0.3f);
            wheel.transform.localRotation = Quaternion.Euler(0, 0, 90f);
            var wheelR = wheel.GetComponent<Renderer>();
            if (wheelR != null) wheelR.material.color = new Color(0.35f, 0.2f, 0.1f);
            var col = wheel.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
        }

        siegeObj.AddComponent<NetworkedUnit>();

        if (WorldDecorator.Instance != null)
        {
            WorldDecorator.Instance.DecorateUnit(unit);
        }

        Debug.Log($"[SiegeWorkshop] 🏰 Trained Battering Ram for {teamId} at {spawnPos}! Pop: 3, HP: 120, ATK: 25 (3x vs Buildings), Armor: 1, Spd: 2.2");
    }
}
