using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>OV-04 farm rules that need no scene: data, renewable yield, worker slots, ownership.</summary>
public static class FarmChecks
{
    [MenuItem("Tools/CSE377/Checks/Farm")]
    public static string Run()
    {
        var failures = new List<string>();
        void Check(bool ok, string what) { if (!ok) failures.Add(what); }

        var def = GameData.GetBuilding(BuildingType.Farm);
        Check(def.name == "Farm" && def.renewableFood && def.maxGatherers == 2 && Mathf.Approximately(def.gatherYield, 0.75f) && def.cost.wood == 60, "buildings.json Farm data");

        var go = new GameObject("FarmCheck");
        var node = go.AddComponent<ResourceNode>();
        node.renewable = true; node.maxGatherers = def.maxGatherers; node.gatherYield = def.gatherYield; node.ownerTeam = "Player1";
        int total = 0;
        for (int i = 0; i < 400; i++) total += node.Gather(2);
        Check(!node.IsDepleted && total == 600, $"renewable farm yields 75% forever (got {total}, want 600)");
        Check(node.UsableBy("Player1") && !node.UsableBy("Player2"), "farm is worked only by its owner");

        var workers = new WorkerUnit[3];
        for (int i = 0; i < 3; i++) workers[i] = new GameObject("W" + i).AddComponent<WorkerUnit>();
        Check(node.TryOccupy(workers[0]) && node.TryOccupy(workers[1]), "two workers fit");
        Check(!node.TryOccupy(workers[2]) && node.IsFull, "third worker is turned away");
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
            Check(a is Farm fa && fa.Field != null && fa.Field.resourceType == ResourceType.Food && fa.Field.renewable && fa.Field.ownerTeam == "Player1" && fa.Field.maxGatherers == 2,
                "a finished Farm carries its renewable field");
            Check(a.name != b.name && a.name.Contains("Farm"), "every farm field has its own node name (gather orders find nodes by name)");
            Check(b is Farm fb && !fb.Field.UsableBy("Player1"), "an enemy farm is not workable by the other team");
        }
        finally { Object.DestroyImmediate(a.gameObject); Object.DestroyImmediate(b.gameObject); }

        foreach (var w in workers) Object.DestroyImmediate(w.gameObject);
        Object.DestroyImmediate(go);
        // the wild node deactivated itself on depletion; DestroyImmediate works on inactive objects too
        Object.DestroyImmediate(wild.gameObject);
        return failures.Count == 0 ? "FarmChecks PASS" : "FarmChecks FAIL: " + string.Join("; ", failures);
    }
}
