using System;
using UnityEngine;

[System.Serializable]
public class TeamEconomyData
{
    public int food = 200;
    public int wood = 200;
    public int gold = 100;
    public int numberEssence = 0;
    public int currentPopulation = 1;
    public int maxPopulation = 20;
    public int currentAge = 1;
    public bool hasWheelbarrow = false;
    public bool hasForging = false;
    public bool hasScaleArmor = false;
    public bool hasBallistics = false;
}

public class PlayerEconomy : MonoBehaviour
{
    [Header("Team Economies")]
    public TeamEconomyData player1Economy = new TeamEconomyData();
    public TeamEconomyData player2Economy = new TeamEconomyData();

    private static PlayerEconomy _instance;
    public static PlayerEconomy Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindAnyObjectByType<PlayerEconomy>();
                if (_instance == null)
                {
                    GameObject go = new GameObject("PlayerEconomy_AutoCreated");
                    _instance = go.AddComponent<PlayerEconomy>();
                }
            }
            return _instance;
        }
        private set
        {
            _instance = value;
        }
    }

    public event Action OnResourcesChanged;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
    }

    public TeamEconomyData GetEconomy(string teamId = null)
    {
        if (string.IsNullOrEmpty(teamId))
        {
            teamId = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
        }
        return (teamId == "Player2") ? player2Economy : player1Economy;
    }

    public TeamEconomyData ActiveEconomy => GetEconomy();

    // Direct proxy properties to ensure 100% compatibility with single-player UI & calls
    public int food { get => ActiveEconomy.food; set => ActiveEconomy.food = value; }
    public int wood { get => ActiveEconomy.wood; set => ActiveEconomy.wood = value; }
    public int gold { get => ActiveEconomy.gold; set => ActiveEconomy.gold = value; }
    public int numberEssence { get => ActiveEconomy.numberEssence; set => ActiveEconomy.numberEssence = value; }
    public int currentPopulation { get => ActiveEconomy.currentPopulation; set => ActiveEconomy.currentPopulation = value; }
    public int maxPopulation { get => ActiveEconomy.maxPopulation; set => ActiveEconomy.maxPopulation = value; }
    public int currentAge { get => ActiveEconomy.currentAge; set => ActiveEconomy.currentAge = value; }
    public bool hasWheelbarrow { get => ActiveEconomy.hasWheelbarrow; set => ActiveEconomy.hasWheelbarrow = value; }
    public bool hasForging { get => ActiveEconomy.hasForging; set => ActiveEconomy.hasForging = value; }
    public bool hasScaleArmor { get => ActiveEconomy.hasScaleArmor; set => ActiveEconomy.hasScaleArmor = value; }
    public bool hasBallistics { get => ActiveEconomy.hasBallistics; set => ActiveEconomy.hasBallistics = value; }

    public void NotifyResourcesChanged()
    {
        OnResourcesChanged?.Invoke();
    }

    public bool CanAfford(ResourceCost cost, int popCost = 0, string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        bool hasResources = eco.food >= cost.food && eco.wood >= cost.wood && eco.gold >= cost.gold;
        bool hasPopCap = (eco.currentPopulation + popCost) <= eco.maxPopulation;
        return hasResources && hasPopCap;
    }

    public bool DeductResources(ResourceCost cost, int popCost = 0, string teamId = null)
    {
        if (!CanAfford(cost, popCost, teamId)) return false;

        TeamEconomyData eco = GetEconomy(teamId);
        eco.food -= cost.food;
        eco.wood -= cost.wood;
        eco.gold -= cost.gold;
        eco.currentPopulation += popCost;

        OnResourcesChanged?.Invoke();
        return true;
    }

    public void AddResource(ResourceType type, int amount, string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        switch (type)
        {
            case ResourceType.Food: eco.food += amount; break;
            case ResourceType.Wood: eco.wood += amount; break;
            case ResourceType.Gold: eco.gold += amount; break;
            case ResourceType.NumberEssence: eco.numberEssence += amount; break;
        }
        OnResourcesChanged?.Invoke();
    }

    public bool CanAffordEssence(int amount, string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        return eco.numberEssence >= amount;
    }

    public bool DeductEssence(int amount, string teamId = null)
    {
        if (!CanAffordEssence(amount, teamId)) return false;
        TeamEconomyData eco = GetEconomy(teamId);
        eco.numberEssence -= amount;
        OnResourcesChanged?.Invoke();
        return true;
    }

    public bool UpgradeToAge2(string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        ResourceCost cost = new ResourceCost(200, 0, 100);
        if (eco.currentAge >= 2 || !DeductResources(cost, 0, teamId)) return false;

        eco.currentAge = 2;
        eco.maxPopulation = 30; // Section 10 & 20: Age II Pop Cap is 30
        OnResourcesChanged?.Invoke();
        Debug.Log($"[PlayerEconomy] 🏛️ Researched Age II (Feudal Age) for {teamId ?? "ActivePlayer"}! Pop cap expanded to 30.");
        return true;
    }

    public bool UpgradeToAge3(string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        ResourceCost cost = new ResourceCost(500, 0, 300); // Section 8.3: 500 Food, 300 Gold
        if (eco.currentAge != 2 || !DeductResources(cost, 0, teamId)) return false;

        eco.currentAge = 3;
        eco.maxPopulation = 40; // Section 10 & 20: Age III Pop Cap is 40
        OnResourcesChanged?.Invoke();
        Debug.Log($"[PlayerEconomy] 🏛️ Researched Age III (Imperial Age) for {teamId ?? "ActivePlayer"}! Pop cap expanded to 40.");
        return true;
    }

    public bool ResearchWheelbarrow(string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        ResourceCost cost = new ResourceCost(75, 50, 0);
        if (eco.hasWheelbarrow || !DeductResources(cost, 0, teamId)) return false;

        eco.hasWheelbarrow = true;
        string targetTeam = teamId ?? (SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1");
        WorkerUnit[] workers = FindObjectsByType<WorkerUnit>();
        foreach (var w in workers)
        {
            if (w != null && w.teamId == targetTeam)
            {
                w.moveSpeed *= 1.2f;
                w.carryCapacity = 15;
            }
        }
        OnResourcesChanged?.Invoke();
        Debug.Log($"[PlayerEconomy] 🛒 Researched Wheelbarrow for {targetTeam}! Workers +20% Speed, Capacity 15.");
        return true;
    }

    public bool ResearchForging(string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        ResourceCost cost = new ResourceCost(100, 0, 50);
        if (eco.hasForging || !DeductResources(cost, 0, teamId)) return false;

        eco.hasForging = true;
        string targetTeam = teamId ?? (SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1");
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u != null && u.teamId == targetTeam && !(u is WorkerUnit))
            {
                u.attackDamage += 2;
            }
        }
        OnResourcesChanged?.Invoke();
        Debug.Log($"[PlayerEconomy] ⚔️ Researched Forging for {targetTeam}! Military +2 ATK.");
        return true;
    }

    public bool ResearchScaleArmor(string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        ResourceCost cost = new ResourceCost(100, 0, 75);
        if (eco.hasScaleArmor || !DeductResources(cost, 0, teamId)) return false;

        eco.hasScaleArmor = true;
        string targetTeam = teamId ?? (SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1");
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u != null && u.teamId == targetTeam && !(u is WorkerUnit))
            {
                u.armor += 2;
            }
        }
        OnResourcesChanged?.Invoke();
        Debug.Log($"[PlayerEconomy] 🛡️ Researched Scale Armor for {targetTeam}! Military +2 Armor.");
        return true;
    }

    public bool ResearchBallistics(string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        ResourceCost cost = new ResourceCost(0, 150, 100);
        if (eco.hasBallistics || !DeductResources(cost, 0, teamId)) return false;

        eco.hasBallistics = true;
        string targetTeam = teamId ?? (SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1");
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u != null && u.teamId == targetTeam && (u.unitType == UnitType.Archer || u.unitType == UnitType.NumericAdept))
            {
                u.attackRange += 1.5f;
            }
        }
        OnResourcesChanged?.Invoke();
        Debug.Log($"[PlayerEconomy] 🎯 Researched Ballistics for {targetTeam}! Ranged units +1.5m Range.");
        return true;
    }

    public void ApplyTechnologiesToUnit(Unit u)
    {
        if (u == null) return;
        TeamEconomyData eco = GetEconomy(u.teamId);
        if (eco == null) return;

        if (u is WorkerUnit w)
        {
            if (eco.hasWheelbarrow)
            {
                w.moveSpeed *= 1.2f;
                w.carryCapacity = 15;
            }
        }
        else
        {
            if (eco.hasForging) u.attackDamage += 2;
            if (eco.hasScaleArmor) u.armor += 2;
            if (eco.hasBallistics && (u.unitType == UnitType.Archer || u.unitType == UnitType.NumericAdept))
            {
                u.attackRange += 1.5f;
            }
        }
    }

    public void ReleasePopulation(int popCost, string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        eco.currentPopulation = Mathf.Max(0, eco.currentPopulation - popCost);
        OnResourcesChanged?.Invoke();
    }
}
