using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>OV-04 farm rules that need no scene: data, legacy renewable yield, re-sowable field, worker slots, ownership.</summary>
public static class FarmChecks
{
    [MenuItem("Tools/CSE377/Checks/Farm")]
    public static string Run()
    {
        var failures = new List<string>();
        void Check(bool ok, string what) { if (!ok) failures.Add(what); }

        var def = GameData.GetBuilding(BuildingType.Farm);
        Check(def.name == "Farm" && !def.renewableFood && def.foodCapacity == 300 && def.reseedWood == 30 && Mathf.Approximately(def.reseedSeconds, 8f) && def.maxGatherers == 2 && Mathf.Approximately(def.gatherYield, 0.75f) && def.cost.wood == 60, "buildings.json Farm data");

        var go = new GameObject("FarmCheck");
        var node = go.AddComponent<ResourceNode>();
        node.renewable = true; node.maxGatherers = def.maxGatherers; node.gatherYield = def.gatherYield; node.ownerTeam = "Player1";
        int total = 0;
        for (int i = 0; i < 400; i++) total += node.Gather(2);
        Check(!node.IsDepleted && total == 600, $"renewable farm yields 75% forever (got {total}, want 600)");
        Check(node.UsableBy("Player1") && !node.UsableBy("Player2"), "farm is worked only by its owner");

        var fieldGo = new GameObject("FieldCheck");
        var sown = fieldGo.AddComponent<ResourceNode>();
        sown.ownerTeam = "Player1"; sown.gatherYield = 1f; sown.maxAmount = sown.amountRemaining = 5; sown.reseedWood = def.reseedWood; sown.reseedSeconds = def.reseedSeconds;
        Check(sown.Gather(4) == 4 && sown.Gather(4) == 1 && sown.amountRemaining == 0 && !sown.IsDepleted && fieldGo.activeSelf,
            "a field empties but stays a node (never deactivated)");
        if (PlayerEconomy.Instance == null) Check(sown.Gather(4) == 0 && sown.sowEnd == 0f, "an empty field without an economy is not re-sown");
        if (Time.time > 0.01f)
        {
            sown.sowEnd = Time.time + 1f;
            Check(sown.Gather(4) == 0, "a field yields nothing while sowing");
            sown.sowEnd = Time.time * 0.5f;
            Check(sown.Gather(4) == 4 && sown.amountRemaining == 1 && sown.sowEnd == 0f, "a sown field refills to its capacity");
        }
        Object.DestroyImmediate(fieldGo);

        var workers = new WorkerUnit[3];
        for (int i = 0; i < 3; i++) workers[i] = new GameObject("W" + i).AddComponent<WorkerUnit>();
        Check(node.TryOccupy(workers[0]) && node.TryOccupy(workers[1]), "two workers fit");
        Check(!node.TryOccupy(workers[2]) && node.IsFull, "third worker is turned away");
        Check(node.GathererCount == def.maxGatherers, "reported gatherer count matches the occupied slots");
        Check(node.TryOccupy(workers[0]), "an occupant keeps its slot");

        var wild = new GameObject("Wild").AddComponent<ResourceNode>();
        wild.amountRemaining = 4;
        Check(wild.Gather(3) == 3 && wild.Gather(3) == 1 && wild.IsDepleted && wild.UsableBy("Player2"), "wild node still depletes and is open to everyone");

        // Awake (which builds the field) only runs in Play Mode.
        var a = Application.isPlaying ? Building.Create(BuildingType.Farm, "Player1", Vector3.zero) : null;
        var b = Application.isPlaying ? Building.Create(BuildingType.Farm, "Player2", new Vector3(10f, 0f, 0f)) : null;
        if (a != null)
        try
        {
            Check(a is Farm fa && fa.Field != null && fa.Field.resourceType == ResourceType.Food && fa.Field.IsField && fa.Field.amountRemaining == 300 && fa.Field.ownerTeam == "Player1" && fa.Field.maxGatherers == 2,
                "a finished Farm carries its re-sowable field");
            Check(a.name != b.name && a.name.Contains("Farm"), "every farm field has its own node name (gather orders find nodes by name)");
            Check(b is Farm fb && !fb.Field.UsableBy("Player1"), "an enemy farm is not workable by the other team");
        }
        finally { Object.DestroyImmediate(a.gameObject); Object.DestroyImmediate(b.gameObject); }

        CheckCommandTargets(node, workers[0], failures);

        foreach (var w in workers) Object.DestroyImmediate(w.gameObject);
        Object.DestroyImmediate(go);
        // the wild node deactivated itself on depletion; DestroyImmediate works on inactive objects too
        Object.DestroyImmediate(wild.gameObject);
        return failures.Count == 0 ? "FarmChecks PASS" : "FarmChecks FAIL: " + string.Join("; ", failures);
    }

