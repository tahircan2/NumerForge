using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Solo opponent (Player2). It plays through the same ActionPlan pipeline as the AI commander: each decision is a one-action
/// ActionPlan that GameActionValidator checks against host state and AiCommanderPanel.ExecutePlanOnHost registers and executes
/// atomically. Only the human-approval step is replaced by the bot's own policy. Worker gathering uses the same host command
/// a human click does (the schema has no GATHER). It reads only its own state plus fog-visible enemies; the enemy base is
/// assumed to mirror its own (symmetric map). Host/offline only, opt-in from the lobby ("Bota Karşı").
/// A6: a strategist picks a posture (ai/bot/bot_profiles.json) by utility; the macro step executes that posture's build
/// order and unit mix at the difficulty's decision rate. No resource bonus at any difficulty.
/// </summary>
public class SoloBotController : MonoBehaviour
{
    public const string Team = "Player2";
    private const int BuildSearchRadius = 14;
    private const float EnemyMemorySeconds = 90f;
    private const float SwitchMargin = 1.15f;

    private GameData.BotDifficulty difficulty;
    private GameData.BotPosture posture;
    private float matchStart;
    private float nextDecision;
    private float nextStrategy;
    private float nextWave;
    private int planCounter;
    private int mixIndex;

    // Fog-fair memory: enemy units this team has seen, keyed by id, forgotten after EnemyMemorySeconds unseen.
    private readonly Dictionary<string, (UnitType type, float seenAt)> seenEnemies = new Dictionary<string, (UnitType, float)>();

    public readonly List<string> PostureHistory = new List<string>();
    public int AttackCount { get; private set; }

