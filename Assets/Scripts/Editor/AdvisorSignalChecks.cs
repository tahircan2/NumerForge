#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>LLM-T2.1/T2.2: the adviser's outcome events and derived signals use only what Player1 saw.
/// Run in a fresh solo match without a bot (StartSoloMatch(false)); it adds kills and a lost House to that match and
/// leaves Player1 in ENEMY_ARMY_DESTROYED for enemyArmyDestroyedSeconds.</summary>
public static class AdvisorSignalChecks
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static string Run()
    {
        string phases = PhaseRules();
        string hints = HintRules();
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
        var signals = typeof(ProactiveAlertService).GetMethod("UpdateSignals", Any);
        void Tick()
        {
            updateFog.Invoke(fog, new[] { "Player1", grid });
            updateSeen.Invoke(fog, new object[] { "Player1", fog.LastSeenUnits("Player1") });
            outcomes.Invoke(alerts, new object[] { "Player1" });
            signals.Invoke(alerts, new object[] { "Player1" });
        }
        int Events(string type) => Regex.Matches(alerts.ToJson("Player1"), "\"event_type\":\"" + type + "\"").Count;
        int Known() => ProactiveAlertService.KnownEnemyArmy("Player1");
        var sig = alerts.SignalsFor("Player1");
        var team = ((IDictionary)typeof(ProactiveAlertService).GetField("teams", Any).GetValue(alerts))["Player1"];
        void SetTeam(string field, float value) => team.GetType().GetField(field).SetValue(team, value);

        var eco2 = PlayerEconomy.Instance.GetEconomy("Player2");
        int pop2 = eco2.currentPopulation;
        var made = new List<Unit>();
        Unit Spawn(UnitType type, string side) { var u = Unit.Create(type, side, spot); FogOfWarManager.RegisterUnit(u); made.Add(u); return u; }
        try
        {
            Tick();
            Check(!fog.IsTileVisible("Player1", spot), "Fixture spot starts unseen by Player1");
            Check(Known() == 0 && sig.known_enemy_army == 0 && sig.army_ratio == -1f, "Fresh match: Player1 knows no enemy soldiers");
            string phase0 = sig.phase;
            Check(phase0 == "EARLY_ECONOMY" || phase0 == "EXPAND", "Fresh match phase is economic: " + phase0);

            int lost = Events("BUILDING_LOST");
            var house = Building.Create(BuildingType.House, "Player1", spot + Vector3.right * 6f, "t21-house");
            FogOfWarManager.RegisterBuilding(house);
            house.TakeDamage(999999);
            Tick();
            Check(Events("BUILDING_LOST") == lost + 1, "BUILDING_LOST raised for the owner");
            Check(sig.phase == "UNDER_ATTACK", "A lost building puts the phase under attack");
            SetTeam("threatAt", float.NegativeInfinity);
            Tick();
            Check(sig.phase == phase0, "Phase returns once the threat window passed");

            string Hint() { var h = SoloBotController.PlayerSituation("Player1", out int th, out int ea);
                return AiCommanderPanel.RulePosture(h, th, ea, out float m) + $" {m:0.000} {ea} {h.seenEnemies.Length}"; }
            string hint0 = Hint();
            var raiders = new[] { Spawn(UnitType.Spearman, "Player2"), Spawn(UnitType.Archer, "Player2"), Spawn(UnitType.Spearman, "Player2"), Spawn(UnitType.Cavalry, "Player2") };
            Tick();
            Check(Known() == 0 && sig.known_enemy_army == 0 && sig.army_ratio == -1f && sig.phase == phase0,
                "Hidden enemy army stays out of the known army, army_ratio and phase");
            Check(Hint() == hint0, "Hidden enemy army leaves the Laya hint input unchanged (VisibilityService): " + Hint());
            var scout = Spawn(UnitType.Scout, "Player1");
            Tick();
            float ratio = (float)Math.Round(sig.own_army / 5.0, 2);
            Check(Known() == 5 && sig.known_enemy_army == 5 && sig.army_ratio == ratio, "Seen enemy army counts by population (1+1+1+2)");
            SoloBotController.PlayerSituation("Player1", out _, out int seenArmy);
            Check(seenArmy == 4, "Seen enemy soldiers reach the hint input: " + seenArmy);
            FogOfWarManager.UnregisterUnit(scout);
            Tick();
            Check(sig.known_enemy_army == 5 && sig.army_ratio == ratio, "Remembered enemy army still counts out of sight");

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
            Check(sig.phase == "ENEMY_ARMY_DESTROYED" && sig.army_ratio == -1f, "Phase ENEMY_ARMY_DESTROYED after the kill");

            int won = Events("BATTLE_WON");
            SetTeam("lastDeath", Time.time - GameData.Constants.advisor.battleQuietSeconds - 1f);
            Tick();
            Check(Events("BATTLE_WON") == won + 1, "BATTLE_WON after the quiet period (3 kills, 0 lost)");
            Check(alerts.ToJson("Player1").Contains("the enemy lost 3 units, you lost 0"), "Battle event carries both loss counts");

            string result = $"PASS outcomes (lost, destroyed, won), fog boundary, {phases}, {hints}; income={sig.income_per_min}/min surplus=[{string.Join(",", sig.resource_surplus)}]";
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

    // LLM-LAYA-TOGGLE A12: decision rule (margin 1.10) and the five source labels.
    private static string HintRules()
    {
        static string L(string p) => UiText.Translate(GameData.GetBotPosture(p)?.label ?? p);
        string H(float margin, string laya, string reason = null, int labels = 0) => AiCommanderPanel.HintLine("Boom", margin, laya, reason, labels);
        string rule = $"Hızlı öneri — kural tablosu: {L("Boom")} ";
        Check(H(2f, "Boom") == $"Hızlı öneri — Laya: {L("Boom")}", "Laya = rule shows Laya");
        Check(H(1.09f, "Rush") == $"Hızlı öneri — Laya: {L("Rush")}", "Disagreement under margin 1.10 shows Laya");
        Check(H(AiCommanderPanel.LayaOverrideMargin, "Rush") == rule + $"(Laya düzeltildi: Laya {L("Rush")} dedi)", "Margin 1.10 corrects Laya");
        Check(H(9f, "", "turkish") == rule + "(Laya yalnız İngilizce soruda çalışır)", "Turkish question label");
        Check(H(9f, null, "unavailable") == rule + "(Laya yok)", "No Laya label");
        Check(H(9f, null, "not_fitted", 37) == rule + "(Laya henüz öğrenmedi: 37/200 etiket)", "Unfitted Laya label");
        string best = SoloBotController.PostureMargin(new[] { "Boom", "Rush", "Tech" }, n => n == "Tech" ? 1f : 2f, out float m);
        Check(best == "Boom" && m == 1f, "Margin: first highest wins, tie gives 1.0");
        return "hint rules 7/7";
    }

    // Pure rule table: first match wins.
    private static string PhaseRules()
    {
        var c = GameData.Constants.advisor;
        string P(bool attack, bool destroyed, int known, float ratio, int workers) => ProactiveAlertService.Phase(attack, destroyed, known, ratio, workers, c);
        int rich = c.earlyEconomyWorkers;
        Check(P(true, true, 0, -1f, rich) == "UNDER_ATTACK", "Threat beats everything");
        Check(P(false, true, 0, -1f, rich) == "ENEMY_ARMY_DESTROYED", "Destroyed army with none known");
        Check(P(false, true, 2, 9f, rich) == "ARMY_ADVANTAGE", "Enemy soldiers seen again end ENEMY_ARMY_DESTROYED");
        Check(P(false, false, 0, -1f, rich) == "EXPAND", "No enemy ever seen is not a destroyed army");
        Check(P(false, false, 4, c.armyAdvantageRatio, rich) == "ARMY_ADVANTAGE", "Advantage at the ratio threshold");
        Check(P(false, false, 4, c.armyAdvantageRatio - 0.01f, rich) == "EXPAND", "Below the ratio no advantage");
        Check(P(false, false, 4, 1f, rich - 1) == "EARLY_ECONOMY", "Few workers is early economy");
        return "phase rules 7/7";
    }

    private static void Check(bool ok, string name) { if (!ok) throw new Exception("[AdvisorSignalChecks] FAIL " + name); }
}
#endif
