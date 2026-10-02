using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Solo opponent (Player2). It plays through the same ActionPlan pipeline as the AI commander: each decision is a one-action
/// ActionPlan that GameActionValidator checks against host state and AiCommanderPanel.ExecutePlanOnHost registers and executes
/// atomically. Only the human-approval step is replaced by the bot's own policy. Worker gathering uses the same host command
/// a human click does (the schema has no GATHER). It reads only its own state plus fog-visible enemies; the enemy base is
/// assumed to mirror its own (symmetric map). Host/offline only, opt-in from the lobby ("Bota Karşı").
/// </summary>
public class SoloBotController : MonoBehaviour
{
    public const string Team = "Player2";
    private const float DecisionSeconds = 4f;
    private const float WaveCooldownSeconds = 60f;
    private const int WaveSize = 8;
    private const int WantedWorkers = 12;
    private const int BuildSearchRadius = 14;

    private float nextDecision;
    private float nextWave;
    private int planCounter;
    private bool trainArcher;

    private void Update()
    {
        var net = RTSNetworkManager.Instance;
        if (!CombatSystem.IsAuthority || net == null || !net.soloBot || net.lobbyState != NetworkLobbyState.InGame) return;
        if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded) return;
        if (Time.time < nextDecision) return;
        nextDecision = Time.time + DecisionSeconds;
        Tick();
    }

    private void Tick()
    {
        var eco = PlayerEconomy.Instance?.GetEconomy(Team);
        if (eco == null) return;
        TownCenter tc = OwnBuilding<TownCenter>();
        if (tc == null) return;

        AssignIdleWorkers(tc, eco);

        if (eco.maxPopulation - eco.currentPopulation <= 3 && Count(BuildingType.House) < 4) TryBuild(BuildingType.House, tc);
        if (CountWorkers() < WantedWorkers) TryTrain(UnitType.Worker, 2);

        if (!AnySiteUnderConstruction())
        {
            foreach (var type in new[] { BuildingType.Barracks, BuildingType.ArcheryRange, BuildingType.Academy })
                if (Count(type) == 0 && TryBuild(type, tc)) break;
        }

        int nextAge = eco.currentAge + 1;
        if (nextAge <= 3 && PlayerEconomy.TeamHasBuilding(Team, BuildingType.Academy)) TryPlan("Advance age", new ActionData { actionType = "RESEARCH", technologyId = nextAge == 2 ? "AgeII" : "AgeIII" });

        trainArcher = !trainArcher;
        if (!TryTrain(trainArcher ? UnitType.Archer : UnitType.Spearman, 2)) TryTrain(trainArcher ? UnitType.Spearman : UnitType.Archer, 2);

        if (Time.time >= nextWave) TryAttackWave(tc);
    }

    private void AssignIdleWorkers(TownCenter tc, TeamEconomyData eco)
    {
        var net = NetworkedActionRequest.Instance;
        if (net == null) return;
        foreach (var w in FindObjectsByType<WorkerUnit>())
        {
            if (w == null || w.teamId != Team || w.IsDead || w.IsGarrisoned || w.isConstructing || w.state != UnitState.Idle) continue;
            ResourceType want = eco.food <= eco.wood && eco.food <= eco.gold ? ResourceType.Food : eco.wood <= eco.gold ? ResourceType.Wood : ResourceType.Gold;
            ResourceNode node = NearestNode(tc.transform.position, want) ?? NearestNode(tc.transform.position, null);
            if (node != null) net.ExecuteHostGatherValidation(Team, w.unitId, node.name);
        }
    }

    private static ResourceNode NearestNode(Vector3 from, ResourceType? type)
    {
        ResourceNode best = null;
        float bestD = float.MaxValue;
        foreach (var n in FogOfWarManager.RegisteredResources)
        {
            if (n == null || n.IsDepleted || (type.HasValue && n.resourceType != type.Value)) continue;
            float d = Vector3.Distance(from, n.transform.position);
            if (d < bestD) { bestD = d; best = n; }
        }
        return best;
    }

    private bool TryTrain(UnitType unit, int count) =>
        TryPlan($"Train {count} {unit}", new ActionData { actionType = "TRAIN_UNIT", unitType = unit.ToString(), count = count });

    private bool TryBuild(BuildingType type, TownCenter tc)
    {
        Node node = GridManager.Instance != null ? GridManager.Instance.NodeFromWorldPoint(tc.transform.position) : null;
        if (node == null) return false;
        var origin = new Vector2Int(node.gridX, node.gridY);
        foreach (var tile in BuildingPlacementManager.ValidTilesAround(type, Team, origin, BuildSearchRadius))
            return TryPlan($"Build {type}", new ActionData { actionType = "BUILD", buildingType = type.ToString(), targetTile = tile });
        return false;
    }

    private void TryAttackWave(TownCenter tc)
    {
        var army = new List<string>();
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && !u.IsGarrisoned && u.teamId == Team && u.unitType != UnitType.Worker && u.unitType != UnitType.NumericAdept)
                army.Add(u.unitId);
        if (army.Count < WaveSize) return;

        var gm = GridManager.Instance;
        if (gm == null) return;
        Vector2Int target = VisibleEnemyTile() ?? Mirror(tc, gm);
        if (TryPlan("Attack wave", new ActionData { actionType = "MOVE_GROUP", unitIds = army, targetTile = target }))
            nextWave = Time.time + WaveCooldownSeconds;
    }

    // Fog-fair target: the nearest enemy unit this team can currently see.
    private static Vector2Int? VisibleEnemyTile()
    {
        var gm = GridManager.Instance;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned || u.teamId == Team || !VisibilityService.IsEnemyVisible(Team, u.transform.position)) continue;
            Node n = gm.NodeFromWorldPoint(u.transform.position);
            if (n != null) return new Vector2Int(n.gridX, n.gridY);
        }
        return null;
    }

    private static Vector2Int Mirror(TownCenter own, GridManager gm)
    {
        Node n = gm.NodeFromWorldPoint(own.transform.position);
        return n == null ? new Vector2Int(gm.gridSizeX / 2, gm.gridSizeY / 2) : new Vector2Int(gm.gridSizeX - 1 - n.gridX, gm.gridSizeY - 1 - n.gridY);
    }

    // The validator gates the plan quietly first; only a valid plan is registered and executed through the shared host path.
    private bool TryPlan(string summary, ActionData action)
    {
        var plan = new ActionPlanData { summary = summary, confidence = 1f, plan_id = $"bot-{++planCounter}" };
        plan.actions.Add(action);
        if (!GameActionValidator.ValidatePlan(plan.actions, null, Team).AllValid) return false;
        return AiCommanderPanel.ExecutePlanOnHost(plan, Team, out _);
    }

    private static T OwnBuilding<T>() where T : Building
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is T t && t.teamId == Team && !t.IsDestroyed && !t.IsUnderConstruction) return t;
        return null;
    }

    private static int Count(BuildingType type)
    {
        int n = 0;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == Team && !b.IsDestroyed && b.buildingType == type) n++;
        return n;
    }

    private static bool AnySiteUnderConstruction()
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == Team && !b.IsDestroyed && b.IsUnderConstruction) return true;
        return false;
    }

    private static int CountWorkers()
    {
        int n = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && u.teamId == Team && u.unitType == UnitType.Worker) n++;
        return n;
    }
}
