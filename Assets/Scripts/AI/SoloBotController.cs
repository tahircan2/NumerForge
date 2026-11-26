using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Solo opponent (Player2). It plays through the same ActionPlan pipeline as the AI commander: each decision is a one-action
/// ActionPlan that GameActionValidator checks against host state and AiCommanderPanel.ExecutePlanOnHost registers and executes
/// atomically. Only the human-approval step is replaced by the bot's own policy. Worker gathering uses the same host command
/// a human click does (the schema has no GATHER). It reads only its own state plus fog-visible enemies; the enemy base is
/// assumed to mirror its own (symmetric map). Host/offline only, opt-in from the lobby ("Bota Karşı").
/// A6: a strategist picks a posture (ai/bot/bot_profiles.json) by utility; the macro step executes that posture's build
/// order and unit mix at the difficulty's decision rate. No resource bonus at any difficulty.
/// A6-02: a faster tactical layer (Normal/Hard) uses the same host unit commands a human click does (the schema has no
/// ATTACK/GARRISON): low-HP fallback, focus fire, Siege on buildings, workers shelter in the Town Center during a raid,
/// rally points; Adept operations go through CAST_OPERATION plans. Targets are fog-visible enemies only.
/// A6-03: at "LLM Komutan" the posture comes from the AI service (gateway /strategy), rule-based on any failure.
/// </summary>
public class SoloBotController : MonoBehaviour
{
    // A6-04: the bot-vs-bot arena runs a second controller as Player1 with its own difficulty.
    public string Team = "Player2";
    public string DifficultyOverride;
    // AR-Q15c: arena run/seed tag for the gateway's decision log (not sent to the model).
    public string TraceRunId;
    public int TraceSeed;
    private const int BuildSearchRadius = 14;
    private const float EnemyMemorySeconds = 90f;
    private const float SwitchMargin = 1.15f;

    private GameData.BotDifficulty difficulty;
    private GameData.BotPosture posture;
    private float matchStart;
    private float nextDecision;
    private float nextStrategy;
    private float llmHoldUntil;
    private float nextWave;
    private float lastWave;
    private int planCounter;
    private int mixIndex;
    private float nextTactic;
    private bool scouted;
    private bool sheltering;

    private readonly HashSet<string> retreated = new HashSet<string>();
    private readonly HashSet<string> proofUnits = new HashSet<string>();
    private readonly List<Unit> visibleEnemies = new List<Unit>();

    // Fog-fair memory: enemy units this team has seen, keyed by id, forgotten after EnemyMemorySeconds unseen.
    private readonly Dictionary<string, (UnitType type, float seenAt)> seenEnemies = new Dictionary<string, (UnitType, float)>();
    // AR-Q15: enemy buildings this team has seen, kept until it sees the spot empty (same rule as the fog ghosts).
    private readonly Dictionary<string, (BuildingType type, Vector3 pos, float seenAt)> seenBuildings = new Dictionary<string, (BuildingType, Vector3, float)>();
    private float nextRescout, lastScoutAt;
    private bool economyFirst;

    public readonly List<string> PostureHistory = new List<string>();
    public int AttackCount { get; private set; }
    public int LlmDirectives { get; private set; }
    public int LlmFallbacks { get; private set; }
    public int ScoutOrders { get; private set; }
    public int ScoutsTrained { get; private set; }
    public float FirstScoutSeconds { get; private set; } = -1;
    public int ProofGroupDecisions { get; private set; }
    public int ProofAdjustments { get; private set; }
    public int OperationAttempts { get; private set; }
    public int OperationSuccesses { get; private set; }

    private static readonly string StrategyUrl = new System.Uri(new System.Uri(AiRequestRouter.GatewayUrl), "/strategy").ToString();
    private bool llmPending;
    private GameData.TechDef investGoal;
    private UnitType? focusUnit;
    private bool underThreat;
    public int Investments { get; private set; }
    public bool LlmPending => llmPending;
    private bool llmFailing;
    private int matchId;

    [System.Serializable] private class PostureOption { public string name; public string label; public bool attacks, advanceAge, research; public int workerDelta; }
    [System.Serializable] private class InvestOption { public string key, kind, effect; public int food, wood, gold; public string[] missing; }
    [System.Serializable] private class Trace { public string runId, team; public int seed; }
    [System.Serializable] private class UnitOption { public string unit; public string[] counters; public int food, wood, gold; }
    [System.Serializable] private class StrategyRequest { public Situation situation; public PostureOption[] postures; public InvestOption[] investments; public UnitOption[] units; public Trace trace; }
    [System.Serializable] private class StrategyReply { public bool ok; public string posture; public string invest; public string focus; public string reason; public string error_code; public float latency_ms; }
    [System.Serializable]
    public class Situation
    {
        public float minutes;
        public int age, food, wood, gold, population, maxPopulation, workers, idleWorkers, army, armyHpPercent, waveSize, attacksSoFar;
        public int workerTarget, secondsSinceWave;
        public int proofsOwn, proofsEnemy, proofsToWin, proofTarget, proofSecondsLeft;
        public string[] seenEnemies, ownArmy, seenEnemyBuildings;
        public int secondsSinceScout;
        public string weather, currentPosture, currentInvest, currentFocus;
        public int investFoodLeft, investWoodLeft, investGoldLeft;
        public string phase;
        public string[] events;
    }

