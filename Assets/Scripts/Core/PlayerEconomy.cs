using System;
using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class TeamEconomyData
{
    public int food;
    public int wood;
    public int gold;
    public int numberEssence;
    public int currentPopulation;
    public int maxPopulation;
    public int agePopulationCap;   // cap granted by the highest Age reached
    public int populationBonus;    // from standing Houses
    public int currentAge = 1;
    public List<string> researched = new List<string>();   // technology keys from technologies.json

    public bool HasResearched(string techKey) => researched.Contains(techKey);

    public static TeamEconomyData CreateStarting()
    {
        var c = GameData.Constants;
        return new TeamEconomyData
        {
            food = MatchModifiers.Start(c.startingResources.food, MatchModifiers.StartFood),
            wood = MatchModifiers.Start(c.startingResources.wood, MatchModifiers.StartWood),
            gold = MatchModifiers.Start(c.startingResources.gold, MatchModifiers.StartGold),
            numberEssence = c.startingEssence,
            currentPopulation = GameData.GetUnit(UnitType.Worker).populationCost, // the starting worker
            maxPopulation = GameData.FindTechnology("AgeI").populationCap,
            agePopulationCap = GameData.FindTechnology("AgeI").populationCap,
            currentAge = 1
        };
    }
}

public class PlayerEconomy : MonoBehaviour
{
    [Header("Team Economies")]
    public TeamEconomyData player1Economy;
    public TeamEconomyData player2Economy;

