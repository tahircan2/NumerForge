using UnityEngine;

/// <summary>
/// Academy — Military Technology & Research Hub (Section 8.2 & buildings.json).
/// Unlocks powerful unit technologies:
/// 1. Forging (+2 ATK to all military units)
/// 2. Scale Armor (+2 Armor to all military units)
/// 3. Ballistics (+1.5m Range to Archers and Adepts)
/// 4. Wheelbarrow (+20% Worker Speed & 15 capacity)
/// </summary>
public class Academy : Building
{
    protected override void Start()
    {
        buildingType = BuildingType.Academy;
        maxHealth = 600;
        currentHealth = 600;
        armor = 4;
        cost = new ResourceCost(0, 150, 50); // 150 Wood, 50 Gold per Section 8.2 & buildings.json
        base.Start();
    }

    public bool ResearchForging()
    {
        if (PlayerEconomy.Instance == null) return false;
        return PlayerEconomy.Instance.ResearchForging(teamId);
    }

    public bool ResearchScaleArmor()
    {
        if (PlayerEconomy.Instance == null) return false;
        return PlayerEconomy.Instance.ResearchScaleArmor(teamId);
    }

    public bool ResearchBallistics()
    {
        if (PlayerEconomy.Instance == null) return false;
        return PlayerEconomy.Instance.ResearchBallistics(teamId);
    }

    public bool ResearchWheelbarrow()
    {
        if (PlayerEconomy.Instance == null) return false;
        return PlayerEconomy.Instance.ResearchWheelbarrow(teamId);
    }
}
