using UnityEngine;

/// <summary>House — raises its team's population cap by buildings.json populationBonus while it stands (host only; clients get the cap from the snapshot).</summary>
public class House : Building
{
    private int bonus;

    protected override void Awake()
    {
        buildingType = BuildingType.House;
        base.Awake();
        if (!CombatSystem.IsAuthority || PlayerEconomy.Instance == null) return;
        bonus = GameData.GetBuilding(BuildingType.House).populationBonus;
        PlayerEconomy.Instance.AddPopulationBonus(teamId, bonus);
    }

    protected override void OnDestroy()
    {
        var economy = PlayerEconomy.Existing;
        if (bonus != 0 && economy != null) economy.AddPopulationBonus(teamId, -bonus);
        base.OnDestroy();
    }
}
