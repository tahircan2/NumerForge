#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class BotTempoChecks
{
    [MenuItem("NumerForge/Checks/Bot tempo measurements")]
    public static void Run()
    {
        var data = new BotArena.TeamMetrics { team = "Player1", difficulty = "Normal" };
        data.Sample(5, 5, 2, 1, false, false, false, false, 0);
        data.Sample(10, 5, 4, 0, true, true, true, true, 1);
        Check(data.samples == 2 && data.observedSeconds == 10 && data.workerSeconds == 30 && data.idleWorkerSeconds == 5,
            "Idle ratio uses worker-seconds, not the last sample's worker count.");
        Check(data.foodDepletedSeconds == 5 && data.populationCappedSeconds == 5 && data.noMilitaryAffordableSeconds == 5,
            "Economic blockers accumulate duration independently.");
        Check(data.firstCombatSeconds == 10 && data.firstWaveSeconds == 10 && data.longestWaveGapSeconds == 10,
            "Opening no-wave time is included; contact and first wave are separate.");
        data.Sample(12, 2, 0, 0, false, false, false, false, 1);
        data.Sample(100, 0, 99, 99, true, true, true, true, 2);
        Check(data.observedSeconds == 12 && data.samples == 3 && data.waves == 1 && data.firstCombatSeconds == 10,
            "Paused/zero duration does not contaminate samples or first events.");
        var row = new BotArena.MatchMetrics { runId = "test", reason = "timeout", winner = "Player1", seed = 42,
            timeScale = 4, maxMinutes = 25, player1 = data };
        var copy = JsonUtility.FromJson<BotArena.MatchMetrics>(JsonUtility.ToJson(row));
        Check(copy.reason == "timeout" && copy.winner == "Player1" && copy.runId == "test" && copy.player1.idleWorkerSeconds == 5,
            "Time-cap tiebreak identity remains distinct from victory in native JSON output.");
        Check(SoloBotController.ScoutAffordable(true, 9, 9) && !SoloBotController.ScoutAffordable(true, 8, 9),
            "Hard trains its Scout once the Age I worker target stands, though the population-scaled goal is unmet.");
        CheckRepairs();
        CheckBuilderPick();
        CheckSiteId();
        Debug.Log("[BotTempoChecks] PASS");
    }
    // AR-Q6a: a BUILD order sent to the worker already building cancelled its site; the bot re-planned it each tick forever.
    private static void CheckBuilderPick()
    {
        var root = new GameObject("BuilderPick"); root.SetActive(false);
        try
        {
            var builder = root.AddComponent<WorkerUnit>(); builder.teamId = "Player1"; builder.currentHealth = 1; builder.isConstructing = true;
            builder.state = UnitState.Moving;
            var none = new HashSet<WorkerUnit>();
            Check(AiCommanderPanel.PickBuilder(new[] { builder }, "Player1", Vector3.zero, none) == null, "The only worker is building: no builder, no cancelled site.");
            var gatherer = root.AddComponent<WorkerUnit>(); gatherer.teamId = "Player1"; gatherer.currentHealth = 1; gatherer.state = UnitState.Gathering;
            Check(AiCommanderPanel.PickBuilder(new[] { builder, gatherer }, "Player1", Vector3.zero, none) == gatherer, "A busy non-builder is taken before the builder.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
    // AR-Q6b: a site registered by its obstacle stamp before Start had a null id, and fog lookups threw on it.
    private static void CheckSiteId()
    {
        var site = Building.Create(BuildingType.House, "Player2", Vector3.zero, underConstruction: true);
        try { Check(!string.IsNullOrEmpty(site.buildingId), "A new site has its id before Start."); }
        finally { UnityEngine.Object.DestroyImmediate(site.gameObject); }
    }
    private static void CheckRepairs()
    {
        if (Application.isPlaying || FogOfWarManager.RegisteredUnits.Count != 0 || FogOfWarManager.RegisteredBuildings.Count != 0)
            throw new InvalidOperationException("Run without a generated world.");
        var previous = SceneManager.GetActiveScene();
        var existing = PlayerEconomy.Existing;
        var p1 = existing != null ? existing.player1Economy : null; var p2 = existing != null ? existing.player2Economy : null;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var units = new List<Unit>();
        try
        {
            var economy = PlayerEconomy.Instance;
            economy.player1Economy = TeamEconomyData.CreateStarting(); economy.player2Economy = TeamEconomyData.CreateStarting();
            var eco = economy.GetEconomy("Player1"); var worker = GameData.GetUnit(UnitType.Worker);
            eco.food = worker.cost.food; eco.wood = worker.cost.wood; eco.gold = worker.cost.gold;
            new GameObject("TempoExecutor").AddComponent<NetworkedActionRequest>();
            var tc = Building.Create(BuildingType.TownCenter, "Player1", Vector3.zero, "tempo-tc");
            tc.currentHealth = tc.maxHealth = GameData.GetBuilding(BuildingType.TownCenter).hp; FogOfWarManager.RegisterBuilding(tc);
            var bot = new GameObject("TempoBot").AddComponent<SoloBotController>(); bot.Team = "Player1";
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(SoloBotController).GetField("planCounter", flags).SetValue(bot, Math.Abs(Guid.NewGuid().GetHashCode() % 1000000) + 1000000);
            bool trained = (bool)typeof(SoloBotController).GetMethod("TryTrain", flags).Invoke(bot, new object[] { UnitType.Worker, 2 });
            Check(trained && tc.QueueCount == 1 && eco.food == 0, "Two-unit request falls back to exactly one normal-cost affordable unit.");
            Check(tc.CancelLastQueuedUnit() && eco.food == worker.cost.food, "Cancelling the fixture refunds the actual single-unit cost.");
            typeof(SoloBotController).GetMethod("Begin", flags).Invoke(bot, new object[] { "Normal" });
            typeof(SoloBotController).GetField("matchStart", flags).SetValue(bot, Time.time - 360f);
            typeof(SoloBotController).GetMethod("SetPosture", flags).Invoke(bot, new object[] { GameData.GetBotPosture("Boom") });
            var profile = GameData.GetBotDifficulty("Normal");
            for (int i = 0; i < profile.workerTarget + profile.waveSize; i++)
            {
                var unit = new GameObject("TempoUnit" + i).AddComponent<Unit>(); unit.unitId = "tempo-" + i;
                unit.teamId = "Player1"; unit.unitType = i < profile.workerTarget ? UnitType.Worker : UnitType.Spearman; unit.currentHealth = 100;
                units.Add(unit); FogOfWarManager.RegisterUnit(unit);
            }
            eco.food = eco.wood = eco.gold = 0; eco.currentAge = 1;
            typeof(SoloBotController).GetMethod("ChoosePosture", flags).Invoke(bot, new object[] { eco, 0 });
            Check(((GameData.BotPosture)typeof(SoloBotController).GetField("posture", flags).GetValue(bot)).name == "Timing",
                "A ready Age-I wave leaves Boom after the opening instead of waiting for Age II.");
            var resource = new GameObject("UnseenTempoResource").AddComponent<ResourceNode>(); FogOfWarManager.RegisterResource(resource);
            Check(!VisibilityService.IsPositionExplored("Player1", resource.transform.position)
                && typeof(SoloBotController).GetMethod("NearestNode", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { "Player1", Vector3.zero, (ResourceType?)null }) == null,
                "Missing fog information cannot disclose a resource to the bot.");
            FogOfWarManager.UnregisterResource(resource);
            var context = new MapRuntimeContext(MatchMapConfig.CreateDefaultSmall1v1());
            var bounds = MapEconomyGenerator.ObeliskSearchBounds(context);
            Check(bounds.Contains(new Vector2Int(context.Width / 2, context.Height / 2)) && !bounds.Contains(Vector2Int.zero),
                "Fair search bounds derive from the public placement rule, not a generated hidden location.");
            foreach (string team in new[] { "Player1", "Player2" })
            {
                bot.Team = tc.teamId = team;
                foreach (var unit in units) unit.teamId = team;
                eco = economy.GetEconomy(team);
                eco.currentAge = 1;
                typeof(SoloBotController).GetMethod("Begin", flags).Invoke(bot, new object[] { "Normal" });
                var observatory = Building.Create(BuildingType.Observatory, team, Vector3.right * 10, "tempo-observatory-" + team);
                var academy = (Academy)Building.Create(BuildingType.Academy, team, Vector3.left * 10, "tempo-academy-" + team);
                foreach (var building in new[] { observatory, academy })
                {
                    building.currentHealth = building.maxHealth = GameData.GetBuilding(building.buildingType).hp;
                    FogOfWarManager.RegisterBuilding(building);
                }
                var adept = GameData.GetUnit(UnitType.NumericAdept);
                eco.food = adept.cost.food; eco.wood = adept.cost.wood; eco.gold = adept.cost.gold;
                typeof(SoloBotController).GetMethod("TrainMilitary", flags).Invoke(bot, new object[] { tc, false });
                Check(observatory.QueueCount == 1 && eco.food == 0 && eco.wood == 0 && eco.gold == 0,
                    team + " trains its first support Adept with the exact normal cost.");
                var age = GameData.FindTechnology("AgeII");
                eco.food = age.cost.food; eco.wood = age.cost.wood; eco.gold = age.cost.gold;
                var choose = typeof(SoloBotController).GetMethod("ChooseRuleInvestment", flags);
                var reserve = typeof(SoloBotController).GetMethod("KeepsReserve", flags);
                var military = new ActionData { actionType = "TRAIN_UNIT", unitType = "Spearman", count = 1 };
                bool Keeps(ActionData action) => (bool)reserve.Invoke(bot, new object[] { action });
                typeof(SoloBotController).GetMethod("SetPosture", flags).Invoke(bot, new object[] { GameData.GetBotPosture("Timing") });
                choose.Invoke(bot, new object[] { eco });
                Check(!Keeps(military) && Keeps(new ActionData { actionType = "TRAIN_UNIT", unitType = "Worker" })
                    && Keeps(new ActionData { actionType = "BUILD", buildingType = "House" })
                    && Keeps(new ActionData { actionType = "BUILD", buildingType = "Academy" }),
                    team + " reserves the age budget after a full wave, preserving worker/house/prerequisite exceptions.");
                var lastSoldier = units[units.Count - 1];
                lastSoldier.currentHealth = 0;
                Check(Keeps(military), team + " can rebuild a full wave before reserving for research.");
                lastSoldier.currentHealth = 100;
                typeof(SoloBotController).GetField("underThreat", flags).SetValue(bot, true);
                Check(Keeps(military), team + " can defend while saving for the age.");
                typeof(SoloBotController).GetField("underThreat", flags).SetValue(bot, false);
                typeof(SoloBotController).GetMethod("SetPosture", flags).Invoke(bot, new object[] { GameData.GetBotPosture("Rush") });
                choose.Invoke(bot, new object[] { eco });
                Check(Keeps(military), team + " drops the age reserve when its posture stops advancing.");
                typeof(SoloBotController).GetMethod("SetPosture", flags).Invoke(bot, new object[] { GameData.GetBotPosture("Timing") });
                choose.Invoke(bot, new object[] { eco });
                typeof(SoloBotController).GetMethod("PursueInvestment", flags).Invoke(bot, new object[] { eco, tc });
                Check(academy.IsResearchQueued(age.key) && eco.food == 0 && eco.wood == 0 && eco.gold == 0,
                    team + " queues the next age through the bot host path with the exact normal cost.");
                Check(Keeps(military), team + " stops reserving after research is already paid and queued.");
                foreach (var building in new[] { observatory, academy })
                {
                    FogOfWarManager.UnregisterBuilding(building);
                    UnityEngine.Object.DestroyImmediate(building.gameObject);
                }
            }
            FogOfWarManager.UnregisterBuilding(tc);
        }
        finally
        {
            foreach (var unit in units) FogOfWarManager.UnregisterUnit(unit);
            foreach (var building in new List<Building>(FogOfWarManager.RegisteredBuildings)) if (building != null && building.gameObject.scene == scene) FogOfWarManager.UnregisterBuilding(building);
            foreach (var resource in new List<ResourceNode>(FogOfWarManager.RegisteredResources)) if (resource != null && resource.gameObject.scene == scene) FogOfWarManager.UnregisterResource(resource);
            if (existing != null) { existing.player1Economy = p1; existing.player2Economy = p2; }
            EditorSceneManager.CloseScene(scene, true); SceneManager.SetActiveScene(previous);
        }
    }
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
}
#endif
