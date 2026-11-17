using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>OV-05 defense rules that need no scene: data, and (Play Mode only) the real Tower/Wall components.</summary>
public static class DefenseChecks
{
    [MenuItem("Tools/CSE377/Checks/Defenses")]
    public static string Run()
    {
        var failures = new List<string>();
        void Check(bool ok, string what) { if (!ok) failures.Add(what); }

        var tower = GameData.GetBuilding(BuildingType.Tower);
        Check(tower.name == "Tower" && tower.minAge == 2 && tower.footprintTiles == 2 && tower.arrowDamage == 10 && tower.arrowRange == 10f
            && tower.arrowsPerGarrisoned == 1 && tower.garrisonCapacity == 3 && tower.cost.wood == 100 && tower.cost.gold == 50, "buildings.json Tower data");
        var wall = GameData.GetBuilding(BuildingType.Wall);
        Check(wall.name == "Wall" && wall.minAge == 1 && wall.footprintTiles == 1 && wall.cost.wood == 8 && wall.hp == 220, "buildings.json Wall data");
        foreach (var d in GameData.BotProfiles.difficulties)
            Check(d.maxTowers == (d.name == "Hard" ? 1 : 0), $"maxTowers of {d.name} (Hard builds one tower since 2026-11-18)");

        if (Application.isPlaying)
        {
            var t = Building.Create(BuildingType.Tower, "Player1", new Vector3(0f, 0f, 0f));
            var w = Building.Create(BuildingType.Wall, "Player1", new Vector3(10f, 0f, 0f));
            try
            {
                Check(t is Tower && t is GarrisonBuilding && t.maxHealth == tower.hp && w.maxHealth == wall.hp && w.GetType() == typeof(Building), "Create gives a Tower and a plain Wall with data HP");
                Check(Building.FootprintBounds(BuildingType.Wall, Vector3.zero).size.x > 0f, "wall footprint is one cell");
            }
            finally { Object.DestroyImmediate(t.gameObject); Object.DestroyImmediate(w.gameObject); }
        }
        return failures.Count == 0 ? "DefenseChecks PASS" : "DefenseChecks FAIL: " + string.Join("; ", failures);
    }
}
