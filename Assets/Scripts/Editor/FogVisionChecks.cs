#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

/// <summary>FOG-02a: vision sources follow garrison/construction and fog owns hidden-unit renderers. Run in a solo match.</summary>
public static class FogVisionChecks
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static string Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Run inside a running solo match.");
        var fog = FogOfWarManager.Instance;
        var home = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player1");
        var enemy = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player2");
        // Next to the enemy base: no Player1 source sees it at match start.
        Vector3 spot = enemy.transform.position + (home.transform.position - enemy.transform.position).normalized * 7f;
        var grid = typeof(FogOfWarManager).GetField("player1Fog", Any).GetValue(fog);
        var update = typeof(FogOfWarManager).GetMethod("UpdateFogForTeam", Any);
        var apply = typeof(FogOfWarManager).GetMethod("ApplyEntityVisibility", Any);
        var dirty = typeof(FogOfWarManager).GetField("fogDirty", Any);
        bool Sees() { update.Invoke(fog, new[] { "Player1", grid }); return fog.IsTileVisible("Player1", spot); }

        Unit scout = null, raider = null; Building site = null;
        try
        {
            Check(!Sees(), "Fixture spot starts unseen by Player1");
            scout = Unit.Create(UnitType.Scout, "Player1", spot); FogOfWarManager.RegisterUnit(scout);
            Check(Sees(), "Own scout grants vision");
            scout.SetGarrisoned("fog02-shelter");
            Check(!Sees(), "Garrisoned unit grants no vision");
            scout.SetGarrisoned(null);
            Check(Sees(), "Unloaded unit grants vision again");
            dirty.SetValue(fog, false); FogOfWarManager.UnregisterUnit(scout);
            Check((bool)dirty.GetValue(fog), "Losing a vision source marks fog dirty");
            Check(!Sees(), "Removed unit stops granting vision");

            site = Building.Create(BuildingType.House, "Player1", spot, "fog02-site", underConstruction: true);
            FogOfWarManager.RegisterBuilding(site);
            Check(!Sees(), "Construction site grants no vision");
            site.IsUnderConstruction = false;
            Check(Sees(), "Finished building grants vision");
            FogOfWarManager.UnregisterBuilding(site);
            Check(!Sees(), "Fixture spot unseen again");

            raider = Unit.Create(UnitType.Spearman, "Player2", spot); FogOfWarManager.RegisterUnit(raider);
            raider.SetGarrisoned("fog02-shelter");
            raider.SetGarrisoned(null, spot + Vector3.right);
            Check(raider.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled), "Hidden enemy leaving a garrison stays undrawn");
            Check(raider.GetComponentsInChildren<Collider>(true).All(c => c.enabled), "Unloaded enemy collider restored for host logic");
            var own = Unit.Create(UnitType.Spearman, "Player1", home.transform.position); FogOfWarManager.RegisterUnit(own);
            own.SetGarrisoned("fog02-shelter");
            apply.Invoke(fog, null);
            Check(own.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled), "Fog keeps own garrisoned unit undrawn");
            FogOfWarManager.UnregisterUnit(own); UnityEngine.Object.DestroyImmediate(own.gameObject);
            Debug.Log("[FogVisionChecks] PASS");
            return "PASS";
        }
        finally
        {
            foreach (var u in new[] { scout, raider }) if (u != null) { FogOfWarManager.UnregisterUnit(u); UnityEngine.Object.DestroyImmediate(u.gameObject); }
            if (site != null) { FogOfWarManager.UnregisterBuilding(site); UnityEngine.Object.DestroyImmediate(site.gameObject); }
            update.Invoke(fog, new[] { "Player1", grid });
        }
    }

    private static void Check(bool ok, string name) { if (!ok) throw new Exception("[FogVisionChecks] FAIL " + name); }
}
#endif