    private void Update()
    {
        var net = RTSNetworkManager.Instance;
        if (!CombatSystem.IsAuthority || net == null || !net.soloBot || net.lobbyState != NetworkLobbyState.InGame)
        {
            difficulty = null;
            return;
        }
        if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded) return;
        if (difficulty == null) Begin(string.IsNullOrEmpty(DifficultyOverride) ? net.botDifficulty : DifficultyOverride);
        if (difficulty.tacticSeconds > 0f && Time.time >= nextTactic)
        {
            nextTactic = Time.time + difficulty.tacticSeconds;
            Tactics();
        }
        if (Time.time < nextDecision) return;
        nextDecision = Time.time + difficulty.decisionSeconds;
        Tick();
    }

    private void Begin(string difficultyName)
    {
        difficulty = GameData.GetBotDifficulty(difficultyName) ?? GameData.GetBotDifficulty("Normal");
        posture = null;
        matchStart = Time.time;
        nextDecision = nextStrategy = llmHoldUntil = Time.time;
        nextWave = Time.time + difficulty.waveCooldownSeconds;
        lastWave = Time.time;
        mixIndex = 0;
        nextTactic = Time.time;
        scouted = sheltering = false;
        retreated.Clear();
        proofUnits.Clear();
        seenEnemies.Clear();
        seenBuildings.Clear();
        nextRescout = Time.time + difficulty.rescoutSeconds;
        lastScoutAt = -1f;
        PostureHistory.Clear();
        AttackCount = LlmDirectives = LlmFallbacks = 0;
        ScoutsTrained = 0;
        ScoutOrders = ProofGroupDecisions = ProofAdjustments = OperationAttempts = OperationSuccesses = 0;
        FirstScoutSeconds = -1;
        llmFailing = false;
        investGoal = null;
        focusUnit = null;
        Investments = 0;
        matchId++;
        Debug.Log($"[SoloBot] {Team} difficulty {difficulty.name}");
    }

    private void Tick()
    {
        var eco = PlayerEconomy.Instance?.GetEconomy(Team);
        if (eco == null) return;
        TownCenter tc = OwnBuilding<TownCenter>();
        if (tc == null) return;

        Vector2Int? threat = Scout(tc.transform.position, BaseRadius(), out int threatCount);
        underThreat = threatCount > 0;
        if (Time.time >= nextStrategy || (threatCount > 0 && posture?.name != "Defend"))
        {
            nextStrategy = Time.time + difficulty.strategistSeconds;
            // LLM Komutan: the opening and a base under attack stay rule-based (fast path); the model sets the rest.
            if (posture == null || threatCount > 0 || !difficulty.llmStrategist) ChoosePosture(eco, threatCount);
            // AR-Q9: the LLM path's counterpart of SwitchMargin — a model switch is held so an attack posture can mass a wave.
            if (difficulty.llmStrategist && threatCount == 0 && !llmPending && Time.time >= llmHoldUntil) StartCoroutine(AskLlmStrategist(eco));
        }
        if (posture == null) return;
        if (!difficulty.llmStrategist || llmFailing) ChooseRuleInvestment(eco);

        AssignIdleWorkers(tc, eco);

        if (eco.maxPopulation - eco.currentPopulation <= 3 && Count(BuildingType.House) < difficulty.maxHouses && !AnySiteUnderConstruction(BuildingType.House)) TryBuild(BuildingType.House, tc);
        // Wild food gone: farm it instead (re-sown fields). One farm per ~3 workers, capped by the level. Not before minute 4 with a
        // seven-worker economy: an unexplored base also reads as "no food nodes", and an early farm cost Hard 4 of 5 matches against Normal.
        if (difficulty.maxFarms > 0 && RTSNetworkManager.MatchElapsed > 240f && CountWorkers() >= 7 && NearestNode(Team, tc.transform.position, ResourceType.Food) == null && Count(BuildingType.Farm) < Mathf.Min(difficulty.maxFarms, Mathf.Max(2, (CountWorkers() + 2) / 3))
            && !AnySiteUnderConstruction(BuildingType.Farm)) TryBuild(BuildingType.Farm, tc);
        // Age II onward, once the first soldiers stand, a watchtower a few tiles out from the Town Center (never walls: the bot does not wall in).
        if (difficulty.maxTowers > 0 && eco.currentAge >= 2 && Army().Count >= 6 && Count(BuildingType.Tower) < difficulty.maxTowers
            && !AnySiteUnderConstruction(BuildingType.Tower)) TryBuild(BuildingType.Tower, tc, 6);
        bool needWorkers = CountWorkers() < Mathf.Max(4, WorkerBase(eco) + posture.workerDelta);
        if (needWorkers) TryTrain(UnitType.Worker, 1);
        economyFirst = needWorkers;

        if (!AnySiteUnderConstruction())
            foreach (var type in posture.Builds)
                if (Count(type) == 0 && TryBuild(type, tc)) break;

        if (investGoal != null) PursueInvestment(eco, tc);
        if ((!difficulty.llmStrategist || llmFailing) && posture.research) TryResearchNext(eco, ages: false);

        // AR-Q11: below the worker goal, food goes to workers; a 40-food archer used to win every tick and the
        // economy never grew past a few gatherers.
        if (threatCount > 0 || !needWorkers) TrainMilitary(tc, threatCount > 0);
        SendScout(tc);
        Rescout(tc, threatCount);
        if (threatCount == 0 && !needWorkers) { HelpBuild(); HarvestEssence(eco); }

        var army = Army();
        if (threatCount > 0)
        {
            ReleaseProofUnits();
            if (threat.HasValue && army.Count > 0)
                TryPlan("Defend base", new ActionData { actionType = "MOVE_GROUP", unitIds = army, targetTile = threat.Value });
        }
        else
        {
            TryProof(tc);
            army.RemoveAll(proofUnits.Contains);
            if (Time.time >= nextWave && army.Count > 0 && Starved(tc, eco)) TryAttackWave(tc, army, 1);
            // AR-Q12: a non-attacking posture still commits an army twice the wave size instead of idling it at home.
            else if (Time.time >= nextWave && army.Count >= difficulty.waveSize * (posture.attacks ? 1 : 2)) TryAttackWave(tc, army, difficulty.waveSize);
        }
    }

    /// <summary>Own units only; a bounded subset sum, nearest units first, never opponent Values.</summary>
    public static List<Unit> ProofGroup(IEnumerable<Unit> units, string team, int target, Vector3 centre, float remaining, Unit adjusted = null, int adjustedValue = 0)
    {
        var c = GameData.Constants.obeliskProof;
        if (target < c.targetMin || target > c.targetMax || remaining < c.holdSeconds) return null;
        var candidates = new List<Unit>();
        foreach (var unit in units)
        {
            if (!ObeliskProofManager.CountsForProof(unit, team)) continue;
            int value = unit == adjusted ? adjustedValue : unit.unitValue;
            if (value <= 0 || value > target) continue;
            float distance = Vector2.Distance(new Vector2(unit.transform.position.x, unit.transform.position.z), new Vector2(centre.x, centre.z));
            // ponytail: straight-line arrival estimate; route-aware feasibility belongs to measured arena failures.
            if (distance > c.zoneRadius && (unit.moveSpeed <= 0 || (distance - c.zoneRadius) / unit.moveSpeed + c.holdSeconds > remaining)) continue;
            candidates.Add(unit);
        }
        candidates.Sort((a, b) => { int d = (a.transform.position - centre).sqrMagnitude.CompareTo((b.transform.position - centre).sqrMagnitude);
            return d != 0 ? d : string.CompareOrdinal(a.unitId, b.unitId); });
        var sums = new List<Unit>[target + 1]; sums[0] = new List<Unit>();
        foreach (var unit in candidates)
        {
            int value = unit == adjusted ? adjustedValue : unit.unitValue;
            for (int sum = target; sum >= value; sum--)
                if (sums[sum] == null && sums[sum - value] != null)
                { sums[sum] = new List<Unit>(sums[sum - value]); sums[sum].Add(unit); }
        }
        return sums[target];
    }

    private void ReleaseProofUnits()
    {
        foreach (var unit in FogOfWarManager.RegisteredUnits)
            if (unit != null && unit.teamId == Team && proofUnits.Contains(unit.unitId) && unit.holdGround)
                NetworkedActionRequest.Instance?.ExecuteHostStopValidation(Team, unit.unitId, false);
        proofUnits.Clear();
    }

    private bool TryProof(TownCenter home)
    {
        var proof = ObeliskProofManager.Instance;
        var net = NetworkedActionRequest.Instance;
        var grid = GridManager.Instance;
        if (proof == null || !proof.Active || proof.Remaining < GameData.Constants.obeliskProof.holdSeconds
            || net == null || grid == null || FogOfWarManager.Instance == null) { ReleaseProofUnits(); return false; }
        ArithmeticObelisk known = null;
        foreach (var obelisk in FogOfWarManager.RegisteredObelisks)
            if (obelisk != null && VisibilityService.IsPositionExplored(Team, obelisk.transform.position))
            { known = obelisk; break; }
        if (known == null)
        {
            // Explore the nearest unknown walkable tile, never an unseen Obelisk's actual position.
            foreach (var unit in FogOfWarManager.RegisteredUnits)
                if (ObeliskProofManager.CountsForProof(unit, Team) && unit.unitType != UnitType.NumericAdept && !retreated.Contains(unit.unitId))
                {
                    if (proofUnits.Contains(unit.unitId) && unit.state == UnitState.Moving) return true;
                    ReleaseProofUnits();
                    if (!Explore(unit, true)) return false;
                    proofUnits.Add(unit.unitId);
                    return true;
                }
            ReleaseProofUnits(); return false;
        }
        var c = GameData.Constants.obeliskProof;
        var group = ProofGroup(FogOfWarManager.RegisteredUnits, Team, proof.Target, known.transform.position, proof.Remaining);
        if (group == null && TryProofAdjustment(proof, known.transform.position))
            group = ProofGroup(FogOfWarManager.RegisteredUnits, Team, proof.Target, known.transform.position, proof.Remaining);
        if (group == null) { ReleaseProofUnits(); return false; }
        var destinations = new List<(Unit, Vector3)>();
        foreach (var slot in SelectionManager.PlanGroupMove(group, FormationType.Box, known.transform.position, Vector3.forward, out _))
        {
            Vector3 destination = slot.Item2;
            Vector3 offset = destination - known.transform.position; offset.y = 0;
            if (offset.magnitude > c.zoneRadius) { ReleaseProofUnits(); return false; }
            destinations.Add((slot.Item1, destination));
        }
        var chosen = new HashSet<string>(); foreach (var unit in group) chosen.Add(unit.unitId);
        foreach (var unit in FogOfWarManager.RegisteredUnits)
        {
            if (!ObeliskProofManager.CountsForProof(unit, Team) || chosen.Contains(unit.unitId)) continue;
            if (proofUnits.Contains(unit.unitId) && unit.holdGround) net.ExecuteHostStopValidation(Team, unit.unitId, false);
            Vector3 delta = unit.transform.position - known.transform.position; delta.y = 0;
            if (unit.unitValue > 0 && delta.magnitude <= c.zoneRadius) net.ExecuteHostMoveValidation(Team, unit.unitId, home.transform.position);
        }
        foreach (var slot in destinations)
        {
            var unit = slot.Item1;
            Vector3 delta = unit.transform.position - known.transform.position; delta.y = 0;
            if (delta.magnitude <= c.zoneRadius)
            {
                if (!unit.holdGround) net.ExecuteHostStopValidation(Team, unit.unitId, true);
            }
            else if (!proofUnits.Contains(unit.unitId) || unit.state != UnitState.Moving)
            {
                net.ExecuteHostMoveValidation(Team, unit.unitId, slot.Item2);
            }
        }
        proofUnits.Clear(); foreach (var id in chosen) proofUnits.Add(id);
        ProofGroupDecisions++;
        return true;
    }

    private bool TryProofAdjustment(ObeliskProofManager proof, Vector3 centre)
    {
        var add = GameData.GetOperation("ADD");
        // ponytail: bounded own-army search at the existing decision rate; optimise only if large-army arena profiling warrants it.
        foreach (var unit in FogOfWarManager.RegisteredUnits)
        {
            if (!ObeliskProofManager.CountsForProof(unit, Team)) continue;
            var caster = OperationService.NearestAdept(Team, unit.transform.position, add.name);
            if (OperationService.CasterBlock(caster, add) != null) continue;
            for (int n = add.paramMin; n <= add.paramMax; n++)
            {
                if (OperationService.TargetBlock(caster, add, unit, n) != null) continue;
                int after = OperationService.ValueAfter(add, unit.unitValue, n);
                if (after == unit.unitValue) continue;
                if (ProofGroup(FogOfWarManager.RegisteredUnits, Team, proof.Target, centre, proof.Remaining, unit, after) != null
                    && Cast(add.name, unit, n)) { ProofAdjustments++; return true; }
            }
        }
        return false;
    }

    // Map resources are finite and every unit costs food: with no known food supply and no military unit affordable,
    // waiting can only end in a time-out, so whatever army exists attacks regardless of posture and wave size.
    private static bool Starved(TownCenter tc, TeamEconomyData eco)
    {
        if (NearestNode(tc.teamId, tc.transform.position, ResourceType.Food) != null) return false;
        foreach (UnitType u in System.Enum.GetValues(typeof(UnitType)))
            if (u != UnitType.Worker && GameData.GetUnit(u).cost.food <= eco.food) return false;
        return true;
    }

    // Strategist: utility per allowed posture from what the bot itself has seen; switches only on a clear margin.
    private void ChoosePosture(TeamEconomyData eco, int threatCount)
    {
        int workers = CountWorkers();
        int ownArmy = Army().Count;
        int enemyArmy = SeenEnemyArmy();
        int bank = eco.food + eco.wood + eco.gold;
        float minutes = (Time.time - matchStart) / 60f;

        GameData.BotPosture best = null;
        float bestScore = float.MinValue, currentScore = float.MinValue;
        int workerBase = WorkerBase(difficulty.workerTarget, eco);
        foreach (var name in difficulty.postures)
        {
            var p = GameData.GetBotPosture(name);
            float score = PostureScore(name, threatCount, workers, workerBase, ownArmy, enemyArmy, eco.currentAge, minutes, bank, difficulty.waveSize);
            if (p == posture) currentScore = score;
            if (score > bestScore) { bestScore = score; best = p; }
        }

        if (best == null || best == posture || (posture != null && bestScore < currentScore * SwitchMargin)) return;
        Debug.Log($"[SoloBot] {Team} posture {posture?.name ?? "-"} → {best.name} ({difficulty.name}, army {ownArmy} vs seen {enemyArmy}, threat {threatCount})");
        SetPosture(best);
    }

    /// <summary>The strategist's utility for one posture; shared by the bot and the advisor's fast posture hint.</summary>
    public static float PostureScore(string name, int threatCount, int workers, int workerBase, int ownArmy, int enemyArmy, int age, float minutes, int bank, int waveSize) => name switch
    {
        "Defend" => threatCount > 0 ? 2f + 0.5f * threatCount : Outnumbered(ownArmy, enemyArmy) ? 1.2f : 0.1f,
        "Boom" => (workers < workerBase ? 1f + (workerBase - workers) / (float)workerBase : 0.4f) * (enemyArmy > ownArmy ? 0.5f : 1f),
        "Rush" => age == 1 && minutes < 5f ? 1.2f - 0.1f * enemyArmy : 0.2f,
        "Timing" => age >= 2 || ownArmy >= waveSize ? 1f + 0.5f * ownArmy / Mathf.Max(1, waveSize) : 0.4f,
        "Tech" => age < 3 && bank > 600 ? 1.3f : 0.5f,
        _ => 0f
    };

    /// <summary>Rule posture among <paramref name="postures"/> (first highest score wins, as in ChoosePosture) and
    /// margin = best / second score (99 with a single option).</summary>
    public static string PostureMargin(IReadOnlyList<string> postures, System.Func<string, float> score, out float margin)
    {
        string best = null;
        float top = float.MinValue, second = float.MinValue;
        foreach (var name in postures)
        {
            float v = score(name);
            if (v > top) { second = top; top = v; best = name; }
            else if (v > second) second = v;
        }
        margin = postures.Count > 1 ? top / Mathf.Max(second, 1e-9f) : 99f;
        return best;
    }

    /// <summary>The player's own posture situation for the advisor's fast hint: own state in full, enemies only as
    /// currently fog-visible to <paramref name="team"/> (VisibilityService), "Normal" profile for targets.</summary>
    public static Situation PlayerSituation(string team, out int threatCount, out int enemyArmy)
    {
        threatCount = enemyArmy = 0;
        var eco = PlayerEconomy.Instance?.GetEconomy(team);
        var normal = GameData.GetBotDifficulty("Normal");
        if (eco == null || normal == null) return null;
        Vector3? basePos = null;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is TownCenter && !b.IsDestroyed && b.teamId == team) { basePos = b.transform.position; break; }
        var enemies = new Dictionary<UnitType, int>();
        var own = new Dictionary<UnitType, int>();
        int workers = 0, army = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead) continue;
            if (u.teamId == team)
            {
                if (u.unitType == UnitType.Worker) workers++;
                else { army++; own[u.unitType] = own.TryGetValue(u.unitType, out int c) ? c + 1 : 1; }
                continue;
            }
            if (u.IsGarrisoned || !VisibilityService.IsEnemyVisible(team, u.transform.position)) continue;
            enemies[u.unitType] = enemies.TryGetValue(u.unitType, out int e) ? e + 1 : 1;
            if (u.unitType == UnitType.Worker) continue;
            enemyArmy++;
            if (basePos.HasValue && Vector3.Distance(u.transform.position, basePos.Value) <= BaseRadius()) threatCount++;
        }
        var buildings = new HashSet<string>();
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && !b.IsDestroyed && !string.IsNullOrEmpty(b.teamId) && b.teamId != team && VisibilityService.IsBuildingVisible(team, b))
                buildings.Add(b.buildingType + " x1");
        var seenList = new List<string>();
        foreach (var kv in enemies) seenList.Add($"{kv.Key} x{kv.Value}");
        var ownList = new List<string>();
        foreach (var kv in own) ownList.Add($"{kv.Key} x{kv.Value}");
        return new Situation
        {
            minutes = Mathf.Round(RTSNetworkManager.MatchElapsed / 6f) / 10f,
            age = eco.currentAge, food = eco.food, wood = eco.wood, gold = eco.gold,
            population = eco.currentPopulation, maxPopulation = eco.maxPopulation,
            workers = workers, army = army, waveSize = normal.waveSize, workerTarget = WorkerBase(normal.workerTarget, eco),
            seenEnemies = seenList.ToArray(), ownArmy = ownList.ToArray(), seenEnemyBuildings = new List<string>(buildings).ToArray()
        };
    }

    private int SeenEnemyArmy()
    {
        int n = 0;
        foreach (var e in seenEnemies.Values) if (e.type != UnitType.Worker) n++;
        return n;
    }

    private static bool Outnumbered(int ownArmy, int enemyArmy) => enemyArmy > ownArmy * 1.5f + 2;

    private void SetPosture(GameData.BotPosture p)
    {
        posture = p;
        PostureHistory.Add(p.name);
    }

    // LLM Komutan (A6-03): the gateway's /strategy returns a typed StrategyDirective chosen from this difficulty's
    // postures. The model sees only this bot's own fog-fair view; any failure falls back to the rule-based strategist.
    private IEnumerator AskLlmStrategist(TeamEconomyData eco)
    {
        llmPending = true;
        int match = matchId;
        var asked = posture;
        var postures = new List<PostureOption>();
        // AR-Q8: the model is only asked with no threat at the base, where Defend (no attack, age or research) is a stall
        // unless the rule path would also defend against a larger seen army. Effects come from bot_profiles.json.
        bool outnumbered = Outnumbered(Army().Count, SeenEnemyArmy());
        foreach (var name in difficulty.postures)
        {
            var p = GameData.GetBotPosture(name);
            if (name == "Defend" && !outnumbered) continue;
            postures.Add(new PostureOption { name = name, label = p.label, attacks = p.attacks, advanceAge = p.advanceAge, research = p.research, workerDelta = p.workerDelta });
        }
        string body = JsonUtility.ToJson(new StrategyRequest { situation = BuildSituation(eco), postures = postures.ToArray(), investments = InvestOptions(eco), units = UnitOptions(eco),
            trace = new Trace { runId = TraceRunId ?? "", team = Team, seed = TraceSeed } });

        StrategyReply reply = null;
        string error;
        var service = AiServiceHost.Instance;
        if (service == null || !service.IsReady) error = service != null ? service.StatusText : "AI servisi yok";
        else
        {
            using (var req = new UnityWebRequest(StrategyUrl, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 25;
                yield return req.SendWebRequest();
                try { reply = JsonUtility.FromJson<StrategyReply>(req.downloadHandler.text); }
                catch (System.Exception) { reply = null; }
                error = reply != null && reply.ok ? null : reply?.error_code ?? req.error ?? "bad_reply";
            }
        }
        llmPending = false;
        if (difficulty == null || match != matchId) yield break;

        var chosen = error == null && System.Array.IndexOf(difficulty.postures, reply.posture) >= 0 ? GameData.GetBotPosture(reply.posture) : null;
        // E09: the reply answers the state at request time; a raid or rule switch since then outranks it.
        int threats = ThreatsNow();
        bool stale = chosen != null && (threats > 0 || posture != asked);
        if (chosen == null || stale)
        {
            if (stale) Debug.Log($"[SoloBot] LLM posture {chosen.name} dropped: state changed while waiting (threat {threats}, posture {asked?.name ?? "-"} → {posture?.name ?? "-"})");
            else
            {
                LlmFallbacks++;
                Debug.Log($"[SoloBot] LLM strategist failed ({error ?? $"posture '{reply?.posture}' not allowed"}) → rule-based");
                if (!llmFailing) HudOverlay.Toast("Bot: LLM stratejist ulaşılamadı — kural tabanlı");
                llmFailing = true;
                investGoal = null;
                focusUnit = null;
            }
            var now = PlayerEconomy.Instance?.GetEconomy(Team);
            if (now != null) ChoosePosture(now, threats);
            yield break;
        }
        LlmDirectives++;
        llmFailing = false;
        Debug.Log($"[SoloBot] LLM posture {posture?.name ?? "-"} → {chosen.name} ({reply.latency_ms:0} ms): {reply.reason}");
        // "" keeps the current goal so a saving plan survives turns; "none" drops it.
        var goal = string.IsNullOrEmpty(reply.invest) ? investGoal : reply.invest == "none" ? null : GameData.FindTechnology(reply.invest);
        if (goal != investGoal)
        {
            Debug.Log($"[SoloBot] {Team} invest {investGoal?.key ?? "-"} → {goal?.key ?? "-"}");
            if (goal != null) Investments++;
            investGoal = goal;
        }
        focusUnit = System.Enum.TryParse(reply.focus, out UnitType f) ? f : (UnitType?)null;
        if (chosen == posture) yield break;
        SetPosture(chosen);
        llmHoldUntil = Time.time + difficulty.postureHoldSeconds;
    }

    // AR-Q13: what the model may save for now — the next age and this age's unresearched technologies, with the
    // prerequisite buildings still missing (the bot builds them). Numbers and text come from technologies.json.
    private InvestOption[] InvestOptions(TeamEconomyData eco)
    {
        var list = new List<InvestOption>();
        foreach (var t in GameData.Technologies)
        {
            if (t.IsAge ? t.age != eco.currentAge + 1 : t.age > eco.currentAge || eco.HasResearched(t.key)) continue;
            var missing = new List<string>();
            if (t.prerequisites != null)
                foreach (var pre in t.prerequisites)
                    if (System.Enum.TryParse(pre, out BuildingType b) && Count(b) == 0) missing.Add(pre);
            var effects = new List<string>();
            if (t.effects != null) foreach (var e in t.effects) effects.Add($"{e.target} {e.stat} +{e.add} x{e.multiply}");
            string effect = (t.description + (effects.Count > 0 ? " (" + string.Join(", ", effects) + ")" : "")).Trim();
            list.Add(new InvestOption { key = t.key, kind = t.IsAge ? "age" : "technology", food = t.cost.food, wood = t.cost.wood, gold = t.cost.gold,
                effect = effect.Length > 300 ? effect.Substring(0, 300) : effect, missing = missing.ToArray() });
        }
        return list.ToArray();
    }

    // AR-Q16: military units this team can train now (age reached, production building owned), with units.json counters.
    private UnitOption[] UnitOptions(TeamEconomyData eco)
    {
        var list = new List<UnitOption>();
        foreach (UnitType u in System.Enum.GetValues(typeof(UnitType)))
        {
            if (u == UnitType.Worker || u == UnitType.Scout) continue;
            var d = GameData.GetUnit(u);
            if (d.minAge > eco.currentAge || !System.Enum.TryParse(d.trainedAt, out BuildingType at) || Count(at) == 0) continue;
            list.Add(new UnitOption { unit = u.ToString(), counters = d.counters ?? new string[0], food = d.cost.food, wood = d.cost.wood, gold = d.cost.gold });
        }
        return list.ToArray();
    }

    private void ChooseRuleInvestment(TeamEconomyData eco)
    {
        investGoal = null;
        if (!posture.advanceAge) return;
        foreach (var tech in GameData.Technologies)
            if (tech.IsAge && tech.age == eco.currentAge + 1) { investGoal = tech; break; }
    }

    private void PursueInvestment(TeamEconomyData eco, TownCenter tc)
    {
        if (investGoal == null) return;
        if (investGoal.IsAge ? eco.currentAge >= investGoal.age : eco.HasResearched(investGoal.key))
        {
            Debug.Log($"[SoloBot] {Team} invest {investGoal.key} done");
            investGoal = null;
            return;
        }
        if (investGoal.prerequisites != null)
            foreach (var pre in investGoal.prerequisites)
                if (System.Enum.TryParse(pre, out BuildingType b) && Count(b) == 0 && !AnySiteUnderConstruction()) TryBuild(b, tc);
        if (!GoalQueued()) TryPlan($"Research {investGoal.key}", new ActionData { actionType = "RESEARCH", technologyId = investGoal.key });
    }

    // A queued goal is already paid: holding the reserve through its research time starved the army (AR-Q15 trial).
    private bool GoalQueued()
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is Academy a && !a.IsDestroyed && a.teamId == Team && a.IsResearchQueued(investGoal.key)) return true;
        return false;
    }

    // AR-Q13: while saving, a spend may not dip below the goal's cost in any resource the goal needs. Workers (bounded by
    // the worker goal), Houses, the goal's own prerequisites and anything under attack are exempt.
    private bool KeepsReserve(ActionData a)
    {
        if (investGoal == null || underThreat || GoalQueued()) return true;
        ResourceCost cost;
        switch (a.actionType)
        {
            case "TRAIN_UNIT":
                // A full wave is kept while saving: with none the saving bot was overrun (F-Q14-1), with half a wave its
                // army stalled one unit short of attacking (F-Q15-2).
                if (!System.Enum.TryParse(a.unitType, out UnitType u) || u == UnitType.Worker || Army().Count < difficulty.waveSize) return true;
                var c = GameData.GetUnit(u).cost;
                int n = Mathf.Max(1, a.count);
                cost = new ResourceCost { food = c.food * n, wood = c.wood * n, gold = c.gold * n };
                break;
            case "BUILD":
                if (!System.Enum.TryParse(a.buildingType, out BuildingType b) || b == BuildingType.House
                    || (investGoal.prerequisites != null && System.Array.IndexOf(investGoal.prerequisites, b.ToString()) >= 0)) return true;
                cost = GameData.GetBuilding(b).cost;
                break;
            case "RESEARCH":
                var t = GameData.FindTechnology(a.technologyId);
                if (t == null || t == investGoal) return true;
                cost = t.cost;
                break;
            default: return true;
        }
        var eco = PlayerEconomy.Instance?.GetEconomy(Team);
        if (eco == null) return true;
        var g = investGoal.cost;
        return (g.food == 0 || eco.food - cost.food >= g.food) && (g.wood == 0 || eco.wood - cost.wood >= g.wood) && (g.gold == 0 || eco.gold - cost.gold >= g.gold);
    }

    private int ThreatsNow()
    {
        TownCenter tc = OwnBuilding<TownCenter>();
        if (tc == null) return 0;
        Scout(tc.transform.position, BaseRadius(), out int threats);
        return threats;
    }

    // Own state is fully known; enemies only as remembered sightings with their age (not seen ≠ absent).
    private Situation BuildSituation(TeamEconomyData eco)
    {
        var seen = new Dictionary<UnitType, (int count, float lastSeen)>();
        foreach (var e in seenEnemies.Values)
            seen[e.type] = seen.TryGetValue(e.type, out var c) ? (c.count + 1, Mathf.Max(c.lastSeen, e.seenAt)) : (1, e.seenAt);
        var seenList = new List<string>();
        foreach (var kv in seen) seenList.Add($"{kv.Key} x{kv.Value.count} (seen {Mathf.RoundToInt(Time.time - kv.Value.lastSeen)}s ago)");
        var own = new Dictionary<UnitType, int>();
        int hp = 0, maxHp = 0, idle = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.teamId != Team) continue;
            if (u.unitType == UnitType.Worker) { if (u.state == UnitState.Idle && !u.IsGarrisoned) idle++; continue; }
            own[u.unitType] = own.TryGetValue(u.unitType, out int c) ? c + 1 : 1;
            hp += u.currentHealth; maxHp += u.maxHealth;
        }
        var buildings = new Dictionary<BuildingType, (int count, float lastSeen)>();
        foreach (var b in seenBuildings.Values)
            buildings[b.type] = buildings.TryGetValue(b.type, out var c) ? (c.count + 1, Mathf.Max(c.lastSeen, b.seenAt)) : (1, b.seenAt);
        var buildingList = new List<string>();
        foreach (var kv in buildings) buildingList.Add($"{kv.Key} x{kv.Value.count} (seen {Mathf.RoundToInt(Time.time - kv.Value.lastSeen)}s ago)");
        var ownList = new List<string>();
        foreach (var kv in own) ownList.Add($"{kv.Key} x{kv.Value}");
        // Public Obelisk score (both HUDs show it); proofTarget 0 = no event running.
        var proof = ObeliskProofManager.Instance;
        bool p1 = Team == "Player1";
        return new Situation
        {
            proofsOwn = proof == null ? 0 : p1 ? proof.ProofsP1 : proof.ProofsP2,
            proofsEnemy = proof == null ? 0 : p1 ? proof.ProofsP2 : proof.ProofsP1,
            proofsToWin = GameData.Constants.obeliskProof.proofsToWin,
            proofTarget = proof != null && proof.Active ? proof.Target : 0,
            proofSecondsLeft = proof != null && proof.Active ? Mathf.CeilToInt(proof.Remaining) : 0,
            minutes = Mathf.Round((Time.time - matchStart) / 6f) / 10f,
            age = eco.currentAge, food = eco.food, wood = eco.wood, gold = eco.gold,
            population = eco.currentPopulation, maxPopulation = eco.maxPopulation,
            workers = CountWorkers(), idleWorkers = idle, army = Army().Count, waveSize = difficulty.waveSize,
            armyHpPercent = maxHp > 0 ? 100 * hp / maxHp : 100,
            seenEnemies = seenList.ToArray(), ownArmy = ownList.ToArray(), seenEnemyBuildings = buildingList.ToArray(),
            secondsSinceScout = lastScoutAt >= 0f ? Mathf.RoundToInt(Time.time - lastScoutAt) : -1,
            weather = WeatherManager.Instance != null ? WeatherManager.Instance.currentWeather.ToString() : "",
            currentPosture = posture?.name ?? "", currentInvest = investGoal?.key ?? "", currentFocus = focusUnit?.ToString() ?? "",
            investFoodLeft = investGoal == null ? 0 : Mathf.Max(0, investGoal.cost.food - eco.food),
            investWoodLeft = investGoal == null ? 0 : Mathf.Max(0, investGoal.cost.wood - eco.wood),
            investGoldLeft = investGoal == null ? 0 : Mathf.Max(0, investGoal.cost.gold - eco.gold), attacksSoFar = AttackCount,
            workerTarget = WorkerBase(eco), secondsSinceWave = AttackCount > 0 ? Mathf.RoundToInt(Time.time - lastWave) : -1,
            // T4.2: the T2.2 phase and latest alerts the host derives from this team's own fog-limited view.
            phase = ProactiveAlertService.Instance?.SignalsFor(Team).phase ?? "",
            events = ProactiveAlertService.Instance?.RecentEvents(Team, 4) ?? new string[0]
        };
    }

    /// <summary>One line for the match-end screen: "Bot stratejisi: Rush → Tech; 3 saldırı".</summary>
    public string Summary
    {
        get
        {
            int skip = Mathf.Max(0, PostureHistory.Count - 6);
            var chain = string.Join(" → ", PostureHistory.GetRange(skip, PostureHistory.Count - skip).ConvertAll(n => UiText.Translate(GameData.GetBotPosture(n)?.label ?? n)));
            string line = UiText.Format("bot.summary",(skip>0?"… → ":"")+(chain.Length>0?chain:"-"),AttackCount);
            return difficulty != null && difficulty.llmStrategist ? line+"\n"+UiText.Format("bot.llm.summary",LlmDirectives,LlmFallbacks) : line;
        }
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

        var visibleNow = new HashSet<string>();
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || string.IsNullOrEmpty(b.teamId) || b.teamId == Team || !VisibilityService.IsBuildingVisible(Team, b)) continue;
            seenBuildings[b.buildingId] = (b.buildingType, b.transform.position, Time.time);
            visibleNow.Add(b.buildingId);
        }
        stale.Clear();
        foreach (var kv in seenBuildings)
            if (!visibleNow.Contains(kv.Key) && VisibilityService.IsEnemyVisible(Team, kv.Value.pos)) stale.Add(kv.Key);
        foreach (var id in stale) seenBuildings.Remove(id);
        return threat;
    }

    // Counter-composition: train what beats the most-seen enemy type; if its production building is missing, build it.
    private void TrainMilitary(TownCenter tc, bool underThreat)
    {
        if (!underThreat && difficulty.tacticSeconds > 0 && Adepts().Count == 0 && Army().Count >= Mathf.Max(1, difficulty.waveSize / 2))
        {
            if (Count(BuildingType.Observatory) == 0 && !AnySiteUnderConstruction()) TryBuild(BuildingType.Observatory, tc);
            if (OwnBuilding<Observatory>() != null)
            {
                // Reserve the normal first support-unit cost instead of spending each small deposit on another counter unit.
                TryTrain(UnitType.NumericAdept, 1);
                return;
            }
        }
        if (focusUnit is UnitType focus && difficulty.llmStrategist && !llmFailing && TryTrain(focus, 2)) return;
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

    // AR-Q16: seen enemy units, plus one expected unit per seen enemy production building (a Stable means Cavalry can
    // come), so counters start before that army is seen; actual sightings outweigh the building prior.
    private UnitType? MostSeenEnemy()
    {
        var counts = new Dictionary<UnitType, int>();
        foreach (var e in seenEnemies.Values)
            if (e.type != UnitType.Worker) counts[e.type] = counts.TryGetValue(e.type, out int c) ? c + 1 : 1;
        foreach (var b in seenBuildings.Values)
            foreach (UnitType u in System.Enum.GetValues(typeof(UnitType)))
                if (u != UnitType.Worker && u != UnitType.Scout && GameData.GetUnit(u).trainedAt == b.type.ToString())
                    counts[u] = counts.TryGetValue(u, out int c) ? c + 1 : 1;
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
        // Split by the posture's gatherShare, not by the lowest stockpile: food is spent on workers first, so "lowest"
        // sent every worker to food and the bot never had wood to build.
        var types = new[] { ResourceType.Food, ResourceType.Wood, ResourceType.Gold };
        var gatherers = new int[types.Length];
        var busy = new List<WorkerUnit>[] { new List<WorkerUnit>(), new List<WorkerUnit>(), new List<WorkerUnit>() };
        var idle = new List<WorkerUnit>();
        foreach (var w in FindObjectsByType<WorkerUnit>())
        {
            if (w == null || w.teamId != Team || w.IsDead || w.IsGarrisoned || w.isConstructing) continue;
            if (w.state == UnitState.Idle) idle.Add(w);
            else if ((w.state == UnitState.Gathering || w.state == UnitState.Carrying) && System.Array.IndexOf(types, w.TargetResource != null ? w.TargetResource.resourceType : w.carriedResourceType) is int k && k >= 0) { gatherers[k]++; busy[k].Add(w); }
        }
        // AR-Q11: idle-only assignment never moved a gatherer, so wood/gold piled up while food (spent on every unit and
        // Age II) sat near zero. A stockpile covering the largest single cost of its resource that is buyable at this age
        // is "full" and drops out of the split; one gatherer per tick moves from the most over-staffed resource. No band
        // below the cap: with one (cap/2) the LLM sat at 100 of 150 wood all match with no wood gatherer (AR-Q18 live).
        int[] stock = { eco.food, eco.wood, eco.gold };
        float openShare = 0;
        for (int i = 0; i < types.Length; i++)
        {
            int cap = LargestCost(types[i], eco.currentAge);
            stockFull[i] = stock[i] >= cap;
            if (!stockFull[i]) openShare += posture.gatherShare[i];
        }
        bool Open(int i) => openShare <= 0 || !stockFull[i];
        int Pick()
        {
            int pick = -1;
            for (int i = 0; i < types.Length; i++)
                if (Open(i) && (pick < 0 || gatherers[i] * posture.gatherShare[pick] < gatherers[pick] * posture.gatherShare[i])) pick = i;
            return pick;
        }
        int total = gatherers[0] + gatherers[1] + gatherers[2] + idle.Count, from = -1;
        float worst = 1f;
        for (int i = 0; i < types.Length; i++)
        {
            float excess = gatherers[i] - (Open(i) ? total * posture.gatherShare[i] / (openShare > 0 ? openShare : 100f) : 0f);
            if (excess >= worst && busy[i].Count > 0) { worst = excess; from = i; }
        }
        if (from >= 0 && Pick() != from) { idle.Add(busy[from][0]); gatherers[from]--; }
        foreach (var w in idle)
        {
            int pick = Pick();
            ResourceNode node = types[pick] == ResourceType.Food ? OwnFarm(w.transform.position) : null;
            node ??= NearestNode(Team, tc.transform.position, types[pick]);
            if (node == null && Explore(w, false)) continue;
            if (node == null) node = NearestNode(Team, tc.transform.position, null);
            if (node != null && net.ExecuteHostGatherValidation(Team, w.unitId, node.name) && System.Array.IndexOf(types, node.resourceType) is int k && k >= 0) gatherers[k]++;
        }
    }

    private readonly bool[] stockFull = new bool[3];
    private static readonly Dictionary<(ResourceType, int), int> largestCost = new Dictionary<(ResourceType, int), int>();

    /// <summary>Largest single cost in this resource of what is buyable at `age` (units/buildings by minAge, this age's
    /// technologies, the next age) — AR-Q16b: whole-game maxima (Age III gold 400) kept gold/wood gatherers too long.</summary>
    private static int LargestCost(ResourceType type, int age)
    {
        if (largestCost.TryGetValue((type, age), out int max)) return max;
        int Of(ResourceCost c) => type == ResourceType.Food ? c.food : type == ResourceType.Wood ? c.wood : c.gold;
        foreach (UnitType u in System.Enum.GetValues(typeof(UnitType)))
            if (GameData.GetUnit(u).minAge <= age) max = Mathf.Max(max, Of(GameData.GetUnit(u).cost));
        foreach (BuildingType b in System.Enum.GetValues(typeof(BuildingType)))
            if (GameData.GetBuilding(b).minAge <= age) max = Mathf.Max(max, Of(GameData.GetBuilding(b).cost));
        foreach (var t in GameData.Technologies)
            if (t.IsAge ? t.age == age + 1 : t.age <= age) max = Mathf.Max(max, Of(t.cost));
        return largestCost[(type, age)] = max;
    }

    // A finished own farm with a free slot, nearest first; farms are not in the fog registry (they are buildings the team owns).
    private ResourceNode OwnFarm(Vector3 from)
    {
        ResourceNode best = null; float bestD = float.MaxValue;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is Farm f && f.teamId == Team && !f.IsDestroyed && !f.IsUnderConstruction && f.Field != null && !f.Field.IsFull)
            {
                float d = Vector3.Distance(from, f.transform.position);
                if (d < bestD) { bestD = d; best = f.Field; }
            }
        return best;
    }

    private static ResourceNode NearestNode(string team, Vector3 from, ResourceType? type)
    {
        ResourceNode best = null;
        float bestD = float.MaxValue;
        foreach (var n in FogOfWarManager.RegisteredResources)
        {
            if (n == null || !VisibilityService.IsPositionExplored(team, n.transform.position)
                || n.IsDepleted || (type.HasValue && n.resourceType != type.Value)) continue;
            float d = Vector3.Distance(from, n.transform.position);
            if (d < bestD) { bestD = d; best = n; }
        }
        return best;
    }

    private bool Explore(Unit unit, bool objective)
    {
        var grid = GridManager.Instance; var fog = FogOfWarManager.Instance;
        if (grid == null || fog == null) return false;
        RectInt bounds = objective && grid.Context != null ? MapEconomyGenerator.ObeliskSearchBounds(grid.Context)
            : new RectInt(0, 0, grid.gridSizeX, grid.gridSizeY);
        Node goal = null; float best = float.MaxValue;
        // ponytail: scan only on an idle scout/worker decision; frontier caching follows measured large-map cost.
        for (int pass = 0; pass < 2 && goal == null; pass++)
            foreach (var node in grid.Grid)
            {
                // E11: static terrain only; isWalkable also marks buildings, which would leak hidden enemy footprints.
                if (node.terrainType == TerrainType.Water || (pass == 0 && !bounds.Contains(new Vector2Int(node.gridX, node.gridY)))
                    || fog.GetTileState(Team, node.gridX, node.gridY) != FogState.Unexplored) continue;
                float distance = (node.worldPosition - unit.transform.position).sqrMagnitude;
                if (distance < best) { best = distance; goal = node; }
            }
        if (goal == null || string.IsNullOrEmpty(unit.unitId) || NetworkedActionRequest.Instance == null || !NetworkedActionRequest.Instance.ExecuteHostMoveValidation(Team, unit.unitId, goal.worldPosition)) return false;
        RecordScout(); return true;
    }

    private bool TryTrain(UnitType unit, int count) =>
        TryPlan($"Train {count} {unit}", new ActionData { actionType = "TRAIN_UNIT", unitType = unit.ToString(), count = count })
        || (count > 1 && TryPlan($"Train 1 {unit}", new ActionData { actionType = "TRAIN_UNIT", unitType = unit.ToString(), count = 1 }));

    private bool TryBuild(BuildingType type, TownCenter tc, int minRadius = 1)
    {
        Node node = GridManager.Instance != null ? GridManager.Instance.NodeFromWorldPoint(tc.transform.position) : null;
        if (node == null) return false;
        var origin = new Vector2Int(node.gridX, node.gridY);
        foreach (var tile in BuildingPlacementManager.ValidTilesAround(type, Team, origin, BuildSearchRadius, minRadius))
            return TryPlan($"Build {type}", new ActionData { actionType = "BUILD", buildingType = type.ToString(), targetTile = tile });
        return false;
    }

    private void TryAttackWave(TownCenter tc, List<string> army, int minSize)
    {
        var gm = GridManager.Instance;
        if (gm == null) return;
        Vector2Int target = VisibleEnemyTile() ?? EnemyBase(tc, gm);
        if (minSize > 1) army.RemoveAll(retreated.Contains);
        if (army.Count < minSize) return;
        foreach (var id in Adepts()) if (!proofUnits.Contains(id)) army.Add(id);
        if (TryPlan("Attack wave", new ActionData { actionType = "MOVE_GROUP", unitIds = army, targetTile = target }))
        {
            nextWave = Time.time + difficulty.waveCooldownSeconds;
            lastWave = Time.time;
            AttackCount++;
        }
    }

    private List<string> Adepts()
    {
        var ids = new List<string>();
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && !u.IsGarrisoned && u.teamId == Team && u.unitType == UnitType.NumericAdept) ids.Add(u.unitId);
        return ids;
    }

    private List<string> Army()
    {
        var army = new List<string>();
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && !u.IsGarrisoned && u.teamId == Team && u.unitType != UnitType.Worker && u.unitType != UnitType.NumericAdept && u.unitType != UnitType.Scout)
                army.Add(u.unitId);
        return army;
    }

    // Fog-fair target: the nearest enemy unit this team can currently see.
    private Vector2Int? VisibleEnemyTile()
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

    private static float BaseRadius() =>
        GameData.GetBuilding(BuildingType.TownCenter).visionRadius * 2f * (GridManager.Instance != null ? GridManager.Instance.nodeRadius : 0.5f);

    // Early scout: one worker walks to the mirrored base once; when it arrives idle, AssignIdleWorkers sends it back to work.
    private void SendScout(TownCenter tc)
    {
        if (scouted || difficulty.scoutSeconds <= 0f || Time.time - matchStart < difficulty.scoutSeconds || GridManager.Instance == null) return;
        WorkerUnit scout = null;
        foreach (var w in FindObjectsByType<WorkerUnit>())
            if (w != null && w.teamId == Team && !w.IsDead && !w.IsGarrisoned && !w.isConstructing && (scout == null || w.state == UnitState.Idle)) scout = w;
        if (scout == null) return;
        scouted = TryPlan("Scout", new ActionData { actionType = "MOVE_GROUP", unitIds = new List<string> { scout.unitId }, targetTile = EnemyBase(tc, GridManager.Instance) });
        if (scouted) { RecordScout(); Debug.Log($"[SoloBot] scout {scout.unitId} sent"); }
    }

    // AR-Q17: a second worker joins a non-House site so production buildings come up sooner (HELP_BUILD).
    private void HelpBuild()
    {
        var net = NetworkedActionRequest.Instance;
        if (net == null) return;
        Building site = null;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == Team && !b.IsDestroyed && b.IsUnderConstruction && b.buildingType != BuildingType.House) { site = b; break; }
        if (site == null) return;
        int builders = 0;
        WorkerUnit helper = null;
        foreach (var w in FindObjectsByType<WorkerUnit>())
        {
            if (w == null || w.teamId != Team || w.IsDead || w.IsGarrisoned) continue;
            if (w.isConstructing) builders++;
            else if (helper == null && (w.state == UnitState.Gathering || w.state == UnitState.Idle)) helper = w;
        }
        if (builders == 1 && helper != null) net.ExecuteHostHelpBuildValidation(Team, helper.unitId, site.buildingId);
    }

    // AR-Q17: with Adepts and little Number Essence, one worker harvests a known (explored) Obelisk (HARVEST_OBELISK).
    private void HarvestEssence(TeamEconomyData eco)
    {
        var net = NetworkedActionRequest.Instance;
        if (net == null || Adepts().Count == 0 || eco.numberEssence >= GameData.GetOperation("DERIVATIVE").essenceCost) return;
        ArithmeticObelisk known = null;
        foreach (var o in FogOfWarManager.RegisteredObelisks)
            if (o != null && VisibilityService.IsPositionExplored(Team, o.transform.position)) { known = o; break; }
        if (known == null) return;
        WorkerUnit pick = null;
        foreach (var w in FindObjectsByType<WorkerUnit>())
        {
            if (w == null || w.teamId != Team || w.IsDead || w.IsGarrisoned || w.isConstructing) continue;
            if (w.carriedResourceType == ResourceType.NumberEssence && (w.state == UnitState.Gathering || w.state == UnitState.Carrying)) return;
            if (pick == null && w.state == UnitState.Gathering) pick = w;
        }
        if (pick != null) net.ExecuteHostHarvestObeliskValidation(Team, pick.unitId, known.name);
    }

    // AR-Q15: a Scout unit revisits the enemy base every rescoutSeconds while home is safe; one is trained when none
    // is alive (after the Age I worker target, so food goes to the economy first).
    private void Rescout(TownCenter tc, int threatCount)
    {
        if (difficulty.rescoutSeconds <= 0f || threatCount > 0 || Time.time < nextRescout || GridManager.Instance == null) return;
        Unit scout = null;
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && !u.IsGarrisoned && u.teamId == Team && u.unitType == UnitType.Scout) { scout = u; break; }
        if (scout == null)
        {
            // A Scout in training is not on the field yet; wait before checking again so a second is not queued.
            if (ScoutAffordable(economyFirst, CountWorkers(), difficulty.workerTarget) && TryTrain(UnitType.Scout, 1)) { nextRescout = Time.time + 30f; ScoutsTrained++; }
            return;
        }
        if (!TryPlan("Rescout", new ActionData { actionType = "MOVE_GROUP", unitIds = new List<string> { scout.unitId }, targetTile = EnemyBase(tc, GridManager.Instance) })) return;
        nextRescout = Time.time + difficulty.rescoutSeconds;
        RecordScout();
    }

    // The worker goal grows with population (WorkerBase), so economyFirst stays true most of a Hard match; the Age I
    // worker target is enough economy to spare 60 food for the one Scout.
    public static bool ScoutAffordable(bool economyFirst, int workers, int workerTarget) => !economyFirst || workers >= workerTarget;

    /// <summary>The enemy Town Center this team last saw, else the mirrored start guess.</summary>
    private Vector2Int EnemyBase(TownCenter tc, GridManager gm)
    {
        float best = -1f; Vector3 pos = default;
        foreach (var kv in seenBuildings)
            if (kv.Value.type == BuildingType.TownCenter && kv.Value.seenAt > best) { best = kv.Value.seenAt; pos = kv.Value.pos; }
        Node n = best >= 0f ? gm.NodeFromWorldPoint(pos) : null;
        return n != null ? new Vector2Int(n.gridX, n.gridY) : Mirror(tc, gm);
    }

    private void RecordScout()
    {
        ScoutOrders++;
        lastScoutAt = Time.time;
        if (FirstScoutSeconds < 0) FirstScoutSeconds = Time.time - matchStart;
    }

    // ── Tactical layer (tacticSeconds) ───────────────────────────────────

    private void Tactics()
    {
        var net = NetworkedActionRequest.Instance;
        TownCenter tc = OwnBuilding<TownCenter>();
        if (net == null || tc == null) return;
        Vector3 home = tc.transform.position;
        float baseRadius = BaseRadius();

        visibleEnemies.Clear();
        int raiders = 0, defenders = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned) continue;
            bool nearBase = u.unitType != UnitType.Worker && Vector3.Distance(u.transform.position, home) <= baseRadius;
            if (u.teamId == Team) { if (nearBase) defenders++; continue; }
            if (!VisibilityService.IsEnemyVisible(Team, u.transform.position)) continue;
            visibleEnemies.Add(u);
            if (nearBase) raiders++;
        }

        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned || u.teamId != Team || u.unitType == UnitType.Worker || u.unitType == UnitType.NumericAdept || proofUnits.Contains(u.unitId)) continue;
            if (u.currentHealth < u.maxHealth * difficulty.retreatHealth)
            {
                // No healing in the game: a fallen-back unit stays home as a guard and is left out of later waves.
                if (retreated.Add(u.unitId)) net.ExecuteHostMoveValidation(Team, u.unitId, home);
                continue;
            }
            if (u.unitType == UnitType.Siege) { TargetBuilding(net, u, 6f); continue; }
            Unit best = BestTarget(u);
            // A wave arrives by plain move and idle aggro only sees units: with no unit to fight, hit the nearest building.
            if (best == null) { if (u.attackTarget == null || u.attackTarget.IsDead) TargetBuilding(net, u, 10f); continue; }
            if (best != u.attackTarget && (u.attackTarget == null || u.attackTarget.IsDead || Score(u, best) + 20f < Score(u, u.attackTarget)))
                net.ExecuteHostAttackUnitValidation(Team, u.unitId, best.unitId);
        }

        Shelter(net, tc, raiders > defenders);
        SetRallyPoints(net, tc, baseRadius);
        CastOperation();
    }

    // Focus fire: counter targets first, then the lowest HP, so nearby units converge on the same enemy.
    private Unit BestTarget(Unit u)
    {
        Unit best = null;
        float bestScore = float.MaxValue;
        foreach (var e in visibleEnemies)
        {
            if (Vector3.Distance(u.transform.position, e.transform.position) > u.attackRange + 3f) continue;
            float s = Score(u, e);
            if (s < bestScore) { bestScore = s; best = e; }
        }
        return best;
    }

    private static float Score(Unit u, Unit e) =>
        e.currentHealth + (GameData.Counters(u.unitType, e.unitType.ToString()) ? 0f : 1000f) + (e.unitType == UnitType.Worker ? 2000f : 0f);

    private void TargetBuilding(NetworkedActionRequest net, Unit siege, float reach)
    {
        if (siege.attackTargetBuilding != null && !siege.attackTargetBuilding.IsDestroyed) return;
        Building best = null;
        float bestD = siege.attackRange + reach;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || b.teamId == Team || string.IsNullOrEmpty(b.teamId) || !VisibilityService.IsBuildingVisible(Team, b)) continue;
            float d = Vector3.Distance(siege.transform.position, b.transform.position);
            if (d < bestD) { bestD = d; best = b; }
        }
        if (best != null) net.ExecuteHostAttackBuildingValidation(Team, siege.unitId, best.buildingId);
    }

    // Raid with more attackers than defenders near the base: nearby workers shelter in the Town Center; out again when it clears.
    private void Shelter(NetworkedActionRequest net, TownCenter tc, bool raided)
    {
        if (raided == sheltering) return;
        sheltering = raided;
        if (!raided)
        {
            net.ExecuteHostUnloadValidation(Team, tc.buildingId);
            Debug.Log("[SoloBot] raid over, workers unload");
            return;
        }
        float radius = BaseRadius();
        foreach (var w in FindObjectsByType<WorkerUnit>())
            if (w != null && w.teamId == Team && !w.IsDead && !w.IsGarrisoned && Vector3.Distance(w.transform.position, tc.transform.position) <= radius
                && !net.ExecuteHostGarrisonValidation(Team, w.unitId, tc.buildingId)) break;
        Debug.Log("[SoloBot] raid, workers shelter in the Town Center");
    }

    // Toplanma: new units gather in front of the base, toward the map centre.
    private void SetRallyPoints(NetworkedActionRequest net, TownCenter tc, float baseRadius)
    {
        var gm = GridManager.Instance;
        Node centre = gm != null ? gm.GetNode(gm.gridSizeX / 2, gm.gridSizeY / 2) : null;
        if (centre == null) return;
        Vector3 dir = centre.worldPosition - tc.transform.position;
        dir.y = 0f;
        Vector3 rally = tc.transform.position + (dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward) * baseRadius * 0.5f;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == Team && !b.IsDestroyed && !b.IsUnderConstruction && !b.HasRallyPoint && b.ProducedUnit is UnitType p && p != UnitType.Worker)
                net.ExecuteHostSetRallyValidation(Team, b.buildingId, rally);
    }

    // Adept rules: DIVIDE/SUBTRACT a revealed high-Value enemy, MEASURE an unrevealed one, MULTIPLY/ADD the strongest own
    // fighter in combat. One cast per tactical tick; the validator picks an in-range, ready Adept and checks essence and fog.
    private void CastOperation()
    {
        if (proofUnits.Count > 0 || visibleEnemies.Count == 0) return;
        var adepts = new List<Unit>();
        var allies = new List<Unit>();
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned || u.teamId != Team || u.unitType == UnitType.Worker) continue;
            if (u.unitType == UnitType.NumericAdept) adepts.Add(u);
            else if (u.attackTarget != null) allies.Add(u);
        }
        var eco = PlayerEconomy.Instance?.GetEconomy(Team);
        if (adepts.Count == 0 || eco == null) return;
        int age = eco.currentAge;

        // AR-Q17: the Age III operations (area effects) before the single-target ones; the validator checks age/essence.
        if (CastBest("DERIVATIVE", visibleEnemies, e => e.isValueRevealed && e.unitValue >= 5, 0, adepts, age)) return;
        if (CastBest("DIVIDE", visibleEnemies, e => e.isValueRevealed && e.unitValue >= 4, 2, adepts, age)) return;
        if (CastBest("SUBTRACT", visibleEnemies, e => e.isValueRevealed && e.unitValue >= 2, 3, adepts, age)) return;
        if (CastBest("MEASURE", visibleEnemies, e => !e.isValueRevealed, 0, adepts, age)) return;
        if (CastBest("POWER", allies, a => a.unitValue >= 2 && a.unitValue <= 3, 0, adepts, age)) return;
        if (CastBest("MULTIPLY", allies, a => a.unitValue <= 5, 2, adepts, age)) return;
        CastBest("ADD", allies, a => a.unitValue < 10, 3, adepts, age);
    }

    // AR-Q7: only an operation this age allows, on the highest-Value wanted target an Adept already reaches; a far or
    // locked choice is a certain rejection that also hid a reachable target. Hidden Values are never compared (fog).
    private bool CastBest(string op, List<Unit> pool, System.Func<Unit, bool> wanted, int n, List<Unit> adepts, int age)
    {
        var target = CastTarget(GameData.GetOperation(op), pool, wanted, adepts, Team, age);
        return target != null && Cast(op, target, n);
    }

    public static Unit CastTarget(GameData.OperationDef def, IEnumerable<Unit> pool, System.Func<Unit, bool> wanted, List<Unit> adepts, string team, int age)
    {
        if (def == null || def.age > age) return null;
        Unit best = null;
        foreach (var t in pool)
        {
            if (t == null || t.IsDead || t.unitType == UnitType.Worker || !wanted(t)) continue;
            bool knownValue = t.teamId == team || t.isValueRevealed;
            if (best != null && (!knownValue || t.unitValue <= best.unitValue)) continue;
            foreach (var a in adepts)
                if (a != null && a.teamId == team && Vector3.Distance(a.transform.position, t.transform.position) <= def.range
                    && OperationService.CasterBlock(a, def) == null) { best = t; break; }
        }
        return best;
    }

    private bool Cast(string op, Unit target, int n)
    {
        OperationAttempts++;
        bool ok = TryPlan($"{op} {target.unitId}", new ActionData { actionType = "CAST_OPERATION", operationType = op, targetUnitId = target.unitId, operationValue = n });
        if (ok) OperationSuccesses++;
        return ok;
    }

    // The validator gates the plan quietly first; only a valid plan is registered and executed through the shared host path.
    private bool TryPlan(string summary, ActionData action)
    {
        var plan = new ActionPlanData { summary = summary, confidence = 1f, plan_id = $"bot-{++planCounter}" };
        plan.actions.Add(action);
        if (!KeepsReserve(action)) return false;
        if (!GameActionValidator.ValidatePlan(plan.actions, null, Team).AllValid) return false;
        return AiCommanderPanel.ExecutePlanOnHost(plan, Team, out _);
    }

    private T OwnBuilding<T>() where T : Building
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is T t && t.teamId == Team && !t.IsDestroyed && !t.IsUnderConstruction) return t;
        return null;
    }

    private int Count(BuildingType type)
    {
        int n = 0;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == Team && !b.IsDestroyed && b.buildingType == type) n++;
        return n;
    }

    private bool AnySiteUnderConstruction(BuildingType? type = null)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && b.teamId == Team && !b.IsDestroyed && b.IsUnderConstruction && (type == null || b.buildingType == type)) return true;
        return false;
    }

    // AR-Q14: workerTarget is the worker count at the starting population cap; the goal keeps that share of the current
    // cap (Houses, ages), so the economy grows with the army instead of stopping at a fixed count.
    private int WorkerBase(TeamEconomyData eco) => WorkerBase(difficulty.workerTarget, eco);

    private static int WorkerBase(int workerTarget, TeamEconomyData eco)
    {
        int startCap = 0;
        foreach (var t in GameData.Technologies) if (t.IsAge && t.age == 1) startCap = t.populationCap;
        return startCap > 0 ? Mathf.RoundToInt(workerTarget * eco.maxPopulation / (float)startCap) : workerTarget;
    }

    private int CountWorkers()
    {
        int n = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && u.teamId == Team && u.unitType == UnitType.Worker) n++;
        return n;
    }
}