    private static PlayerEconomy _instance;
    public static PlayerEconomy Existing => _instance != null ? _instance : FindAnyObjectByType<PlayerEconomy>();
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
        player1Economy = TeamEconomyData.CreateStarting();
        player2Economy = TeamEconomyData.CreateStarting();
    }

    public TeamEconomyData GetEconomy(string teamId = null)
    {
        // Fail closed: an unknown team must never read or spend another team's economy.
        switch (GetTeamOrLocal(teamId))
        {
            case "Player1": return player1Economy;
            case "Player2": return player2Economy;
            default: throw new ArgumentException($"Unknown team '{teamId}'", nameof(teamId));
        }
    }

    public void NotifyResourcesChanged()
    {
        if (OnResourcesChanged == null) return;
        foreach (Action observer in OnResourcesChanged.GetInvocationList())
            try { observer(); }
            catch (Exception e) { Debug.LogWarning($"[PlayerEconomy] Resource observer failed ({e.GetType().Name})."); }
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

        NotifyResourcesChanged();
        return true;
    }

    /// <summary>Returns spent resources (and population) — used when a queued unit or construction is cancelled.</summary>
    public void Refund(ResourceCost cost, int popCost = 0, string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        eco.food += cost.food;
        eco.wood += cost.wood;
        eco.gold += cost.gold;
        eco.currentPopulation = Mathf.Max(0, eco.currentPopulation - popCost);
        NotifyResourcesChanged();
    }

    public void AddResource(ResourceType type, int amount, string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        switch (type)
        {
            case ResourceType.Food: eco.food += amount; break;
            case ResourceType.Wood: eco.wood += amount; break;
            case ResourceType.Gold: eco.gold += amount; break;
            case ResourceType.NumberEssence:
                eco.numberEssence = Mathf.Min(GameData.Constants.essenceStorageCap, eco.numberEssence + amount);
                break;
        }
        NotifyResourcesChanged();
    }

    public bool CanAffordEssence(int amount, string teamId = null)
    {
        return GetEconomy(teamId).numberEssence >= amount;
    }

    public bool DeductEssence(int amount, string teamId = null)
    {
        if (!CanAffordEssence(amount, teamId)) return false;
        GetEconomy(teamId).numberEssence -= amount;
        NotifyResourcesChanged();
        return true;
    }

    public void ReleasePopulation(int popCost, string teamId = null)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        eco.currentPopulation = Mathf.Max(0, eco.currentPopulation - popCost);
        NotifyResourcesChanged();
    }

    // ── Ages & technologies (technologies.json) ───────────────────────────

    /// <summary>
    /// Checks every rule for researching an age or technology: known id, not yet researched,
    /// age gate, owned prerequisite buildings / researched prerequisite techs, and cost.
    /// </summary>
    public bool CanResearch(string techIdOrAlias, string teamId, out string reason)
    {
        var tech = GameData.FindTechnology(techIdOrAlias);
        if (tech == null) { reason = $"Unknown technology '{techIdOrAlias}'"; return false; }

        teamId = GetTeamOrLocal(teamId);
        TeamEconomyData eco = GetEconomy(teamId);
        if (eco.HasResearched(tech.key) || (tech.IsAge && eco.currentAge >= tech.age))
        {
            reason = $"{tech.name} is already researched";
            return false;
        }
        if (IsResearchQueued(teamId, tech.key))
        {
            reason = $"{tech.name} is already being researched";
            return false;
        }

        if (tech.IsAge ? eco.currentAge != tech.age - 1 : eco.currentAge < tech.age)
        {
            reason = tech.IsAge ? $"{tech.name} requires Age {tech.age - 1}" : $"{tech.name} requires Age {tech.age}";
            return false;
        }

        if (tech.prerequisites != null)
        {
            foreach (string p in tech.prerequisites)
            {
                bool met = Enum.TryParse(p, out BuildingType bt) ? TeamHasBuilding(teamId, bt) : eco.HasResearched(p);
                if (!met) { reason = $"{tech.name} requires {p}"; return false; }
            }
        }

        if (FindResearchAcademy(teamId) == null)
        {
            reason = TeamHasBuilding(teamId, BuildingType.Academy)
                ? $"Research queue full ({GameData.Constants.productionQueueLimit})"
                : "Requires a completed Academy";
            return false;
        }

        if (!CanAfford(tech.cost, 0, teamId))
        {
            reason = $"{tech.name} needs {GameData.FormatCost(tech.cost)}";
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>Validates, pays for and queues an age or technology at the team's least-busy Academy;
    /// it applies when the Academy finishes it. Returns false (no change) if any rule fails.</summary>
    public bool Research(string techIdOrAlias, string teamId)
    {
        teamId = GetTeamOrLocal(teamId);
        if (!CanResearch(techIdOrAlias, teamId, out string reason))
        {
            Debug.LogWarning($"[PlayerEconomy] Research '{techIdOrAlias}' rejected for {teamId}: {reason}");
            return false;
        }

        var tech = GameData.FindTechnology(techIdOrAlias);
        DeductResources(tech.cost, 0, teamId);
        FindResearchAcademy(teamId).EnqueueResearch(tech);
        return true;
    }

    private static bool IsResearchQueued(string teamId, string techKey)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is Academy a && !a.IsDestroyed && a.teamId == teamId && a.IsResearchQueued(techKey)) return true;
        return false;
    }

    private static Academy FindResearchAcademy(string teamId)
    {
        Academy best = null;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b is Academy a && !a.IsDestroyed && !a.IsUnderConstruction && a.teamId == teamId
                && a.ResearchQueueCount < GameData.Constants.productionQueueLimit
                && (best == null || a.ResearchQueueCount < best.ResearchQueueCount)) best = a;
        }
        return best;
    }

    /// <summary>Marks a technology researched and applies its effects without cost checks (research completion, cheats).</summary>
    public void CompleteResearch(GameData.TechDef tech, string teamId)
    {
        TeamEconomyData eco = GetEconomy(teamId);
        if (eco.HasResearched(tech.key)) return;
        eco.researched.Add(tech.key);

        var at = tech.IsAge ? BuildingType.TownCenter : BuildingType.Academy;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == teamId && b.buildingType == at && !b.IsDestroyed)
                VfxPool.Play(tech.IsAge ? "Age_Up" : "Tech_Done", b.transform.position);

        if (tech.IsAge)
        {
            eco.currentAge = Mathf.Max(eco.currentAge, tech.age);
            eco.agePopulationCap = Mathf.Max(eco.agePopulationCap, tech.populationCap);
            RecalculatePopulationCap(eco);
            if (WorldDecorator.Instance != null) WorldDecorator.Instance.RefreshAgeDressing(teamId);
        }

        // Units that already ran Start() get the effect now; units spawned later get it from ApplyResearchedTechnologies.
        if (tech.effects != null)
        {
            foreach (var u in FogOfWarManager.RegisteredUnits)
            {
                if (u == null || u.IsDead || u.teamId != teamId) continue;
                foreach (var e in tech.effects) u.ApplyTechEffect(e);
            }
        }

        NotifyResourcesChanged();
        Debug.Log($"[PlayerEconomy] Researched {tech.name} for {teamId}. Age {eco.currentAge}, pop cap {eco.maxPopulation}.");
    }

    /// <summary>Applies every researched technology effect to a freshly initialised unit.</summary>
    public void ApplyResearchedTechnologies(Unit u)
    {
        if (u == null) return;
        foreach (string key in GetEconomy(u.teamId).researched)
        {
            var tech = GameData.FindTechnology(key);
            if (tech?.effects == null) continue;
            foreach (var e in tech.effects) u.ApplyTechEffect(e);
        }
    }

    /// <summary>Product of every researched "Economy" multiplier for a stat (e.g. essenceRate).</summary>
    public float GetEconomyMultiplier(string teamId, string stat)
    {
        float m = 1f;
        foreach (string key in GetEconomy(teamId).researched)
        {
            var tech = GameData.FindTechnology(key);
            if (tech?.effects == null) continue;
            foreach (var e in tech.effects)
                if (e.target == "Economy" && e.stat == stat) m *= e.multiply;
        }
        return m;
    }

    /// <summary>Host only: Houses add to the Age cap, never beyond populationCeiling.</summary>
    public void AddPopulationBonus(string teamId, int delta)
    {
        var eco = GetEconomy(teamId);
        eco.populationBonus = Mathf.Max(0, eco.populationBonus + delta);
        RecalculatePopulationCap(eco);
        NotifyResourcesChanged();
    }

    private static void RecalculatePopulationCap(TeamEconomyData eco) =>
        eco.maxPopulation = Mathf.Max(eco.agePopulationCap, Mathf.Min(GameData.Constants.populationCeiling, eco.agePopulationCap + eco.populationBonus));

    public static bool TeamHasBuilding(string teamId, BuildingType type)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b != null && !b.IsDestroyed && !b.IsUnderConstruction && b.teamId == teamId && b.buildingType == type) return true;
        }
        return false;
    }

    private static string GetTeamOrLocal(string teamId)
    {
        if (!string.IsNullOrEmpty(teamId)) return teamId;
        return (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
    }
}
