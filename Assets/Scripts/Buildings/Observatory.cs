using UnityEngine;

/// <summary>
/// Observatory — Age II Arcane & Telemetry Building (Section 8.2, 13.6 & buildings.json).
/// Features:
/// 1. Passively generates Number Essence (+2 every 5 seconds per Section 8.2).
/// 2. Provides advanced Weather Forecast Telemetry (tracks timerRemaining & nextWeather).
/// 3. Trains Numeric Adepts (2 Population, 50F, 60G).
/// </summary>
public class Observatory : Building
{
    [Header("Observatory Telemetry & Essence Generation")]
    public float essenceInterval = 5.0f;
    private float nextEssenceTick = 5.0f;
    public int essencePerTick = 2;

    protected override void Start()
    {
        buildingType = BuildingType.Observatory;
        maxHealth = 500;
        currentHealth = 500;
        armor = 3;
        cost = new ResourceCost(0, 120, 60); // 120 Wood, 60 Gold per buildings.json & Section 8.2
        nextEssenceTick = essenceInterval;
        base.Start();
    }

    protected override void Update()
    {
        base.Update();

        if (IsDestroyed) return;

        // Passive Number Essence Generation
        nextEssenceTick -= Time.deltaTime;
        if (nextEssenceTick <= 0f)
        {
            nextEssenceTick = essenceInterval;
            if (PlayerEconomy.Instance != null)
            {
                PlayerEconomy.Instance.AddResource(ResourceType.NumberEssence, essencePerTick, teamId);
                Debug.Log($"[Observatory] ⚛️ Generated +{essencePerTick} Number Essence for {teamId}.");
            }
        }
    }

    public bool TrainNumericAdept()
    {
        // 50 Food, 60 Gold, 2 Pop (Single Source of Truth: units.json)
        ResourceCost adeptCost = new ResourceCost(50, 0, 60);
        return QueueUnit(UnitType.NumericAdept, adeptCost, 7.0f, popCost: 2); // 2 Population
    }

    public string GetWeatherForecastText()
    {
        if (WeatherManager.Instance == null) return "Weather telemetry offline";
        return $"Forecast: {WeatherManager.Instance.nextWeather} approaching in {WeatherManager.Instance.timerRemaining:F0}s (Current: {WeatherManager.Instance.currentWeather})";
    }

    protected override void SpawnUnit(UnitType type)
    {
        Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.8f;
        spawnPos.y = 1.0f;

        GameObject adeptObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        adeptObj.name = $"{teamId}_NumericAdept";
        adeptObj.transform.position = spawnPos;

        Unit unit = adeptObj.AddComponent<Unit>();
        unit.teamId = teamId;
        unit.unitType = UnitType.NumericAdept;
        unit.counterType = CounterType.None;
        unit.maxHealth = 60;
        unit.currentHealth = 60;
        unit.attackDamage = 8;
        unit.armor = 0;
        unit.attackRange = 4.0f;
        unit.moveSpeed = 3.2f;
        unit.populationCost = 2; // 2 Population per units.json
        unit.unitValue = 1; // Base Value 1 (Section 8.1)

        Renderer r = adeptObj.GetComponent<Renderer>();
        if (r != null)
        {
            // Mystic Arcane color (Purple / Magenta tinted with team)
            Color baseColor = (teamId == "Player1") ? new Color(0.5f, 0.2f, 0.9f) : new Color(0.85f, 0.1f, 0.45f);
            r.material.color = baseColor;
        }

        // Add Arcane Staff primitive decoration
        GameObject staff = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        staff.name = "Adept_Staff";
        staff.transform.SetParent(adeptObj.transform, false);
        staff.transform.localPosition = new Vector3(0.4f, 0.5f, 0.2f);
        staff.transform.localScale = new Vector3(0.04f, 1.2f, 0.04f);
        var staffR = staff.GetComponent<Renderer>();
        if (staffR != null) staffR.material.color = new Color(0.3f, 0.18f, 0.1f);
        var staffCol = staff.GetComponent<Collider>();
        if (staffCol != null) Object.Destroy(staffCol);

        GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "Staff_Orb";
        orb.transform.SetParent(staff.transform, false);
        orb.transform.localPosition = new Vector3(0, 1.05f, 0);
        orb.transform.localScale = new Vector3(2.5f, 0.25f, 2.5f);
        var orbR = orb.GetComponent<Renderer>();
        if (orbR != null) orbR.material.color = new Color(0.2f, 0.9f, 1.0f); // Glowing cyan orb
        var orbCol = orb.GetComponent<Collider>();
        if (orbCol != null) Object.Destroy(orbCol);

        adeptObj.AddComponent<NetworkedUnit>();

        if (WorldDecorator.Instance != null)
        {
            WorldDecorator.Instance.DecorateUnit(unit);
        }

        Debug.Log($"[Observatory] ✨ Trained Numeric Adept for {teamId} at {spawnPos}! Pop: 2, HP: 60, ATK: 8, Rng: 4.0, Base Value: 1");
    }
}
