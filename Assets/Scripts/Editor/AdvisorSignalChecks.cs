#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>LLM-T2.1/T2.2: the adviser's outcome events and derived signals use only what Player1 saw.
/// Run in a fresh solo match without a bot (StartSoloMatch(false)); it adds kills and a lost House to that match.</summary>
public static class AdvisorSignalChecks
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static string Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Run inside a running solo match.");
        var fog = FogOfWarManager.Instance;
        var alerts = ProactiveAlertService.Instance;
        var home = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player1");
        var enemy = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player2");
        // Next to the enemy base: no Player1 source sees it at match start.
        Vector3 spot = enemy.transform.position + (home.transform.position - enemy.transform.position).normalized * 7f;
        var grid = typeof(FogOfWarManager).GetField("player1Fog", Any).GetValue(fog);
        var updateFog = typeof(FogOfWarManager).GetMethod("UpdateFogForTeam", Any);
        var updateSeen = typeof(FogOfWarManager).GetMethod("UpdateSeenUnits", Any);
        var outcomes = typeof(ProactiveAlertService).GetMethod("CheckOutcomes", Any);
        void Tick()
        {
            updateFog.Invoke(fog, new[] { "Player1", grid });
            updateSeen.Invoke(fog, new object[] { "Player1", fog.LastSeenUnits("Player1") });
            outcomes.Invoke(alerts, new object[] { "Player1" });
        }
        int Events(string type) => Regex.Matches(alerts.ToJson("Player1"), "\"event_type\":\"" + type + "\"").Count;
        int Known() => ProactiveAlertService.KnownEnemyArmy("Player1");

        var eco2 = PlayerEconomy.Instance.GetEconomy("Player2");
        int pop2 = eco2.currentPopulation;
        var made = new List<Unit>();
        Unit Spawn(UnitType type, string team) { var u = Unit.Create(type, team, spot); FogOfWarManager.RegisterUnit(u); made.Add(u); return u; }
        try
        {
            Tick();
            Check(!fog.IsTileVisible("Player1", spot), "Fixture spot starts unseen by Player1");
            Check(Known() == 0, "Fresh match: Player1 knows no enemy soldiers");
            var raiders = new[] { Spawn(UnitType.Spearman, "Player2"), Spawn(UnitType.Archer, "Player2"), Spawn(UnitType.Spearman, "Player2"), Spawn(UnitType.Cavalry, "Player2") };
            Tick();
            Check(Known() == 0, "Hidden enemy army stays out of the known army");
            var scout = Spawn(UnitType.Scout, "Player1");
            Tick();
            Check(Known() == 5, "Seen enemy army counts by population (1+1+1+2)");
            FogOfWarManager.UnregisterUnit(scout);
            Tick();
            Check(Known() == 5, "Remembered enemy army still counts out of sight");

            int destroyed = Events("ENEMY_ARMY_DESTROYED");
            raiders[3].TakeDamage(99999);
            Tick();
            Check(Known() == 5 && Events("ENEMY_ARMY_DESTROYED") == destroyed, "Unseen death without a Player1 kill changes nothing");

            FogOfWarManager.RegisterUnit(scout);
            Tick();
            Check(Known() == 3, "Seeing where the Cavalry died forgets it");
            Check(Events("ENEMY_ARMY_DESTROYED") == destroyed, "Forgetting without a kill raises no outcome");
            for (int i = 0; i < 3; i++) raiders[i].TakeDamage(99999, scout);
            Tick();
            Check(Known() == 0, "Enemy soldiers killed in view are forgotten");
            Check(Events("ENEMY_ARMY_DESTROYED") == destroyed + 1, "ENEMY_ARMY_DESTROYED raised once the known army is killed");

            int won = Events("BATTLE_WON");
            var team = ((IDictionary)typeof(ProactiveAlertService).GetField("teams", Any).GetValue(alerts))["Player1"];
            team.GetType().GetField("lastDeath").SetValue(team, Time.time - GameData.Constants.advisor.battleQuietSeconds - 1f);
            Tick();
            Check(Events("BATTLE_WON") == won + 1, "BATTLE_WON after the quiet period (3 kills, 0 lost)");
            Check(alerts.ToJson("Player1").Contains("the enemy lost 3 units, you lost 0"), "Battle event carries both loss counts");

            int lost = Events("BUILDING_LOST");
            var house = Building.Create(BuildingType.House, "Player1", spot + Vector3.right * 6f, "t21-house");
            FogOfWarManager.RegisterBuilding(house);
            house.TakeDamage(999999);
            Check(Events("BUILDING_LOST") == lost + 1, "BUILDING_LOST raised for the owner");

            string result = $"PASS outcomes (destroyed, won, building lost) json={alerts.ToJson("Player1").Length}B";
            Debug.Log("[AdvisorSignalChecks] " + result);
            return result;
        }
        finally
        {
            foreach (var u in made)
            {
                fog.LastSeenUnits("Player1").Remove(u);
                if (u == null) continue;
                FogOfWarManager.UnregisterUnit(u);
                UnityEngine.Object.DestroyImmediate(u.gameObject);
            }
            eco2.currentPopulation = pop2;
            updateFog.Invoke(fog, new[] { "Player1", grid });
        }
    }

    private static void Check(bool ok, string name) { if (!ok) throw new Exception("[AdvisorSignalChecks] FAIL " + name); }
}
#endif
