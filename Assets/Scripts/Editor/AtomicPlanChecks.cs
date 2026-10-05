using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AtomicPlanChecks
{
    [MenuItem("Tools/CSE377/Checks/Atomic Plan Legality")]
    public static void Run()
    {
        if (Application.isPlaying || FogOfWarManager.RegisteredUnits.Count != 0 || FogOfWarManager.RegisteredBuildings.Count != 0)
            throw new InvalidOperationException("Run outside Play Mode with no generated world.");
        var previous = SceneManager.GetActiveScene();
        var existingEconomy = UnityEngine.Object.FindAnyObjectByType<PlayerEconomy>();
        var previousP1 = existingEconomy != null ? existingEconomy.player1Economy : null;
        var previousP2 = existingEconomy != null ? existingEconomy.player2Economy : null;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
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
            target.garrisonedIn = null;
            Check(OperationService.TargetBlock(caster, def, target, def.paramMin) == null, "Available friendly target must pass common rule.");
            caster.garrisonedIn = tc.buildingId;
            Check(OperationService.NearestAdept("Player1", target.transform.position, "ADD") == null
                && !GameActionValidator.ValidatePlan(plan.actions, null, "Player1").AllValid, "Garrison caster cannot be selected by either path.");
            caster.garrisonedIn = null;
            var move = new ActionData { actionType = "MOVE_GROUP", unitIds = new List<string> { target.name }, targetTile = Vector2Int.zero };
            Check(!GameActionValidator.ValidatePlan(new List<ActionData> { move }, null, "Player1").AllValid, "GameObject alias must not pass exact-ID execution contract.");
            Check(!GameActionValidator.ValidatePlan(new List<ActionData> { null }, null, "Player1").AllValid, "Null action fails closed.");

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
                if (building != null && building.gameObject.scene == scene) FogOfWarManager.UnregisterBuilding(building);
            SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
}
