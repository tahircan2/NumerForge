using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AtomicPlanChecks
{
    [Serializable] private class SchemaLimit { public SchemaProperties properties = new SchemaProperties(); }
    [Serializable] private class SchemaProperties { public SchemaActions actions = new SchemaActions(); }
    [Serializable] private class SchemaActions { public int maxItems = 0; }

    public static void BeginNaturalOutcomeCheck()
    {
        if (!Application.isPlaying || Environment.GetEnvironmentVariable("AI_BUDGET_USD") != "0"
            || FogOfWarManager.RegisteredUnits.Count != 0 || FogOfWarManager.RegisteredBuildings.Count != 0
            || !(bool)typeof(EditorUtility).GetProperty("audioMasterMute", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null))
            throw new InvalidOperationException("Use muted Play in an empty fixture, budget zero.");
        var net = RTSNetworkManager.Instance;
        if (net != null) { net.isHost = true; net.lobbyState = NetworkLobbyState.InGame; net.enabled = false; }
        if (AiServiceHost.Instance != null) AiServiceHost.Instance.enabled = false;
        if (UnityLiveStateBridge.Instance != null) UnityLiveStateBridge.Instance.enabled = false;
        if (GameVictoryManager.Instance != null) GameVictoryManager.Instance.enabled = false;
        var panel = new GameObject("NaturalOutcomePanel").AddComponent<AiCommanderPanel>(); panel.enabled = false;
        var chat = new GameObject("NaturalOutcomeChat", typeof(RectTransform)).GetComponent<RectTransform>();
        chat.SetParent(panel.transform);
        typeof(AiCommanderPanel).GetField("chatContent", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(panel, chat);
        new GameObject("NaturalOutcomeListener").AddComponent<AudioListener>();
        var run = (System.Collections.IEnumerator)typeof(AiCommanderPanel).GetMethod("WatchUntil", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(panel, new object[] { Guid.NewGuid().ToString("N"), 0,
                new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 }, "Player1", panel.gameObject.scene });
        System.IO.Directory.CreateDirectory("evaluation/ai_economy/CP15-05");
        System.IO.File.Delete("evaluation/ai_economy/CP15-05/natural-outcome.json");
        System.IO.File.WriteAllText("evaluation/ai_economy/CP15-05/natural-start.txt", Time.unscaledTime.ToString(System.Globalization.CultureInfo.InvariantCulture));
        panel.StartCoroutine(ObserveNaturalOutcome(run, panel, chat, Time.unscaledTime));
    }

    private static System.Collections.IEnumerator ObserveNaturalOutcome(System.Collections.IEnumerator run, AiCommanderPanel panel, RectTransform chat, float start)
    {
        yield return run;
        float elapsed = Time.unscaledTime - start;
        float timeout = (float)typeof(AiCommanderPanel).GetField("OutcomeTimeoutSeconds", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        Check(elapsed >= timeout && chat.childCount == 1 && panel.HasUnread && !panel.IsOpen, "Natural outcome timeout reports once without reopening.");
        string text = chat.GetChild(0).GetComponent<TMPro.TMP_Text>().text;
        Check(text.Contains("doğrulanamadı") || text.Contains("could not be confirmed"), "Missing evidence is unknown, never success or failure.");
        System.IO.File.WriteAllText("evaluation/ai_economy/CP15-05/natural-outcome.json",
            "{\"passed\":true,\"clockModified\":false,\"elapsedUnscaledSeconds\":" + elapsed.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ",\"singleUnknownNotification\":true,\"panelReopened\":false}");
    }

    public static void BeginNaturalApproachCheck()
    {
        if (!Application.isPlaying || Environment.GetEnvironmentVariable("AI_BUDGET_USD") != "0"
            || FogOfWarManager.RegisteredUnits.Count != 0 || FogOfWarManager.RegisteredBuildings.Count != 0
            || !(bool)typeof(EditorUtility).GetProperty("audioMasterMute", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null))
            throw new InvalidOperationException("Use muted Play in an empty fixture, budget zero.");
        if (AiServiceHost.Instance != null) AiServiceHost.Instance.enabled = false;
        if (UnityLiveStateBridge.Instance != null) UnityLiveStateBridge.Instance.enabled = false;
        if (GameVictoryManager.Instance != null) GameVictoryManager.Instance.enabled = false;
        var eco = PlayerEconomy.Instance; eco.enabled = false;
        eco.player1Economy = TeamEconomyData.CreateStarting(); eco.player1Economy.currentAge = 3; eco.player1Economy.numberEssence = 10000;
        if (RTSNetworkManager.Instance != null) { RTSNetworkManager.Instance.isHost = true; RTSNetworkManager.Instance.enabled = false; }
        var gm = CreateBuilderGrid(); gm.enabled = false;
        typeof(GridManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, gm);
        var fog = new GameObject("NaturalFog").AddComponent<FogOfWarManager>(); fog.enabled = false;
        typeof(FogOfWarManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, fog);
        var cells = new FogState[40, 40];
        for (int x = 0; x < 40; x++) for (int y = 0; y < 40; y++) cells[x, y] = FogState.Visible;
        foreach (string name in new[] { "player1Fog", "player2Fog" })
            typeof(FogOfWarManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, cells);
        new GameObject("NaturalListener").AddComponent<AudioListener>();
        Unit Make(string name, UnitType kind, string team)
        {
            var u = new GameObject(name).AddComponent<Unit>(); u.unitId = name; u.unitType = kind; u.teamId = team;
            u.currentHealth = u.maxHealth = 100; u.unitValue = 5; u.enabled = false; return u;
        }
        var caster = Make("NaturalCaster", UnitType.NumericAdept, "Player1");
        var target = Make("NaturalTarget", UnitType.Spearman, "Player2");
        var def = GameData.GetOperation("SUBTRACT"); target.transform.position = Vector3.right * (def.range + 2);
        var run = (System.Collections.IEnumerator)typeof(OperationService).GetMethod("ApproachAndCast", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { caster, def.name, target, def.paramMin, caster.OrderRevision });
        System.IO.Directory.CreateDirectory("evaluation/ai_security/CP15-04");
        System.IO.File.Delete("evaluation/ai_security/CP15-04/natural-completion.json");
        System.IO.File.Delete("evaluation/ai_security/CP15-04/natural-timeout.json");
        System.IO.File.WriteAllText("evaluation/ai_security/CP15-04/natural-start.txt", Time.time.ToString(System.Globalization.CultureInfo.InvariantCulture));
        caster.StartCoroutine(ObserveNaturalCompletion(run, Time.time));
    }

    private static System.Collections.IEnumerator ObserveNaturalCompletion(System.Collections.IEnumerator run, float start)
    {
        yield return run;
        float elapsed = Time.time - start;
        float timeout = (float)typeof(OperationService).GetField("ApproachTimeout", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        Check(elapsed >= timeout, "Natural approach must actually finish at its own deadline.");
        System.IO.File.WriteAllText("evaluation/ai_security/CP15-04/natural-completion.json",
            "{\"completed\":true,\"elapsedGameSeconds\":" + elapsed.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
    }

    public static string CompleteNaturalApproachCheck()
    {
        float start = float.Parse(System.IO.File.ReadAllText("evaluation/ai_security/CP15-04/natural-start.txt"), System.Globalization.CultureInfo.InvariantCulture);
        var caster = GameObject.Find("NaturalCaster").GetComponent<Unit>(); var target = GameObject.Find("NaturalTarget").GetComponent<Unit>();
        float elapsed = Time.time - start;
        Check(System.IO.File.Exists("evaluation/ai_security/CP15-04/natural-completion.json"), "Real approach completion callback required.");
        float timeout = (float)typeof(OperationService).GetField("ApproachTimeout", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        Check(elapsed >= timeout && caster.state == UnitState.Idle && target.unitValue == 5
            && PlayerEconomy.Instance.player1Economy.numberEssence == 10000, "Natural approach deadline stops without charge or effect.");
        string json = "{\"passed\":true,\"elapsedGameSeconds\":" + elapsed.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ",\"clockModified\":false,\"casterMovementDisabled\":true,\"uncharged\":true,\"targetUnchanged\":true}";
        System.IO.File.WriteAllText("evaluation/ai_security/CP15-04/natural-timeout.json", json); return json;
    }

    private static void CheckEightActionMixedPlan(TeamEconomyData eco, Building producer)
    {
        int limit = JsonUtility.FromJson<SchemaLimit>(System.IO.File.ReadAllText("ai/agent/schemas/action_plan.schema.json")).properties.actions.maxItems;
        var academy = (Academy)Building.Create(BuildingType.Academy, "Player1", Vector3.left * 6);
        FogOfWarManager.RegisterBuilding(academy);
        var target = Unit.Create(UnitType.Spearman, "Player1", Vector3.zero);
        var caster = Unit.Create(UnitType.NumericAdept, "Player1", Vector3.zero);
        var movers = new List<Unit>();
        for (int i = 0; i < 3; i++) movers.Add(Unit.Create(UnitType.Spearman, "Player1", Vector3.zero));
        foreach (var unit in movers.Concat(new[] { target, caster }))
        { unit.unitId = Guid.NewGuid().ToString("N"); FogOfWarManager.RegisterUnit(unit); }
        var add = GameData.GetOperation("ADD"); var multiply = GameData.GetOperation("MULTIPLY");
        var tech = GameData.FindTechnology("Wheelbarrow");
        eco.numberEssence = 10000;
        int essence = eco.numberEssence;
        int cost = OperationService.EffectiveCost(caster, add) + OperationService.EffectiveCost(caster, multiply);
        int before = target.unitValue;
        var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
        {
            new ActionData { actionType = "BUILD", buildingType = "House", targetTile = new Vector2Int(8, 30) },
            new ActionData { actionType = "MOVE_GROUP", unitIds = new List<string>{movers[0].unitId}, targetTile = new Vector2Int(27, 27) },
            new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 },
            new ActionData { actionType = "RESEARCH", technologyId = tech.key },
            new ActionData { actionType = "CAST_OPERATION", operationType = add.name, operationValue = add.paramMin, targetUnitId = target.unitId },
            new ActionData { actionType = "CAST_OPERATION", operationType = multiply.name, operationValue = multiply.paramMin, targetUnitId = target.unitId },
            new ActionData { actionType = "MOVE_GROUP", unitIds = new List<string>{movers[1].unitId}, targetTile = new Vector2Int(26, 27) },
            new ActionData { actionType = "MOVE_GROUP", unitIds = new List<string>{movers[2].unitId}, targetTile = new Vector2Int(25, 27) }
        } };
        Check(plan.actions.Count == limit, "Mixed fixture covers canonical schema action limit.");
        Check(AiCommanderPanel.ExecutePlanOnHost(plan, "Player1", out var reason, out var report), "Full mixed plan executes: " + reason);
        Check(report.Split('|').Length == limit, "Mixed plan reports every action.");
        Check(producer.QueueCount == 1 && academy.IsResearchQueued(tech.key), "Mixed training and research are queued.");
        Check(eco.numberEssence == essence - cost && target.unitValue == OperationService.ValueAfter(multiply,
            OperationService.ValueAfter(add, before, add.paramMin), multiply.paramMin), "Mixed operations use host cumulative cost and values.");
        Check(AiRequestRouter.HostConstructionReceipts("Player1").Any(r => r.planId == plan.plan_id), "Mixed build has its own receipt.");
    }

    private static void CheckDepletedResourceMemory()
    {
        var field = typeof(FogOfWarManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var old = field.GetValue(null);
        var go = new GameObject("ResourceMemoryFog");
        var source = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var hudObject = new GameObject("ResourceMemoryHUD");
        source.AddComponent<Rigidbody>();
        var stockLabel = new GameObject("LiveStock", typeof(TMPro.TextMeshPro));
        stockLabel.transform.SetParent(source.transform);
        try
        {
            var fog = go.AddComponent<FogOfWarManager>(); field.SetValue(null, fog);
            int w = GridManager.Instance.gridSizeX, h = GridManager.Instance.gridSizeY;
            var grid = new FogState[w, h];
            for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) grid[x, y] = FogState.Explored;
            typeof(FogOfWarManager).GetField("sizeX", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, w);
            typeof(FogOfWarManager).GetField("sizeY", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, h);
            typeof(FogOfWarManager).GetField("player1Fog", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, grid);
            typeof(FogOfWarManager).GetField("player2Fog", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, new FogState[w, h]);
            var node = source.AddComponent<ResourceNode>(); node.amountRemaining = node.maxAmount = 1;
            fog.LastSeenStock("Player1")[node] = 1; FogOfWarManager.RegisterResource(node);
            node.Gather(1);
            var ghosts = (Dictionary<ResourceNode, GameObject>)typeof(FogOfWarManager).GetField("resourceGhosts",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fog);
            Check(node.IsDepleted && !source.activeSelf && fog.KnownStock("Player1", node) == 1 && ghosts.Count == 1,
                $"Hidden depletion memory: depleted={node.IsDepleted}, active={source.activeSelf}, stock={fog.KnownStock("Player1", node)}, ghosts={ghosts.Count}, tile={fog.GetTileStateAtWorldPos("Player1", source.transform.position)}");
            var ghost = ghosts[node];
            var hud = hudObject.AddComponent<AoEHUDManager>();
            var label = new GameObject("RememberedStock", typeof(RectTransform)).AddComponent<TMPro.TextMeshProUGUI>();
            label.transform.SetParent(hudObject.transform);
            hud.combatStatsText = label;
            var show = typeof(AoEHUDManager).GetMethod("ShowResourceNode", BindingFlags.Instance | BindingFlags.NonPublic);
            show.Invoke(hud, new object[] { node, false });
            Check(label.text == UiText.Format("resource.lastseen", 1), "Selected hidden resource shows remembered stock, not depleted state");
            Check(ghost.activeInHierarchy && ghost.GetComponentsInChildren<Renderer>().Length > 0
                && ghost.GetComponentsInChildren<MonoBehaviour>().Length == 0 && ghost.GetComponentsInChildren<Collider>().Length == 0
                && ghost.GetComponentsInChildren<Rigidbody>().Length == 0,
                "Resource memory is render-only, never a gameplay node or collider");
            var tile = GridManager.Instance.NodeFromWorldPoint(source.transform.position);
            grid[tile.gridX, tile.gridY] = FogState.Visible;
            typeof(FogOfWarManager).GetMethod("UpdateResourceGhosts", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fog, null);
            Check(ghosts.Count == 0 && ghost == null && fog.KnownStock("Player1", node) == 0,
                "Revisiting the depleted site removes the remembered model and exposes zero stock");
            show.Invoke(hud, new object[] { node, false });
            Check(label.text == "", "Visible depleted resource clears the remembered selection"); // HUD-POLISH-H6: empty card has no filler
        }
        finally { UnityEngine.Object.DestroyImmediate(hudObject); UnityEngine.Object.DestroyImmediate(source); UnityEngine.Object.DestroyImmediate(go); field.SetValue(null, old); }
    }

    private static void CheckThrowingEconomyObserver(Building producer, TeamEconomyData eco)
    {
        int food = eco.food, wood = eco.wood, gold = eco.gold, pop = eco.currentPopulation;
        int calls = 0, laterCalls = 0;
        Action fault = () => { if (++calls == 2) throw new InvalidOperationException("CP15 injected economy observer fault"); };
        Action later = () => laterCalls++;
        var economy = PlayerEconomy.Instance;
        economy.OnResourcesChanged += fault; economy.OnResourcesChanged += later;
        try
        {
            var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
            { new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 2 } } };
            bool ok = false; string error = "";
            try { ok = AiCommanderPanel.ExecutePlanOnHost(plan, "Player1", out error); }
            catch (Exception e) { error = e.Message; }
            Check(ok && producer.QueueCount == 2 && laterCalls == 2,
                $"Observer fault must not interrupt commit: ok={ok}, queue={producer.QueueCount}, later={laterCalls}, error={error}");
            var worker = GameData.GetUnit(UnitType.Worker);
            Check(eco.food == food - 2 * worker.cost.food && eco.wood == wood - 2 * worker.cost.wood
                && eco.gold == gold - 2 * worker.cost.gold && eco.currentPopulation == pop + 2 * worker.populationCost,
                "Observer failure preserves the exact cost and population for both queued units");
        }
        finally
        {
            economy.OnResourcesChanged -= fault; economy.OnResourcesChanged -= later;
            while (producer.QueueCount > 0) producer.CancelLastQueuedUnit();
            eco.food = food; eco.wood = wood; eco.gold = gold; eco.currentPopulation = pop;
        }
    }

    // T3.1: a plan the resources cannot cover runs no step, with a clear reason, whether the shortfall shows at validation
    // or only after an earlier step ran (here an economy observer drains food after the first spend); enough runs all.
    private static void CheckAllOrNothingExecution(Building producer, TeamEconomyData eco)
    {
        int food = eco.food, wood = eco.wood, gold = eco.gold, pop = eco.currentPopulation, queue = producer.QueueCount;
        var cost = GameData.GetUnit(UnitType.Worker).cost;
        ActionPlanData TwoWorkers() => new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
            { new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 }, new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 } } };
        bool drained = false;
        Action drain = () => { if (!drained) { drained = true; eco.food = 0; } };
        var economy = PlayerEconomy.Instance;
        try
        {
            eco.food = cost.food;
            Check(!AiCommanderPanel.ExecutePlanOnHost(TwoWorkers(), "Player1", out string reason, out string report)
                && reason.Contains(GameActionValidator.RejectionReason.InsufficientResources) && producer.QueueCount == queue
                && eco.food == cost.food && eco.currentPopulation == pop, $"Short at validation: no step runs, reason given ({reason}; {report}).");

            eco.food = 10 * cost.food;
            economy.OnResourcesChanged += drain;
            bool ok = AiCommanderPanel.ExecutePlanOnHost(TwoWorkers(), "Player1", out reason, out report);
            economy.OnResourcesChanged -= drain;
            Check(drained && !ok && producer.QueueCount == queue && eco.currentPopulation == pop && eco.food == cost.food
                && eco.wood == wood && eco.gold == gold && reason.Contains("nothing executed") && report.StartsWith("-|X:"),
                $"Short after the first step: it is undone with its refund ({reason}; {report}; queue {producer.QueueCount}).");

            eco.food = 10 * cost.food;
            Check(AiCommanderPanel.ExecutePlanOnHost(TwoWorkers(), "Player1", out reason, out report) && report == "Q|Q"
                && producer.QueueCount == queue + 2, $"Enough resources: every step runs ({reason}; {report}).");
            Debug.Log("[AtomicPlanChecks] PASS: all-or-nothing execution (short at validation, short mid-plan rolled back, enough runs all).");
        }
        finally
        {
            economy.OnResourcesChanged -= drain;
            while (producer.QueueCount > queue) producer.CancelLastQueuedUnit();
            eco.food = food; eco.wood = wood; eco.gold = gold; eco.currentPopulation = pop;
        }
    }

    // Paket E: a plan that was valid when proposed is refused whole when the state moved before approval.
    // ExecutePlanOnHost is what AiRequestRouter.DecidePlan runs on Approve; it revalidates against the live state.
    private static void CheckStaleApproval(Building producer, TeamEconomyData eco)
    {
        int food = eco.food, wood = eco.wood, gold = eco.gold, pop = eco.currentPopulation, queue = producer.QueueCount;
        var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
            { new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 2 } } };
        try
        {
            Check(GameActionValidator.ValidatePlan(plan.actions, null, "Player1").AllValid, "Fixture: the plan is valid when proposed.");
            eco.food = 0;  // the player spent the food while the plan waited
            Check(!AiCommanderPanel.ExecutePlanOnHost(plan, "Player1", out var reason) && !string.IsNullOrEmpty(reason),
                "A plan whose resources were spent before approval is refused with a reason.");
            Check(producer.QueueCount == queue && eco.food == 0 && eco.wood == wood && eco.gold == gold && eco.currentPopulation == pop,
                "The refused stale plan changes nothing.");
            eco.food = food;
            eco.currentPopulation = eco.maxPopulation;  // the population filled up meanwhile
            Check(!AiCommanderPanel.ExecutePlanOnHost(plan, "Player1", out _) && producer.QueueCount == queue && eco.food == food,
                "A plan that no longer fits the population cap is refused whole.");
        }
        finally { eco.food = food; eco.wood = wood; eco.gold = gold; eco.currentPopulation = pop; }
    }

    // T3.2: a waiting plan goes stale by age, by an adviser phase change, or when its target is gone or out of sight.
    private static void CheckPlanAging(Building producer)
    {
        float limit = GameData.Constants.advisor.planStaleSeconds;
        Check(limit > 0f, "game_constants advisor.planStaleSeconds is loaded.");
        var enemy = new GameObject("aging-enemy").AddComponent<Unit>();
        enemy.unitId = "aging-enemy"; enemy.teamId = "Player2"; enemy.unitType = UnitType.Spearman;
        enemy.currentHealth = enemy.maxHealth = 100;
        var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), hostMadeAt = 10f, hostPhase = "EXPAND",
            actions = new List<ActionData> { new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 } } };
        string Reason(float now, string phase) => AiRequestRouter.StaleReason(plan, "Player1", now, phase);
        bool IsStale(string r) => r != null && r.StartsWith("[" + GameActionValidator.RejectionReason.StalePlan + ":");
        try
        {
            Check(Reason(10f + limit, "EXPAND") == null, "A plan within the age limit in the same phase is fresh.");
            Check(IsStale(Reason(10f + limit + 1f, "EXPAND")), "A plan older than planStaleSeconds is STALE_PLAN.");
            string phase = Reason(20f, "UNDER_ATTACK");
            Check(IsStale(phase) && phase.Contains("EXPAND") && phase.Contains("UNDER_ATTACK"), $"A phase change makes the waiting plan stale ({phase}).");
            Check(Reason(20f, null) == null, "No adviser phase known: age alone decides.");
            Check(Reason(20f, "EARLY_ECONOMY") == null, "EXPAND back to EARLY_ECONOMY (a worker died) keeps the plan.");
            plan.hostPhase = "EARLY_ECONOMY";
            Check(Reason(20f, "EXPAND") == null, "The worker-count move EARLY_ECONOMY -> EXPAND keeps the plan.");
            Check(IsStale(Reason(20f, "UNDER_ATTACK")), "EARLY_ECONOMY -> UNDER_ATTACK still stales the plan.");
            plan.hostPhase = "EXPAND";
            Check(!string.IsNullOrEmpty(UiText.Reason(phase)), "The stale reason reads for the player.");
            plan.actions.Add(new ActionData { actionType = "CAST_OPERATION", operationType = "ADD", targetUnitId = enemy.unitId });
            Check(IsStale(Reason(20f, "EXPAND")) && Reason(20f, "EXPAND").Contains("out of sight"), "An enemy target out of sight is stale.");
            enemy.currentHealth = 0;
            Check(Reason(20f, "EXPAND")?.Contains("is gone") == true, "A dead target is stale.");
            plan.actions[1].targetUnitId = "aging-missing";
            Check(Reason(20f, "EXPAND")?.Contains("is gone") == true, "A vanished target is stale.");
            CheckStalePhaseApproval(producer);
            Debug.Log("[AtomicPlanChecks] PASS: plan aging (age, phase change, target gone or hidden, Approve path).");
        }
        finally { UnityEngine.Object.DestroyImmediate(enemy.gameObject); }
    }

    // K1u through the real Approve path: the plan waits, the phase changes, Approve refuses it whole and consumes it.
    private static void CheckStalePhaseApproval(Building producer)
    {
        var instance = typeof(ProactiveAlertService).GetProperty("Instance", BindingFlags.Static | BindingFlags.Public);
        var previousAlerts = instance.GetValue(null);
        bool cheats = DebugCheatManager.CheatsAvailable;
        var alerts = new GameObject("aging-alerts").AddComponent<ProactiveAlertService>();
        var eco = PlayerEconomy.Instance.GetEconomy("Player1");
        int food = eco.food, pop = eco.currentPopulation, queue = producer.QueueCount;
        var net = RTSNetworkManager.Instance;
        bool host = net != null && net.isHost;
        var lobby = net != null ? net.lobbyState : default;
        try
        {
            if (net != null) { net.isHost = true; net.lobbyState = NetworkLobbyState.InGame; }
            instance.SetValue(null, alerts); // Awake does not run in Edit Mode
            DebugCheatManager.CheatsAvailable = true;
            alerts.SignalsFor("Player1").phase = "EXPAND";
            ActionPlanData Waiting()
            {
                var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
                    { new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 } } };
                AiRequestRouter.RememberDebugPlan("Player1", plan);
                return plan;
            }
            var stale = Waiting();
            alerts.SignalsFor("Player1").phase = "UNDER_ATTACK";
            Check(!AiRequestRouter.DecidePlan("Player1", stale.plan_id, true, out string reason, out _)
                && reason.Contains(GameActionValidator.RejectionReason.StalePlan) && eco.food == food,
                $"Approve after a phase change is refused as STALE_PLAN and changes nothing ({reason}).");
            Check(!AiRequestRouter.DecidePlan("Player1", stale.plan_id, true, out _, out _), "The stale plan is consumed.");
            var fresh = Waiting();
            Check(AiRequestRouter.DecidePlan("Player1", fresh.plan_id, true, out reason, out _) && eco.food < food,
                $"A plan approved in the phase it was made in runs ({reason}).");
            alerts.SignalsFor("Player1").phase = "EARLY_ECONOMY";
            var workers = Waiting();
            int foodBefore = eco.food;
            alerts.SignalsFor("Player1").phase = "EXPAND";
            Check(AiRequestRouter.DecidePlan("Player1", workers.plan_id, true, out reason, out _) && eco.food < foodBefore,
                $"A worker plan approved after EARLY_ECONOMY -> EXPAND runs ({reason}).");
        }
        finally
        {
            DebugCheatManager.CheatsAvailable = cheats;
            if (net != null) { net.isHost = host; net.lobbyState = lobby; }
            instance.SetValue(null, previousAlerts);
            UnityEngine.Object.DestroyImmediate(alerts.gameObject);
            AiRequestRouter.ForgetTeam("Player1");
            while (producer.QueueCount > queue) producer.CancelLastQueuedUnit();
            eco.food = food; eco.currentPopulation = pop;
        }
    }

    // T3.3: a GOAL names only a macro; the host compiles it from operations.json and picks units, target and tile.
    private static void CheckGoalMacros(Building tc)
    {
        var fogInstance = typeof(FogOfWarManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var previousFog = fogInstance.GetValue(null);
        var fog = new GameObject("GoalFog").AddComponent<FogOfWarManager>();
        var visible = new FogState[40, 40];
        for (int x = 0; x < 40; x++) for (int y = 0; y < 40; y++) visible[x, y] = FogState.Visible;
        foreach (var f in new[] { "player1Fog", "player2Fog" })
            typeof(FogOfWarManager).GetField(f, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, visible);
        typeof(FogOfWarManager).GetField("sizeX", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, 40);
        typeof(FogOfWarManager).GetField("sizeY", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, 40);
        var temp = new List<GameObject> { fog.gameObject };
        Unit Own(string id, UnitType type, Vector3 at)
        {
            var u = type == UnitType.Worker ? new GameObject(id).AddComponent<WorkerUnit>() : new GameObject(id).AddComponent<Unit>();
            u.unitId = id; u.teamId = "Player1"; u.unitType = type; u.currentHealth = u.maxHealth = 100;
            u.transform.position = at; temp.Add(u.gameObject); FogOfWarManager.RegisterUnit(u);
            return u;
        }
        Building Enemy(BuildingType type, Vector3 at)
        {
            var b = Building.Create(type, "Player2", at, "goal-" + type);
            b.currentHealth = b.maxHealth = GameData.GetBuilding(type).hp;
            temp.Add(b.gameObject); FogOfWarManager.RegisterBuilding(b);
            return b;
        }
        List<ActionData> Goal(string name) => GoalMacros.Expand(new List<ActionData>
            { new ActionData { actionType = "GOAL", goal = name, reason = "r" } }, "Player1");
        var grid = GridManager.Instance;
        Vector2Int TileOf(Building b) => CoordinateUtility.WorldToGrid(b.transform.position, 40, 40, grid.nodeRadius * 2f);
        try
        {
            fogInstance.SetValue(null, fog);
            foreach (var name in new[] { "RAID_ECONOMY", "ATTACK_BASE", "EXPAND" })
                Check(GameData.GetMacro(name) != null, $"operations.json defines macro {name}.");
            Check(GameData.GetOperation("RAID_ECONOMY") == null, "Macros are not castable operations.");

            var spears = new[] { Own("goal-s1", UnitType.Spearman, new Vector3(2, 0, 2)), Own("goal-s2", UnitType.Spearman, new Vector3(3, 0, 2)) };
            Own("goal-w", UnitType.Worker, new Vector3(1, 0, 1));
            var none = Goal("ATTACK_BASE");
            var refused = GameActionValidator.ValidatePlan(none, null, "Player1");
            Check(none.Count == 1 && none[0].actionType == "GOAL" && !refused.AllValid
                && refused.Results[0].RejectionCode == GameActionValidator.RejectionReason.TargetNotFound,
                $"No known enemy Town Center: the GOAL stays and is refused ({refused.Results[0].Message}).");

            var enemyTc = Enemy(BuildingType.TownCenter, new Vector3(12, 0, 12));
            var attack = Goal("ATTACK_BASE");
            Check(attack.Count == 1 && attack[0].actionType == "MOVE_GROUP" && attack[0].targetTile == TileOf(enemyTc)
                && attack[0].unitIds.Count == 2 && !attack[0].unitIds.Contains("goal-w"),
                $"ATTACK_BASE sends the soldiers, not the worker, at the host-chosen enemy TC tile ({attack[0].actionType}).");
            var attackCheck = GameActionValidator.ValidatePlan(attack, null, "Player1");
            Check(attackCheck.AllValid, $"The compiled attack passes the validator ({attackCheck.Results[0].Message}).");

            var camp = Enemy(BuildingType.GatheringCamp, new Vector3(-12, 0, 12));
            var raid = Goal("RAID_ECONOMY");
            Check(raid.Count == 1 && raid[0].actionType == "MOVE_GROUP" && raid[0].targetTile == TileOf(camp),
                "RAID_ECONOMY targets the known enemy Gathering Camp, not the Town Center.");
            void Fill(FogState s) { for (int x = 0; x < 40; x++) for (int y = 0; y < 40; y++) visible[x, y] = s; }
            Fill(FogState.Explored);
            var hidden = Goal("RAID_ECONOMY");
            Check(hidden[0].actionType == "GOAL", "Enemy buildings neither visible nor remembered are not targets.");
            Fill(FogState.Visible);

            var wood = GameObject.CreatePrimitive(PrimitiveType.Cube); temp.Add(wood);
            wood.transform.position = new Vector3(-14, 0, -14);
            var node = wood.AddComponent<ResourceNode>(); node.resourceType = ResourceType.Wood; node.amountRemaining = node.maxAmount = 100;
            var expand = Goal("EXPAND");
            Check(expand.Count == 2 && expand[0].actionType == "BUILD" && expand[0].buildingType == "GatheringCamp"
                && expand[0].targetTile != ActionData.NoTile && expand[1].actionType == "TRAIN_UNIT" && expand[1].unitType == "Worker"
                && Vector3.Distance(CoordinateUtility.GridToWorld(expand[0].targetTile, 40, 40), wood.transform.position) < 6f,
                $"EXPAND builds a camp beside the unserved wood and trains workers ({expand.Count}).");
            var expandCheck = GameActionValidator.ValidatePlan(expand, null, "Player1");
            Check(expandCheck.AllValid, $"The compiled expansion passes the validator ({expandCheck.Results[0].Message}; {expandCheck.Results[expandCheck.Results.Count - 1].Message}).");

            var goalPlan = new List<ActionData> { new ActionData { actionType = "GOAL", goal = "EXPAND" } };
            var rows = GoalMacros.ReportRows(goalPlan, true);
            Check(rows.Count == expand.Count && rows[0].step.actionType == "BUILD" && rows[1].step.actionType == "TRAIN_UNIT"
                && rows.TrueForAll(r => r.goal == goalPlan[0]) && AiCommanderPanel.ParseReport("Q|Q", rows.Count) != null
                && GoalMacros.ReportRows(goalPlan, false).Count == 1,
                $"The panel reads a 1-GOAL plan's 2-entry host report as BUILD/TRAIN rows under the GOAL ({rows.Count}).");

            // K1u: the gateway's validation endpoint compiles the same GOAL the model sent.
            var validate = typeof(UnityLiveStateBridge).GetMethod("ValidatePlanJson", BindingFlags.Static | BindingFlags.NonPublic);
            string verdict = (string)validate.Invoke(null, new object[] { "{\"actions\":[{\"action_type\":\"GOAL\",\"goal\":\"ATTACK_BASE\",\"reason\":\"r\"}]}", "Player1" });
            Check(verdict.Contains("\"all_valid\":true") && verdict.Contains("MOVE_GROUP"), $"/validate_plan compiles and accepts a GOAL ({verdict}).");
            Debug.Log("[AtomicPlanChecks] PASS: goal macros (host-compiled RAID_ECONOMY, ATTACK_BASE, EXPAND; no model tiles).");
        }
        finally
        {
            foreach (var go in temp)
            {
                if (go == null) continue;
                var u = go.GetComponent<Unit>(); if (u != null) FogOfWarManager.UnregisterUnit(u);
                var b = go.GetComponent<Building>(); if (b != null) FogOfWarManager.UnregisterBuilding(b);
                UnityEngine.Object.DestroyImmediate(go);
            }
            fogInstance.SetValue(null, previousFog);
        }
    }

    private static void CheckClientPlanAuthority(Building producer, TeamEconomyData economy)
    {
        var manager = RTSNetworkManager.Instance;
        if (manager == null) manager = new GameObject("ClientAuthorityFixture").AddComponent<RTSNetworkManager>();
        bool original = manager.isHost;
        int food = economy.food, queue = producer.QueueCount;
        var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
        { new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 } } };
        try
        {
            manager.isHost = false;
            bool accepted = AiCommanderPanel.ExecutePlanOnHost(plan, "Player1", out string reason);
            Check(!accepted && reason.Contains(GameActionValidator.RejectionReason.NotAuthorized),
                $"Client execution boundary must reject before validation: accepted={accepted}, reason={reason}");
            Check(economy.food == food && producer.QueueCount == queue, "Client plan cannot alter resources or queue.");
            manager.isHost = true;
            Check(GameActionValidator.TryRegisterPlanExecution(plan.plan_id, manager.roomName, "Player1"),
                "Client refusal must not consume replay identity.");
        }
        finally { manager.isHost = original; }
    }

    [MenuItem("Tools/CSE377/Checks/Atomic Plan Legality")]
    public static void Run()
    {
        if (Application.isPlaying || FogOfWarManager.RegisteredUnits.Count != 0 || FogOfWarManager.RegisteredBuildings.Count != 0)
            throw new InvalidOperationException("Run outside Play Mode with no generated world.");
        var previous = SceneManager.GetActiveScene();
        var existingEconomy = UnityEngine.Object.FindAnyObjectByType<PlayerEconomy>();
        var previousP1 = existingEconomy != null ? existingEconomy.player1Economy : null;
        var previousP2 = existingEconomy != null ? existingEconomy.player2Economy : null;
        var gridInstance = typeof(GridManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var previousGrid = gridInstance.GetValue(null);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            gridInstance.SetValue(null, CreateBuilderGrid());
            var economy = PlayerEconomy.Instance;
            economy.player1Economy = TeamEconomyData.CreateStarting();
            economy.player2Economy = TeamEconomyData.CreateStarting();
            var eco = economy.GetEconomy("Player1");
            eco.food = eco.wood = eco.gold = eco.numberEssence = 10000;
            eco.currentAge = 3;
            eco.maxPopulation = 60;
            var net = new GameObject("AtomicPlanExecutor").AddComponent<NetworkedActionRequest>();
            var tc = Building.Create(BuildingType.TownCenter, "Player1", Vector3.zero, "atomic-tc");
            tc.currentHealth = tc.maxHealth = GameData.GetBuilding(tc.buildingType).hp; // Awake is not run in Edit Mode.
            FogOfWarManager.RegisterBuilding(tc);
            CheckClientPlanAuthority(tc, eco);
            CheckThrowingEconomyObserver(tc, eco);
            CheckStaleApproval(tc, eco);
            CheckPlanAging(tc);
            CheckGoalMacros(tc);
            CheckAllOrNothingExecution(tc, eco);
            var target = new GameObject("duplicate-worker-name").AddComponent<Unit>();
            target.unitId = "atomic-target"; target.teamId = "Player1"; target.unitType = UnitType.Spearman;
            target.currentHealth = target.maxHealth = 100; target.unitValue = 5; target.garrisonedIn = tc.buildingId;
            var caster = new GameObject("atomic-caster").AddComponent<Unit>();
            caster.unitId = "atomic-caster"; caster.teamId = "Player1"; caster.unitType = UnitType.NumericAdept;
            caster.currentHealth = caster.maxHealth = 100;
            var def = GameData.GetOperation("ADD");
            var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
            {
                new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 },
                new ActionData { actionType = "CAST_OPERATION", operationType = "ADD", operationValue = def.paramMin, targetUnitId = target.unitId }
            } };
            int food = eco.food, wood = eco.wood, gold = eco.gold, essence = eco.numberEssence, pop = eco.currentPopulation;
            var validation = GameActionValidator.ValidatePlan(plan.actions, null, "Player1");
            Check(validation.Results[0].IsValid && !validation.AllValid && !validation.Results[1].IsValid,
                $"Valid train plus garrison cast must fail preflight: {validation.Results[0].Message}; {validation.Results[1].Message}");
            Check(!AiCommanderPanel.ExecutePlanOnHost(plan, "Player1", out _), "Mixed plan must be refused.");
            Check(tc.QueueCount == 0 && eco.food == food && eco.wood == wood && eco.gold == gold
                && eco.numberEssence == essence && eco.currentPopulation == pop && target.unitValue == 5, "Rejected plan must not partially mutate.");
            Check(OperationService.TargetBlock(caster, def, target, def.paramMin) != null, "Manual target rule must also reject garrison.");
            var garrisonMove = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
            {
                new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 },
                new ActionData { actionType = "MOVE_GROUP", unitIds = new List<string> { target.unitId }, targetTile = Vector2Int.zero }
            } };
            var garrisonValidation = GameActionValidator.ValidatePlan(garrisonMove.actions, null, "Player1");
            Check(!garrisonValidation.AllValid && garrisonValidation.Results[1].RejectionCode == GameActionValidator.RejectionReason.StalePlan,
                $"Mixed train/move must reject a garrisoned mover, got valid={garrisonValidation.AllValid}, reason={garrisonValidation.Results[1].Message}");
            Check(!AiCommanderPanel.ExecutePlanOnHost(garrisonMove, "Player1", out _) && tc.QueueCount == 0
                && eco.food == food && eco.wood == wood && eco.gold == gold, "Garrison move must reject the entire plan before training.");
            target.teamId = "Player2";
            Check(GameActionValidator.ValidatePlan(garrisonMove.actions, null, "Player1").Results[1].RejectionCode
                == GameActionValidator.RejectionReason.NotAuthorized, "Foreign move must not disclose garrison status.");
            target.currentHealth = 0;
            Check(GameActionValidator.ValidatePlan(garrisonMove.actions, null, "Player1").Results[1].RejectionCode
                == GameActionValidator.RejectionReason.NotAuthorized, "Foreign move must not disclose dead status.");
            target.teamId = "Player1"; target.currentHealth = target.maxHealth;
            target.garrisonedIn = null;
            Check(OperationService.TargetBlock(caster, def, target, def.paramMin) == null, "Available friendly target must pass common rule.");
            caster.garrisonedIn = tc.buildingId;
            Check(OperationService.NearestAdept("Player1", target.transform.position, "ADD") == null
                && !GameActionValidator.ValidatePlan(plan.actions, null, "Player1").AllValid, "Garrison caster cannot be selected by either path.");
            caster.garrisonedIn = null;
            var move = new ActionData { actionType = "MOVE_GROUP", unitIds = new List<string> { target.name }, targetTile = Vector2Int.zero };
            Check(!GameActionValidator.ValidatePlan(new List<ActionData> { move }, null, "Player1").AllValid, "GameObject alias must not pass exact-ID execution contract.");
            Check(!GameActionValidator.ValidatePlan(new List<ActionData> { null }, null, "Player1").AllValid, "Null action fails closed.");

            CheckBuilderReservations(eco, tc);
            CheckLegalActions(eco);
            CheckOperationApproach(caster, target, eco, tc);
            CheckDepletedResourceMemory();
            CheckTrainingTargets(tc, eco);
            CheckTrainingReceipts(tc);

            // Force the old queue+IsTraining tie: one full/stalled TC and one training TC with one free slot.
            var free = Building.Create(BuildingType.TownCenter, "Player1", Vector3.right * 20, "atomic-free");
            free.currentHealth = free.maxHealth = GameData.GetBuilding(free.buildingType).hp;
            FogOfWarManager.RegisterBuilding(free);
            tc.name = "A-Full"; free.name = "Z-Free";
            int limit = GameData.Constants.productionQueueLimit;
            for (int i = 0; i < limit; i++) Check(tc.TrainUnit(UnitType.Worker), "Fill fixture queue.");
            for (int i = 0; i < limit - 1; i++) Check(free.TrainUnit(UnitType.Worker), "Fill second fixture queue.");
            typeof(Building).GetField("isTraining", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(tc, false);
            Check(net.FindBestProductionBuilding("Player1", BuildingType.TownCenter) == free, "Full producer cannot win tie over usable producer.");
            Check(net.ExecuteHostTrainValidation("Player1", BuildingType.TownCenter) && free.QueueCount == limit, "Reserved free capacity must execute.");
            Debug.Log("[AtomicPlanChecks] PASS: mixed-plan zero mutation, shared operation rules, exact IDs, null action, full-producer tie.");
        }
        finally
        {
            if (existingEconomy != null) { existingEconomy.player1Economy = previousP1; existingEconomy.player2Economy = previousP2; }
            foreach (var unit in new List<Unit>(FogOfWarManager.RegisteredUnits))
                if (unit != null && unit.gameObject.scene == scene) FogOfWarManager.UnregisterUnit(unit);
            foreach (var building in new List<Building>(FogOfWarManager.RegisteredBuildings))
                if (building != null && building.gameObject.scene == scene)
                {
                    FogOfWarManager.UnregisterBuilding(building);
                    UnityEngine.Object.DestroyImmediate(building.gameObject);
                }
            SceneManager.SetActiveScene(previous);
            try { EditorSceneManager.CloseScene(scene, true); }
            finally { gridInstance.SetValue(null, previousGrid); }
        }
    }

    public static void RunConstructionReceipts()
    {
        if (!Application.isPlaying || FogOfWarManager.RegisteredUnits.Count != 0 || FogOfWarManager.RegisteredBuildings.Count != 0)
            throw new InvalidOperationException("Run in Play Mode before generating a match world.");
        var previous = SceneManager.GetActiveScene();
        var scene = SceneManager.CreateScene("ConstructionReceiptFixture");
        SceneManager.SetActiveScene(scene);
        var gridInstance = typeof(GridManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var routerInstance = typeof(AiRequestRouter).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var oldGrid = gridInstance.GetValue(null);
        var oldRouter = routerInstance.GetValue(null);
        var economy = PlayerEconomy.Instance;
        var oldEconomy = economy.player1Economy;
        try
        {
            new GameObject("FixtureCamera").AddComponent<Camera>().enabled = false;
            new GameObject("FixtureLight").AddComponent<Light>().type = LightType.Directional;
            gridInstance.SetValue(null, CreateBuilderGrid());
            routerInstance.SetValue(null, new GameObject("ConstructionRouter").AddComponent<AiRequestRouter>());
            economy.player1Economy = TeamEconomyData.CreateStarting();
            var eco = economy.player1Economy;
            eco.food = eco.wood = eco.gold = 10000; eco.currentAge = 3; eco.maxPopulation = 60;
            var net = new GameObject("ConstructionExecutor").AddComponent<NetworkedActionRequest>();
            var tc = Building.Create(BuildingType.TownCenter, "Player1", Vector3.zero);
            FogOfWarManager.RegisterBuilding(tc);
            WorkerUnit Worker(string id)
            {
                var w = (WorkerUnit)Unit.Create(UnitType.Worker, "Player1", Vector3.zero);
                w.unitId = id;
                FogOfWarManager.RegisterUnit(w);
                return w;
            }
            var builder = Worker("receipt-builder");
            var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
                { new ActionData { actionType = "BUILD", buildingType = "House", targetTile = new Vector2Int(6, 6) } } };
            Check(AiCommanderPanel.ExecutePlanOnHost(plan, "Player1", out var reason), "Full BUILD plan starts: " + reason);
            var receipt = AiRequestRouter.HostConstructionReceipts("Player1")[0];
            var target = typeof(WorkerUnit).GetField("constructionTarget", BindingFlags.Instance | BindingFlags.NonPublic);
            var site = (Building)target.GetValue(builder);
            Check(site != null && site.constructionReceipt == receipt && receipt.planId == plan.plan_id
                && receipt.actionIndex == 0 && receipt.siteId == site.buildingId && AiRequestRouter.HostConstructionReceipts("Player2").Length == 0,
                "Host plan binds its own site and team.");
            Building.Create(BuildingType.House, "Player1", Vector3.right * 12);
            Check(receipt.State == AiRequestRouter.ConstructionState.Started, "Unrelated completed House cannot finish this site.");
            var helper = Worker("receipt-helper");
            Check(helper.CommandHelpBuild(site), "Helper joins existing site.");
            float oldSpeed = GameData.DevProductionSpeed;
            try
            {
                site.ConstructionProgress = 0.25f;
                GameData.DevProductionSpeed = 5f;
                helper.transform.position = site.transform.position + Vector3.right * (Building.FootprintBounds(site.buildingType, Vector3.zero).extents.x + 0.5f);
                typeof(WorkerUnit).GetMethod("UpdateConstruction", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(helper, null);
                Check(site.IsUnderConstruction && site.ConstructionProgress > 0.25f && site.ConstructionProgress < 0.5f,
                    "A production-speed change mid-build changes the rate, not the work already done.");
            }
            finally { GameData.DevProductionSpeed = oldSpeed; }
            builder.CancelConstruction();
            Check(receipt.State == AiRequestRouter.ConstructionState.Started && site.ConstructionWorkers == 1, "One worker leaving does not cancel the helper's construction.");
            site.currentHealth = site.maxHealth - 7;
            typeof(WorkerUnit).GetMethod("CompleteBuilding", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(helper, null);
            Building completed = null;
            foreach (var b in UnityEngine.Object.FindObjectsByType<Building>()) if (b.buildingId == receipt.BuildingId) completed = b;
            Check(receipt.State == AiRequestRouter.ConstructionState.Completed && completed != null && completed != site
                && completed.constructionReceipt == receipt && completed.currentHealth == completed.maxHealth - 7,
                "Actual site conversion preserves receipt and damage and identifies the finished building.");
            completed.TakeDamage(completed.maxHealth);
            Check(receipt.State == AiRequestRouter.ConstructionState.Completed, "Later building destruction cannot undo completed construction.");
            Vector3 Position(int x) => CoordinateUtility.GridToWorld(new Vector2Int(x, 6), 40, 40);
            int wood = eco.wood;
            Check(builder.CommandBuildBuilding(BuildingType.House, Position(12), Guid.NewGuid().ToString("N"), 1), "Cancellation fixture starts.");
            var cancelled = ((Building)target.GetValue(builder)).constructionReceipt;
            builder.CancelConstruction();
            builder.CancelConstruction();
            Check(cancelled.State == AiRequestRouter.ConstructionState.Cancelled && eco.wood == wood, "Last worker leaving cancels and refunds exactly once.");
            Check(builder.CommandBuildBuilding(BuildingType.House, Position(18), Guid.NewGuid().ToString("N"), 2), "Destruction fixture starts.");
            var destroyedSite = (Building)target.GetValue(builder);
            var destroyed = destroyedSite.constructionReceipt;
            destroyedSite.TakeDamage(destroyedSite.maxHealth);
            int afterLoss = eco.wood;
            builder.CancelConstruction();
            Check(destroyed.State == AiRequestRouter.ConstructionState.Destroyed && eco.wood == afterLoss,
                "Site destruction is not a cancellation/refund and cannot change terminal state.");
            wood = eco.wood;
            Check(builder.CommandBuildBuilding(BuildingType.House, Position(24), Guid.NewGuid().ToString("N"), 3), "Garrison replacement fixture starts.");
            var shelteredSite = (Building)target.GetValue(builder);
            var sheltered = shelteredSite.constructionReceipt;
            Check(((TownCenter)tc).CommandGarrison(builder) && !builder.isConstructing
                && sheltered.State == AiRequestRouter.ConstructionState.Cancelled && eco.wood == wood,
                "Real garrison command releases the last builder and refunds its own site once.");
            builder.Stop();
            Check(eco.wood == wood, "Stop after garrison request cannot repeat the refund.");
            Check(builder.CommandBuildBuilding(BuildingType.House, Position(30), Guid.NewGuid().ToString("N"), 4), "Helper death fixture starts.");
            var survivingSite = (Building)target.GetValue(builder);
            var surviving = survivingSite.constructionReceipt;
            Check(helper.CommandHelpBuild(survivingSite), "Helper joins before its loss.");
            helper.TakeDamage(helper.maxHealth);
            Check(helper.IsDead && survivingSite.ConstructionWorkers == 1 && builder.isConstructing
                && surviving.State == AiRequestRouter.ConstructionState.Started, "Helper death preserves the remaining builder and site identity.");
            builder.PlayerMoveCommand(Vector3.zero);
            Check(surviving.State == AiRequestRouter.ConstructionState.Cancelled && eco.wood == wood,
                "Replacement movement releases the final worker and refunds exactly once.");
            Debug.Log("[ConstructionReceiptChecks] PASS: host plan/site identity, unrelated building, helper, actual completion/damage, cancellation/refund, site and completed-building destruction.");
            CheckEightActionMixedPlan(eco, tc);
        }
        finally
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) PrimeTween.Tween.StopAll(onTarget: t);
            foreach (var b in UnityEngine.Object.FindObjectsByType<Building>())
                if (b.gameObject.scene == scene) UnityEngine.Object.DestroyImmediate(b.gameObject);
            foreach (var root in scene.GetRootGameObjects()) if (root != null) UnityEngine.Object.DestroyImmediate(root);
            gridInstance.SetValue(null, oldGrid);
            routerInstance.SetValue(null, oldRouter);
            economy.player1Economy = oldEconomy;
            SceneManager.SetActiveScene(previous);
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    private static void CheckTrainingTargets(Building producer, TeamEconomyData economy)
    {
        var queueField = typeof(Building).GetField("buildQueue", BindingFlags.Instance | BindingFlags.NonPublic);
        (UnitType type, Vector3? target, AiRequestRouter.TrainingReceipt receipt)[] Entries() =>
            ((Queue<(UnitType type, Vector3? target, AiRequestRouter.TrainingReceipt receipt)>)queueField.GetValue(producer)).ToArray();
        var a = new Vector2Int(4, 4);
        var b = new Vector2Int(8, 8);
        Vector3 World(Vector2Int tile) => CoordinateUtility.GridToWorld(tile, 40, 40);
        int food = economy.food, wood = economy.wood, gold = economy.gold, pop = economy.currentPopulation;
        bool hasRally = producer.HasRallyPoint;
        Vector3 oldRally = producer.RallyPoint;
        producer.HasRallyPoint = true;
        producer.RallyPoint = Vector3.forward * 5;
        Check(producer.TrainUnit(UnitType.Worker), "Existing manual training is queued first.");
        var plan = new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>
        {
            new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1, targetTile = a },
            new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1, targetTile = b }
        } };
        Check(AiCommanderPanel.ExecutePlanOnHost(plan, "Player1", out var reason), "Different same-producer targets execute: " + reason);
        var entries = Entries();
        Check(entries.Length == 3 && entries[0].target == null && entries[1].target == World(a) && entries[2].target == World(b),
            "Manual entry remains dynamic; both approved targets survive in FIFO order.");
        Check(entries[0].receipt == null && entries[1].receipt.planId == plan.plan_id && entries[1].receipt.actionIndex == 0
            && entries[2].receipt.planId == plan.plan_id && entries[2].receipt.actionIndex == 1
            && entries[1].receipt.id != entries[2].receipt.id, "Each host-plan queue entry carries its own action identity; manual entries do not.");
        var cancelledReceipt = entries[2].receipt;
        Check(producer.HasRallyPoint && producer.RallyPoint == Vector3.forward * 5,
            "AI training never changes the producer's manual rally.");
        Check(producer.TrainingUnit == UnitType.Worker && Array.TrueForAll(producer.QueuedUnits, t => t == UnitType.Worker),
            "Existing queue telemetry still reports unit types.");
        int beforeCancel = economy.food;
        Check(producer.CancelLastQueuedUnit() && Entries().Length == 2 && Entries()[1].target == World(a)
            && economy.food == beforeCancel + GameData.GetUnit(UnitType.Worker).cost.food, "Last cancellation removes the matching target and refunds once.");
        Check(cancelledReceipt.State == AiRequestRouter.TrainingState.Cancelled
            && Entries()[1].receipt.State == AiRequestRouter.TrainingState.Queued, "Cancellation affects only its own receipt.");
        Check(producer.TrainUnit(UnitType.Worker), "Manual training after AI remains available.");
        producer.RallyPoint = Vector3.left * 7;
        entries = Entries();
        Check(entries[0].target == null && entries[1].target == World(a) && entries[2].target == null,
            "Later manual rally changes preserve explicit targets and dynamic manual entries.");
        while (producer.QueueCount > 0) Check(producer.CancelLastQueuedUnit(), "Cancel fixture queue.");
        Check(!producer.IsTraining && producer.TrainingUnit == null && producer.QueuedUnits.Length == 0
            && economy.food == food && economy.wood == wood && economy.gold == gold && economy.currentPopulation == pop,
            "Complete cancellation restores all costs, population and empty queue state.");
        producer.HasRallyPoint = hasRally;
        producer.RallyPoint = oldRally;
        Debug.Log("[TrainingTargetChecks] PASS: same-producer A/B targets, manual rally isolation, queue DTO, cancellation/refund.");
    }

    private static void CheckTrainingReceipts(Building producer)
    {
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var instance = typeof(AiRequestRouter).GetField("instance", flags);
        var previous = instance.GetValue(null);
        var router = new GameObject("ReceiptRouter").AddComponent<AiRequestRouter>();
        instance.SetValue(null, router);
        string plan = Guid.NewGuid().ToString("N");
        var process = typeof(Building).GetMethod("ProcessTrainingQueue", BindingFlags.Instance | BindingFlags.NonPublic);
        var timer = typeof(Building).GetField("buildTimer", BindingFlags.Instance | BindingFlags.NonPublic);
        void Produce() { timer.SetValue(producer, 0f); process.Invoke(producer, null); }
        try
        {
            Check(producer.TrainUnit(UnitType.Worker) && producer.TrainUnit(UnitType.Worker, null, plan, 0), "Manual and AI production queue fixture.");
            var receipt = AiRequestRouter.HostTrainingReceipts("Player1")[0];
            Check(receipt.planId == plan && receipt.producerId == producer.buildingId && receipt.team == "Player1"
                && AiRequestRouter.HostTrainingReceipts("Player2").Length == 0, "Receipt identity and team isolation.");
            Produce();
            Check(receipt.State == AiRequestRouter.TrainingState.Queued, "Manual spawn cannot complete an AI receipt.");
            Produce();
            Check(receipt.State == AiRequestRouter.TrainingState.Completed && !string.IsNullOrEmpty(receipt.UnitId), "Actual queue spawn completes its receipt with a stable unit ID.");
            Unit born = null;
            foreach (var unit in UnityEngine.Object.FindObjectsByType<Unit>()) if (unit.unitId == receipt.UnitId) born = unit;
            Check(born != null, "Completed receipt names the spawned object.");
            UnityEngine.Object.DestroyImmediate(born.gameObject);
            typeof(AiRequestRouter.TrainingReceipt).GetMethod("Finish", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(receipt, new object[] { AiRequestRouter.TrainingState.Cancelled, null });
            Check(receipt.State == AiRequestRouter.TrainingState.Completed, "Death or duplicate terminal event cannot undo completed production.");
            var lostProducer = Building.Create(BuildingType.TownCenter, "Player2", Vector3.right * 15, "receipt-lost");
            lostProducer.currentHealth = lostProducer.maxHealth = GameData.GetBuilding(lostProducer.buildingType).hp;
            Check(lostProducer.TrainUnit(UnitType.Worker, null, plan, 1), "Other team production fixture.");
            var lost = AiRequestRouter.HostTrainingReceipts("Player2")[0];
            // Edit Mode fixtures have not run Awake, so invoke the lifecycle callback explicitly.
            typeof(Building).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(lostProducer, null);
            UnityEngine.Object.DestroyImmediate(lostProducer.gameObject);
            Check(lost.State == AiRequestRouter.TrainingState.ProducerLost && receipt.State == AiRequestRouter.TrainingState.Completed,
                "Producer removal terminates only its queued entries.");
            var safe = VisibilityService.FilterFor("Player1");
            Check(safe.outcomeMatchId == receipt.matchId && safe.actionOutcomes.Count == 1
                && safe.actionOutcomes[0].id == receipt.id && safe.actionOutcomes[0].state == "Completed"
                && VisibilityService.FilterActionOutcomes("Player2")[0].id == lost.id
                && VisibilityService.FilterActionOutcomes("not-a-team").Count == 0,
                "Filtered snapshot includes only its team's copied outcome records.");
            var action = new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 };
            Check(AiCommanderPanel.OutcomeLine(action, safe.actionOutcomes) != null, "Terminal receipt yields a completion line.");
            safe.actionOutcomes[0].state = "Queued";
            Check(AiCommanderPanel.OutcomeLine(action, safe.actionOutcomes) == null
                && receipt.State == AiRequestRouter.TrainingState.Completed, "Pending copied data is not completion and cannot mutate host state.");
            action.count = 2;
            Check(AiCommanderPanel.OutcomeLine(action, new List<AiActionOutcome> { new() { actionType = "TRAIN_UNIT", state = "Completed" } }) == null,
                "Missing receipt never means all units completed.");
            Check(AiCommanderPanel.OutcomeLine(action, new List<AiActionOutcome>
                { new() { actionType = "TRAIN_UNIT", state = "Completed" }, new() { actionType = "TRAIN_UNIT", state = "Cancelled" } }) != null,
                "Partial completion plus cancellation has an explicit terminal summary.");
            Check(AiCommanderPanel.OutcomeLine(new ActionData { actionType = "BUILD", buildingType = "House" },
                new List<AiActionOutcome> { new() { actionType = "BUILD", state = "Destroyed" } }) != null,
                "Destroyed construction produces a loss line, not a completion count.");
            CheckOutcomeWatcher(plan);
            var record = typeof(AiRequestRouter).GetMethod("RecordTraining", flags);
            for (int i = 0; i <= AiRequestRouter.TrainingReceiptLimit; i++)
                record.Invoke(null, new object[] { "Player2", plan, 2, "fixture", UnitType.Worker });
            Check(AiRequestRouter.HostTrainingReceipts("Player2").Length == AiRequestRouter.TrainingReceiptLimit
                && AiRequestRouter.HostTrainingReceipts("Player1").Length == 1, "History is bounded independently for each team.");
            string match = receipt.matchId;
            UnityEngine.Object.DestroyImmediate(router.gameObject);
            Check(AiRequestRouter.HostTrainingReceipts("Player1").Length == 0, "Scene/router teardown clears old outcomes.");
            router = new GameObject("NewReceiptRouter").AddComponent<AiRequestRouter>();
            instance.SetValue(null, router);
            var next = (AiRequestRouter.TrainingReceipt)record.Invoke(null, new object[] { "Player1", plan, 0, "fixture", UnitType.Worker });
            Check(next.matchId != match, "New match lifetime has a distinct outcome identity.");
            Debug.Log("[TrainingReceiptChecks] PASS: manual isolation, action IDs, actual spawn/death, terminal idempotence, producer loss, team bounds, match reset.");
        }
        finally
        {
            if (router != null) UnityEngine.Object.DestroyImmediate(router.gameObject);
            instance.SetValue(null, previous);
        }
    }

    private static void CheckOutcomeWatcher(string plan)
    {
        var go = new GameObject("OutcomePanelFixture");
        go.SetActive(false);
        var panel = go.AddComponent<AiCommanderPanel>();
        var chat = new GameObject("Chat", typeof(RectTransform)).GetComponent<RectTransform>();
        chat.SetParent(go.transform);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(AiCommanderPanel).GetField("chatContent", flags).SetValue(panel, chat);
        var conversation = typeof(AiCommanderPanel).GetField("_conversationId", flags);
        var watch = typeof(AiCommanderPanel).GetMethod("WatchUntil", flags);
        System.Collections.IEnumerator Run(string id) => (System.Collections.IEnumerator)watch.Invoke(panel, new object[]
            { id, 0, new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 1 }, "Player1", go.scene });
        try
        {
            var run = Run(plan);
            Check(run.MoveNext() && !run.MoveNext() && chat.childCount == 1 && panel.HasUnread && !panel.IsOpen,
                "Already completed receipt produces exactly one hidden-panel notification without reopening.");
            Check(!run.MoveNext() && chat.childCount == 1, "Finished watcher cannot report twice.");
            run = Run(Guid.NewGuid().ToString("N"));
            Check(run.MoveNext(), "Missing receipt remains pending.");
            var until = Array.Find(run.GetType().GetFields(flags), f => f.Name.StartsWith("<until>"));
            Check(until != null, "Fixture locates actual watcher deadline.");
            until.SetValue(run, Time.unscaledTime - 1f);
            Check(!run.MoveNext() && chat.childCount == 2, "Deadline emits an explicit unknown result.");
            string text = chat.GetChild(1).GetComponent<TMPro.TMP_Text>().text;
            Check(text.Contains("doğrulanamadı") || text.Contains("could not be confirmed"), "Timeout is uncertainty, not a false success or failure.");
            run = Run(plan);
            Check(run.MoveNext(), "Old conversation watcher starts.");
            conversation.SetValue(panel, Guid.NewGuid().ToString("N"));
            Check(!run.MoveNext() && chat.childCount == 3, "Same-match outcome tracking survives a conversation reset.");
            CheckInterleavedClientOutcomes(panel, chat, watch, plan);
            Debug.Log("[OutcomeWatcherChecks] PASS: receipt-only completion, hidden notification, single terminal line, unknown timeout, conversation reset.");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void CheckInterleavedClientOutcomes(AiCommanderPanel panel, RectTransform chat, MethodInfo watch, string plan)
    {
        var net = RTSNetworkManager.Instance;
        bool created = net == null;
        if (created) net = new GameObject("OutcomeClientRole").AddComponent<RTSNetworkManager>();
        bool host = net.isHost; var lobby = net.lobbyState;
        var syncField = typeof(ClientNetworkSync).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var oldSync = syncField.GetValue(null);
        var go = new GameObject("OutcomeClientData"); go.SetActive(false);
        var sync = go.AddComponent<ClientNetworkSync>();
        int lines = chat.childCount;
        try
        {
            net.isHost = false; net.lobbyState = NetworkLobbyState.InGame;
            syncField.SetValue(null, sync); sync.isConnectedToHost = true;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(ClientNetworkSync).GetField("<OutcomeReceivedAt>k__BackingField", flags).SetValue(sync, Time.unscaledTime);
            typeof(ClientNetworkSync).GetField("<OutcomeMatchId>k__BackingField", flags).SetValue(sync, "interleaved-fixture");
            AiActionOutcome Row(string id, string state, string p = null, int index = 0) => new()
                { id = id, state = state, planId = p ?? plan, actionIndex = index, actionType = "TRAIN_UNIT" };
            sync.ActionOutcomes.AddRange(new[] { Row("one", "Completed"), Row("one", "Completed"),
                Row("foreign", "Completed", "other-plan"), Row("other-action", "Completed", index: 1), Row("two", "Queued") });
            var run = (System.Collections.IEnumerator)watch.Invoke(panel, new object[] { plan, 0,
                new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker", count = 2 }, "Player1", panel.gameObject.scene });
            Check(run.MoveNext() && run.MoveNext() && chat.childCount == lines,
                "Duplicates and unrelated plan/action rows cannot complete a pending unit.");
            sync.ActionOutcomes.Clear();
            sync.ActionOutcomes.AddRange(new[] { Row("one", "Queued"), Row("two", "Completed") });
            Check(!run.MoveNext() && chat.childCount == lines + 1 && !run.MoveNext() && chat.childCount == lines + 1,
                "Remembered terminal evidence survives stale rows and reports both units exactly once.");
        }
        finally
        {
            syncField.SetValue(null, oldSync); UnityEngine.Object.DestroyImmediate(go);
            net.isHost = host; net.lobbyState = lobby;
            if (created) UnityEngine.Object.DestroyImmediate(net.gameObject);
        }
    }

    private static void CheckOperationApproach(Unit caster, Unit target, TeamEconomyData economy, Building defender)
    {
        var fogInstance = typeof(FogOfWarManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var previousFog = fogInstance.GetValue(null);
        var fog = new GameObject("OperationFog").AddComponent<FogOfWarManager>();
        fogInstance.SetValue(null, fog);
        var visible = new FogState[40, 40];
        for (int x = 0; x < 40; x++) for (int y = 0; y < 40; y++) visible[x, y] = FogState.Visible;
        typeof(FogOfWarManager).GetField("player1Fog", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, visible);
        typeof(FogOfWarManager).GetField("player2Fog", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fog, visible);
        var approach = typeof(OperationService).GetMethod("ApproachAndCast", BindingFlags.Static | BindingFlags.NonPublic);
        var def = GameData.GetOperation("SUBTRACT");
        System.Collections.IEnumerator Begin()
        {
            caster.Stop();
            target.transform.position = caster.transform.position + Vector3.right * (def.range + 2);
            var run = (System.Collections.IEnumerator)approach.Invoke(null, new object[] { caster, def.name, target, def.paramMin, caster.OrderRevision });
            Check(run.MoveNext(), "Visible out-of-range target starts approach.");
            return run;
        }
        target.teamId = "Player2";
        try
        {
            var arrows = typeof(Building).GetMethod("FireArrows", BindingFlags.Instance | BindingFlags.NonPublic);
            var defense = GameData.GetBuilding(defender.buildingType);
            FogOfWarManager.RegisterUnit(target);
            target.transform.position = defender.transform.position + Vector3.right;
            var tile = GridManager.Instance.NodeFromWorldPoint(target.transform.position);
            visible[tile.gridX, tile.gridY] = FogState.Explored;
            int health = target.currentHealth;
            arrows.Invoke(defender, new object[] { defense, 1, 3f });
            Check(target.currentHealth == health, "Building ignores a hidden in-range enemy.");
            visible[tile.gridX, tile.gridY] = FogState.Visible;
            arrows.Invoke(defender, new object[] { defense, 1, 3f });
            Check(target.currentHealth < health, "Building hits the same enemy once visible.");
            target.currentHealth = health;
            FogOfWarManager.UnregisterUnit(target);
            int essence = economy.numberEssence, value = target.unitValue;
            var run = Begin();
            Check(economy.numberEssence == essence, "Approach does not charge before cast.");
            caster.Stop();
            int revision = caster.OrderRevision;
            Check(!run.MoveNext() && caster.OrderRevision == revision, "Stop cancels without stale cleanup.");
            run = Begin();
            caster.MoveTo(Vector3.forward * 3);
            revision = caster.OrderRevision;
            Check(!run.MoveNext() && caster.OrderRevision == revision, "New move survives old approach.");
            run = Begin();
            caster.Attack(target);
            Check(!run.MoveNext() && caster.attackTarget == target, "New attack survives old approach.");
            run = Begin();
            revision = caster.OrderRevision;
            Check(!OperationService.TryCastOrApproach(caster, "not-an-operation", target, 0, out _)
                && caster.OrderRevision == revision && run.MoveNext(), "Invalid operation preserves existing approach.");
            var node = GridManager.Instance.NodeFromWorldPoint(target.transform.position);
            visible[node.gridX, node.gridY] = FogState.Unexplored;
            target.transform.position += Vector3.right;
            var hidden = GridManager.Instance.NodeFromWorldPoint(target.transform.position);
            visible[hidden.gridX, hidden.gridY] = FogState.Unexplored;
            Check(!run.MoveNext() && caster.state == UnitState.Idle, "Fog loss stops approach before following hidden target.");
            visible[node.gridX, node.gridY] = visible[hidden.gridX, hidden.gridY] = FogState.Visible;
            run = Begin();
            target.garrisonedIn = "test-garrison";
            Check(!run.MoveNext() && caster.state == UnitState.Idle, "Garrisoned target cancels approach.");
            target.garrisonedIn = null;
            run = Begin();
            economy.numberEssence = 0;
            Check(!run.MoveNext() && caster.state == UnitState.Idle, "Lost affordability stops approach.");
            economy.numberEssence = essence;
            run = Begin();
            economy.currentAge = 0;
            Check(!run.MoveNext() && caster.state == UnitState.Idle, "Lost age requirement stops approach.");
            economy.currentAge = 3;
            run = Begin();
            OperationService.ApplyCooldownSnapshot(caster, def.name + "=10");
            Check(!run.MoveNext() && caster.state == UnitState.Idle, "New cooldown stops approach.");
            OperationService.ApplyCooldownSnapshot(caster, "");
            run = Begin();
            target.currentHealth = 0;
            Check(!run.MoveNext() && caster.state == UnitState.Idle, "Dead target stops approach.");
            target.currentHealth = target.maxHealth;
            run = Begin();
            var deadline = Array.Find(run.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic), f => f.Name.StartsWith("<deadline>"));
            Check(deadline != null, "Iterator fixture finds real approach deadline.");
            deadline.SetValue(run, Time.time - 1f);
            Check(!run.MoveNext() && caster.state == UnitState.Idle, "Timeout stops owned movement.");
            var victoryInstance = typeof(GameVictoryManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
            var previousVictory = victoryInstance.GetValue(null);
            var victory = new GameObject("OperationVictory").AddComponent<GameVictoryManager>();
            victoryInstance.SetValue(null, victory);
            try
            {
                run = Begin();
                Check(defender.TrainUnit(UnitType.Worker), "Queued training before match end.");
                int unitHealth = target.currentHealth, buildingHealth = defender.currentHealth;
                typeof(GameVictoryManager).GetField("gameEnded", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(victory, true);
                Check(!run.MoveNext() && caster.state == UnitState.Idle
                    && !OperationService.TryCastOrApproach(caster, def.name, target, def.paramMin, out _), "Match end stops and rejects operations.");
                string finalStats = MatchStats.ToJson();
                MatchStats.Gathered("Player1", 100);
                MatchStats.FarmGathered("Player1", 100);
                MatchStats.BuildingLost("Player1", BuildingType.House);
                MatchStats.UnitDied("Player1", "Player2", UnitType.Worker);
                foreach (string operation in MatchStats.OperationNames) MatchStats.OperationCast("Player1", operation);
                MatchStats.Tick(60f);
                Check(MatchStats.ToJson() == finalStats, "Final host statistics remain frozen after match end.");
                typeof(Building).GetField("buildTimer", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(defender, 0f);
                typeof(Building).GetMethod("ProcessTrainingQueue", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(defender, null);
                target.TakeDamage(1);
                defender.TakeDamage(1);
                Check(defender.QueueCount == 1 && target.currentHealth == unitHealth && defender.currentHealth == buildingHealth,
                    "Match end freezes due training and rejects late damage.");
                var command = new ActionRequestPayload { action_type = "CANCEL_TRAIN", unit_id = defender.buildingId };
                Check(!NetworkedActionRequest.Instance.ExecuteOnHost(command, "Player1") && defender.QueueCount == 1,
                    "A late network command cannot cancel production after match end.");
                var commands = NetworkedActionRequest.Instance;
                int revisionAfterEnd = caster.OrderRevision;
                Vector3 rally = defender.RallyPoint;
                bool hadRally = defender.HasRallyPoint;
                Check(!commands.RequestCancelTrainAuthoritative("Player1", defender.buildingId)
                    && !commands.RequestTrainUnitAuthoritative("Player1", BuildingType.TownCenter, defender.buildingId, UnitType.Worker)
                    && !commands.RequestSetRallyAuthoritative("Player1", defender.buildingId, rally + Vector3.right)
                    && !commands.RequestMoveAuthoritative("Player1", caster.unitId, Vector3.zero)
                    && !commands.RequestDemolishAuthoritative("Player1", defender.buildingId),
                    "Local host commands are rejected after match end.");
                Check(defender.QueueCount == 1 && !defender.IsDestroyed && defender.HasRallyPoint == hadRally
                    && defender.RallyPoint == rally && caster.OrderRevision == revisionAfterEnd,
                    "Rejected local commands preserve production, building, rally and unit orders.");
            }
            finally
            {
                victoryInstance.SetValue(null, previousVictory);
                UnityEngine.Object.DestroyImmediate(victory.gameObject);
                defender.CancelLastQueuedUnit();
            }
            run = Begin();
            caster.SetGarrisoned("test-garrison");
            Check(!run.MoveNext(), "Garrison order supersedes approach.");
            caster.SetGarrisoned(null);
            Check(economy.numberEssence == essence && target.unitValue == value, "Cancelled approaches never cast or charge.");
            run = Begin();
            target.transform.position = caster.transform.position + Vector3.right;
            Check(!run.MoveNext() && target.unitValue == OperationService.ValueAfter(def, value, def.paramMin)
                && economy.numberEssence == essence - OperationService.EffectiveCost(caster, def), "Arrival casts and charges once.");
            OperationService.ApplyCooldownSnapshot(caster, "");
            run = Begin();
            target.transform.position = caster.transform.position + Vector3.right;
            Check(OperationService.TryCast(caster, def.name, target, def.paramMin, out _), "Replacement valid operation casts.");
            revision = caster.OrderRevision;
            essence = economy.numberEssence;
            Check(!run.MoveNext() && caster.OrderRevision == revision && economy.numberEssence == essence,
                "Old approach cannot cast or stop after replacement operation.");
            Debug.Log("[OperationApproachChecks] PASS: replacement orders, invalid operation, fog, garrison, affordability, age, cooldown, death, timeout, match end, arrival.");
        }
        finally
        {
            target.teamId = "Player1";
            target.garrisonedIn = null;
            fogInstance.SetValue(null, previousFog);
            UnityEngine.Object.DestroyImmediate(fog.gameObject);
        }
    }

    private static GridManager CreateBuilderGrid()
    {
        var grid = new GameObject("BuilderGrid").AddComponent<GridManager>();
        grid.gridSizeX = grid.gridSizeY = 40;
        grid.nodeRadius = .5f;
        var nodes = new Node[40, 40];
        for (int x = 0; x < 40; x++)
            for (int y = 0; y < 40; y++)
                nodes[x, y] = new Node(true, CoordinateUtility.GridToWorld(new Vector2Int(x, y), 40, 40), x, y);
        typeof(GridManager).GetField("grid", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(grid, nodes);
        typeof(GridManager).GetField("nodeDiameter", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(grid, 1f);
        return grid;
    }

    private static void CheckBuilderReservations(TeamEconomyData economy, Building tc)
    {
        WorkerUnit Worker(string id, Vector3 position)
        {
            var w = new GameObject(id).AddComponent<WorkerUnit>();
            w.unitId = id; w.teamId = "Player1"; w.unitType = UnitType.Worker; w.currentHealth = 30;
            w.transform.position = position;
            FogOfWarManager.RegisterUnit(w);
            return w;
        }
        var mover = Worker("reserved-mover", Vector3.zero);
        var build = new ActionData { actionType = "BUILD", buildingType = "House", targetTile = new Vector2Int(8, 8) };
        var move = new ActionData { actionType = "MOVE_GROUP", unitIds = new List<string> { mover.unitId }, targetTile = new Vector2Int(28, 28) };
        ActionPlanData Plan(params ActionData[] actions) => new ActionPlanData { plan_id = Guid.NewGuid().ToString("N"), actions = new List<ActionData>(actions) };
        bool Valid(params ActionData[] actions) => GameActionValidator.ValidatePlan(new List<ActionData>(actions), null, "Player1").AllValid;
        int food = economy.food, wood = economy.wood, gold = economy.gold, buildings = FogOfWarManager.RegisteredBuildings.Count;
        Check(Valid(build), "The standalone BUILD is legal before testing a move conflict.");
        Check(!Valid(build, move) && !Valid(move, build), "The only worker cannot build and move in either action order.");
        Check(!AiCommanderPanel.ExecutePlanOnHost(Plan(build, move), "Player1", out _)
            && !AiCommanderPanel.ExecutePlanOnHost(Plan(move, build), "Player1", out _), "Both conflicting orders must be refused before execution.");
        Check(economy.food == food && economy.wood == wood && economy.gold == gold && !mover.isConstructing
            && FogOfWarManager.RegisteredBuildings.Count == buildings, "Rejected conflict has no world or resource mutation.");
        var builder = Worker("dedicated-builder", Vector3.right * 10);
        Check(Valid(build, move) && Valid(move, build), "A separate builder allows either action order.");
        var reserved = GameActionValidator.MoveReservations(new List<Dictionary<string, object>>
            { GameActionValidator.ActionDataToDictionary(build), GameActionValidator.ActionDataToDictionary(move) });
        Check(AiCommanderPanel.PickBuilder(new[] { mover, builder }, "Player1", Vector3.zero, new HashSet<WorkerUnit>(), reserved) == builder,
            "Executor chooses the unreserved builder even if mover is closer.");
        builder.garrisonedIn = tc.buildingId;
        Check(!Valid(build, move) && AiCommanderPanel.PickBuilder(new[] { mover, builder }, "Player1", Vector3.zero,
            new HashSet<WorkerUnit>(), reserved) == null, "Garrisoned builder is excluded by validation and execution.");
        builder.garrisonedIn = null;
        builder.isConstructing = true;
        Check(!Valid(build, move), "Already constructing worker is not available.");
        builder.isConstructing = false;
        builder.currentHealth = 0;
        Check(!Valid(build, move), "Dead worker is not available.");
        builder.currentHealth = 30;
        builder.teamId = "Player2";
        Check(!Valid(build, move), "Enemy worker is not available.");
        builder.teamId = "Player1";
        var secondBuild = new ActionData { actionType = "BUILD", buildingType = "House", targetTile = new Vector2Int(14, 8) };
        Check(!Valid(build, secondBuild, move), "Two BUILD orders need two workers besides the mover.");
        var other = Worker("second-builder", Vector3.right * 15);
        Check(Valid(build, secondBuild, move), "Two independent builders can cover two sites.");
        Check(AiCommanderPanel.ExecutePlanOnHost(Plan(build, move), "Player1", out string reason), "BUILD then MOVE must execute: " + reason);
        Check(builder.isConstructing && !mover.isConstructing && !other.isConstructing, "Movement must not cancel the first builder.");
        Check(AiCommanderPanel.ExecutePlanOnHost(Plan(move, secondBuild), "Player1", out reason), "MOVE then BUILD must execute: " + reason);
        Check(builder.isConstructing && other.isConstructing && !mover.isConstructing, "Second plan preserves first site and uses the other builder.");
    }

    // T2.3: legal_actions is the tile/target-free part of the validator's own gates, so both agree on every count/type.
    private static void CheckLegalActions(TeamEconomyData eco)
    {
        bool Valid(ActionData a) => GameActionValidator.ValidatePlan(new List<ActionData> { a }, null, "Player1").AllValid;
        GameActionValidator.LegalActionsDto Agree(string label)
        {
            var legal = GameActionValidator.LegalActions("Player1");
            foreach (UnitType ut in Enum.GetValues(typeof(UnitType)))
            {
                int n = legal.train.Find(t => t.unit_type == ut.ToString())?.max_count ?? 0;
                ActionData Train(int count) => new ActionData { actionType = "TRAIN_UNIT", unitType = ut.ToString(), count = count };
                Check((n == 0 || Valid(Train(n))) && (n == 20 || !Valid(Train(n + 1))), $"{label}: legal {ut} max {n} disagrees with the validator.");
            }
            foreach (BuildingType bt in Enum.GetValues(typeof(BuildingType)))
                for (int x = 2; x < 38; x += 3)
                    for (int y = 2; y < 38; y += 3)
                        if (BuildingPlacementManager.IsPlacementLocationValid(bt, new Vector2Int(x, y), "Player1", out _))
                        {
                            bool ok = Valid(new ActionData { actionType = "BUILD", buildingType = bt.ToString(), targetTile = new Vector2Int(x, y) });
                            Check(ok == legal.build.Contains(bt.ToString()), $"{label}: legal BUILD {bt} disagrees with the validator at ({x}, {y}).");
                            x = y = 99;
                        }
            return legal;
        }
        int food = eco.food, wood = eco.wood, gold = eco.gold, essence = eco.numberEssence, cap = eco.maxPopulation;
        var rich = Agree("rich");
        Check(rich.train.Exists(t => t.unit_type == "Worker" && t.max_count > 0) && rich.build.Contains("House") && rich.operations.Contains("ADD"),
            "Rich fixture: Worker, House and ADD are legal.");
        eco.food = 130; eco.wood = 0; eco.gold = 25;
        Agree("resource-bound");
        eco.food = eco.wood = eco.gold = 10000; eco.maxPopulation = eco.currentPopulation + 1;
        Agree("population-bound");
        eco.food = eco.wood = eco.gold = eco.numberEssence = 0;
        var broke = Agree("broke");
        Check(broke.train.Count == 0 && broke.build.Count == 0 && broke.operations.Count == 0, "No resources: nothing is legal.");
        eco.food = food; eco.wood = wood; eco.gold = gold; eco.numberEssence = essence; eco.maxPopulation = cap;
    }

    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
}