    private void Update()
    {
        var net = RTSNetworkManager.Instance;
        if (!CombatSystem.IsAuthority || net == null || !net.soloBot || net.lobbyState != NetworkLobbyState.InGame)
        {
            difficulty = null;
            return;
        }
        if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded) return;
        if (difficulty == null) Begin(net.botDifficulty);
        if (Time.time < nextDecision) return;
        nextDecision = Time.time + difficulty.decisionSeconds;
        Tick();
    }

    private void Begin(string difficultyName)
    {
        difficulty = GameData.GetBotDifficulty(difficultyName) ?? GameData.GetBotDifficulty("Normal");
        posture = null;
        matchStart = Time.time;
        nextDecision = nextStrategy = Time.time;
        nextWave = Time.time + difficulty.waveCooldownSeconds;
        mixIndex = 0;
        seenEnemies.Clear();
        PostureHistory.Clear();
        AttackCount = 0;
        Debug.Log($"[SoloBot] difficulty {difficulty.name}");
    }

    private void Tick()
    {
        var eco = PlayerEconomy.Instance?.GetEconomy(Team);
        if (eco == null) return;
        TownCenter tc = OwnBuilding<TownCenter>();
        if (tc == null) return;

        float baseRadius = GameData.GetBuilding(BuildingType.TownCenter).visionRadius * 2f * (GridManager.Instance != null ? GridManager.Instance.nodeRadius : 0.5f);
        Vector2Int? threat = Scout(tc.transform.position, baseRadius, out int threatCount);
        if (Time.time >= nextStrategy || (threatCount > 0 && posture?.name != "Defend"))
        {
            nextStrategy = Time.time + difficulty.strategistSeconds;
            ChoosePosture(eco, threatCount);
        }
        if (posture == null) return;

        AssignIdleWorkers(tc, eco);

        if (eco.maxPopulation - eco.currentPopulation <= 3 && Count(BuildingType.House) < difficulty.maxHouses) TryBuild(BuildingType.House, tc);
        if (CountWorkers() < Mathf.Max(4, difficulty.workerTarget + posture.workerDelta)) TryTrain(UnitType.Worker, 1);

        if (!AnySiteUnderConstruction())
            foreach (var type in posture.Builds)
                if (Count(type) == 0 && TryBuild(type, tc)) break;

        if (posture.advanceAge && eco.currentAge < 3) TryResearchNext(eco, ages: true);
        if (posture.research) TryResearchNext(eco, ages: false);

        TrainMilitary(tc);

        var army = Army();
        if (threat.HasValue && army.Count > 0)
            TryPlan("Defend base", new ActionData { actionType = "MOVE_GROUP", unitIds = army, targetTile = threat.Value });
        else if (posture.attacks && Time.time >= nextWave && army.Count >= difficulty.waveSize)
            TryAttackWave(tc, army);
    }

    // Strategist: utility per allowed posture from what the bot itself has seen; switches only on a clear margin.
    private void ChoosePosture(TeamEconomyData eco, int threatCount)
    {
        int workers = CountWorkers();
        int ownArmy = Army().Count;
        int enemyArmy = 0;
        foreach (var e in seenEnemies.Values) if (e.type != UnitType.Worker) enemyArmy++;
        int bank = eco.food + eco.wood + eco.gold;
        float minutes = (Time.time - matchStart) / 60f;

        GameData.BotPosture best = null;
        float bestScore = float.MinValue, currentScore = float.MinValue;
        foreach (var name in difficulty.postures)
        {
            var p = GameData.GetBotPosture(name);
            float score = name switch
            {
                "Defend" => threatCount > 0 ? 2f + 0.5f * threatCount : enemyArmy > ownArmy * 1.5f + 2 ? 1.2f : 0.1f,
                "Boom" => (workers < difficulty.workerTarget ? 1f + (difficulty.workerTarget - workers) / (float)difficulty.workerTarget : 0.4f) * (enemyArmy > ownArmy ? 0.5f : 1f),
                "Rush" => eco.currentAge == 1 && minutes < 5f ? 1.2f - 0.1f * enemyArmy : 0.2f,
                "Timing" => eco.currentAge >= 2 ? 1f + 0.5f * ownArmy / Mathf.Max(1, difficulty.waveSize) : 0.4f,
                "Tech" => eco.currentAge < 3 && bank > 600 ? 1.3f : 0.5f,
                _ => 0f
            };
            if (p == posture) currentScore = score;
            if (score > bestScore) { bestScore = score; best = p; }
        }

        if (best == null || best == posture || (posture != null && bestScore < currentScore * SwitchMargin)) return;
        Debug.Log($"[SoloBot] posture {posture?.name ?? "-"} → {best.name} ({difficulty.name}, army {ownArmy} vs seen {enemyArmy}, threat {threatCount})");
        posture = best;
        PostureHistory.Add(best.name);
    }

    // Updates enemy memory from visible units only; returns the tile of a visible enemy army unit near the base, if any.
    private Vector2Int? Scout(Vector3 basePos, float baseRadius, out int threatCount)
    {
        threatCount = 0;
        Vector2Int? threat = null;
        var gm = GridManager.Instance;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned || u.teamId == Team || !VisibilityService.IsEnemyVisible(Team, u.transform.position)) continue;
            seenEnemies[u.unitId] = (u.unitType, Time.time);
            if (u.unitType == UnitType.Worker || Vector3.Distance(u.transform.position, basePos) > baseRadius) continue;
            threatCount++;
            Node n = gm != null ? gm.NodeFromWorldPoint(u.transform.position) : null;
            if (n != null && !threat.HasValue) threat = new Vector2Int(n.gridX, n.gridY);
        }

        var stale = new List<string>();
        foreach (var kv in seenEnemies) if (Time.time - kv.Value.seenAt > EnemyMemorySeconds) stale.Add(kv.Key);
        foreach (var id in stale) seenEnemies.Remove(id);
        return threat;
    }

    // Counter-composition: train what beats the most-seen enemy type; if its production building is missing, build it.
    private void TrainMilitary(TownCenter tc)
    {
        if (difficulty.counterComposition && MostSeenEnemy() is UnitType enemy)
            foreach (UnitType u in System.Enum.GetValues(typeof(UnitType)))
            {
                if (u == UnitType.Worker || !GameData.Counters(u, enemy.ToString())) continue;
                if (TryTrain(u, 2)) return;
                if (System.Enum.TryParse(GameData.GetUnit(u).trainedAt, out BuildingType at) && Count(at) == 0 && !AnySiteUnderConstruction())
                    TryBuild(at, tc);
            }

        var mix = posture.Units;
        for (int i = 0; i < mix.Length; i++)
            if (TryTrain(mix[(mixIndex + i) % mix.Length], 2))
            {
                mixIndex = (mixIndex + i + 1) % mix.Length;
                return;
            }
    }

    private UnitType? MostSeenEnemy()
    {
        var counts = new Dictionary<UnitType, int>();
        foreach (var e in seenEnemies.Values)
            if (e.type != UnitType.Worker) counts[e.type] = counts.TryGetValue(e.type, out int c) ? c + 1 : 1;
        UnitType? best = null;
        int bestCount = 0;
        foreach (var kv in counts) if (kv.Value > bestCount) { bestCount = kv.Value; best = kv.Key; }
        return best;
    }

    // The validator rejects anything not yet allowed (prerequisites, cost, age), so trying in data order is enough.
    private void TryResearchNext(TeamEconomyData eco, bool ages)
    {
        foreach (var t in GameData.Technologies)
        {
            if (t.IsAge != ages || (ages ? t.age != eco.currentAge + 1 : eco.HasResearched(t.key))) continue;
            if (TryPlan($"Research {t.key}", new ActionData { actionType = "RESEARCH", technologyId = t.key })) return;
        }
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

    private void TryAttackWave(TownCenter tc, List<string> army)
    {
        var gm = GridManager.Instance;
        if (gm == null) return;
        Vector2Int target = VisibleEnemyTile() ?? Mirror(tc, gm);
        if (TryPlan("Attack wave", new ActionData { actionType = "MOVE_GROUP", unitIds = army, targetTile = target }))
        {
            nextWave = Time.time + difficulty.waveCooldownSeconds;
            AttackCount++;
        }
    }

    private static List<string> Army()
    {
        var army = new List<string>();
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && !u.IsGarrisoned && u.teamId == Team && u.unitType != UnitType.Worker && u.unitType != UnitType.NumericAdept)
                army.Add(u.unitId);
        return army;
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