    private static void CheckCommandTargets(ResourceNode field, WorkerUnit worker, List<string> failures)
    {
        void Check(bool ok, string what) { if (!ok) failures.Add(what); }
        var farm = field.gameObject.AddComponent<Farm>();
        farm.buildingType = BuildingType.Farm;
        farm.teamId = "Player1";
        farm.currentHealth = 100;
        typeof(Farm).GetField("<Field>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SetValue(farm, field);
        worker.unitId = "FarmCheckWorker";
        worker.teamId = "Player1";
        worker.currentHealth = 30;
        field.amountRemaining = 0; // An empty renewable/re-sowable field remains a valid assignment.
        field.sowEnd = Time.time + 5f;
        Check(field.SowingSecondsLeft > 4f && field.SowingSecondsLeft <= 5f, "remaining sowing time is read from host clock");
        field.sowEnd = 0f;
        Check(field.SowingSecondsLeft == 0f, "finished or absent sowing never reports negative time");
        var commandObject = new GameObject("FarmCommandCheck");
        var commands = commandObject.AddComponent<NetworkedActionRequest>();
        var bridgeObject = new GameObject("FarmSnapshotCheck");
        var bridge = bridgeObject.AddComponent<UnityLiveStateBridge>();
        var known = typeof(NetworkedActionRequest).GetMethod("KnownResourceAt", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var wild = new GameObject("FarmCommandWild").AddComponent<ResourceNode>();
        wild.amountRemaining = 10;
        FogOfWarManager.RegisterBuilding(farm);
        FogOfWarManager.RegisterUnit(worker);
        FogOfWarManager.RegisterResource(wild);
        ResourceNode At(string team) => (ResourceNode)known.Invoke(null, new object[] { team, farm.transform.position });
        try
        {
            field.sowEnd = Time.time + 3f;
            var snapshot = (List<UnityLiveStateBridge.LiveBuildingDto>)typeof(UnityLiveStateBridge)
                .GetMethod("BuildLiveBuildingDtos", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(bridge, new object[] { "Player1" });
            var ownField = snapshot.Find(x => x.building_name == farm.name && x.team_id == "Player1");
            Check(ownField != null && ownField.field_food == 0 && ownField.field_sowing_seconds > 2f && ownField.field_slots_free == 0,
                "own-field snapshot carries actual food, sowing and occupied slots");
            field.sowEnd = 0f;
            Check(commands.ExecuteHostGatherValidation("Player1", worker.unitId, field.name) && worker.TargetResource == field,
                "host gather resolves an own finished field by name, including an empty field");
            Check(At("Player1") == field && At("Player2") != field, "AI position lookup resolves only the owner's farm");
            NetworkedActionRequest.OrderAt(worker, farm.transform.position, farm.transform.position);
            Check(worker.TargetResource == field, "AI order assigns a worker to its field");
            farm.IsUnderConstruction = true;
            Check(!commands.ExecuteHostGatherValidation("Player1", worker.unitId, field.name) && At("Player1") != field,
                "an unfinished field is not harvestable");
            farm.IsUnderConstruction = false;
            farm.currentHealth = 0;
            Check(!commands.ExecuteHostGatherValidation("Player1", worker.unitId, field.name) && At("Player1") != field,
                "a destroyed field is not harvestable");
            farm.currentHealth = 100;
            farm.teamId = "Player2";
            Check(!commands.ExecuteHostGatherValidation("Player1", worker.unitId, field.name) && worker.TargetResource == field,
                "enemy-farm rejection preserves the existing worker order");
            farm.teamId = "Player1";
            worker.garrisonedIn = "FixtureTC";
            Check(!commands.ExecuteHostGatherValidation("Player1", worker.unitId, field.name), "garrisoned worker cannot gather");
            worker.garrisonedIn = null;
            Check(commands.ExecuteHostGatherValidation("Player1", worker.unitId, wild.name) && worker.TargetResource == wild,
                "wild resource name lookup still works");
            Check(!commands.ExecuteHostGatherValidation("Player2", worker.unitId, wild.name) && worker.TargetResource == wild,
                "another player cannot replace the worker's gather order");
        }
        finally
        {
            FogOfWarManager.UnregisterBuilding(farm);
            FogOfWarManager.UnregisterUnit(worker);
            Object.DestroyImmediate(wild.gameObject);
            Object.DestroyImmediate(commandObject);
            Object.DestroyImmediate(bridgeObject);
        }
    }
}
