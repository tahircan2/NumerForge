#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class PlayerInformationChecks
{
    [MenuItem("NumerForge/Checks/Truthful player information")]
    public static void Run()
    {
        if (Application.isPlaying || FogOfWarManager.RegisteredUnits.Count != 0 || (GridManager.Instance != null && GridManager.Instance.Context != null))
            throw new InvalidOperationException("Run outside Play Mode with no generated world.");
        var previous = SceneManager.GetActiveScene();
        var existingEco = UnityEngine.Object.FindAnyObjectByType<PlayerEconomy>();
        var existingGrid = GridManager.Instance;
        var previousContext = existingGrid != null ? existingGrid.Context : null;
        var p1 = existingEco != null ? existingEco.player1Economy : null;
        var p2 = existingEco != null ? existingEco.player2Economy : null;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var units = new List<Unit>();
        try
        {
            PlayerEconomy.Instance.player1Economy = TeamEconomyData.CreateStarting();
            PlayerEconomy.Instance.player2Economy = TeamEconomyData.CreateStarting();
            var eco = PlayerEconomy.Instance.GetEconomy("Player1");
            eco.currentAge = 3; eco.numberEssence = 10000;
            var grid = existingGrid != null ? existingGrid : new GameObject("InformationGrid").AddComponent<GridManager>();
            var context = new MapRuntimeContext(MatchMapConfig.CreateDefaultSmall1v1());
            context.ContestedCenterBounds = context.PlayableBounds;
            typeof(GridManager).GetProperty("Context").GetSetMethod(true).Invoke(grid, new object[] { context });
            var weather = new GameObject("InformationWeather").AddComponent<WeatherManager>();
            weather.timerRemaining = GameData.Constants.weatherTransitionSeconds + 1;
            Unit Make(string id, UnitType type, Vector3 pos, string team = "Player1")
            {
                var unit = new GameObject(id).AddComponent<Unit>(); unit.unitId = id; unit.unitType = type;
                unit.teamId = team; unit.currentHealth = unit.maxHealth = 100; unit.transform.position = pos;
                FogOfWarManager.RegisterUnit(unit); units.Add(unit); return unit;
            }
            var first = Make("info-first", UnitType.NumericAdept, Vector3.zero);
            var second = Make("info-second", UnitType.NumericAdept, Vector3.right);
            var target = Make("info-target", UnitType.Spearman, Vector3.zero);
            var hidden = Make("info-hidden", UnitType.Spearman, Vector3.zero, "Player2");
            var panel = new GameObject("InformationPanel").AddComponent<AiCommanderPanel>();
            var action = new ActionData { actionType = "CAST_OPERATION", operationType = "ADD", operationValue = 1, targetUnitId = target.unitId, description = "free (untrusted model claim)" };
            var def = GameData.GetOperation("ADD");
            int clearCost = OperationService.EffectiveCost(first, def);
            foreach (var kind in new[] { WeatherType.Clear, WeatherType.Heatwave })
            {
                weather.currentWeather = kind;
                string display = panel.CalculateActionCostDisplay(action);
                Check(display.Contains($"{OperationService.EffectiveCost(first, def)} Essence") && display.Contains(first.unitId), "Effective weather cost and current caster");
                Check(display.Contains("estimate") && display.Contains("host rechecks"), "Honest current-state estimate");
            }
            Check(OperationService.EffectiveCost(first, def) != clearCost, "Fixture actually exercises non-neutral weather cost");
            var root = new GameObject("CostRow", typeof(RectTransform));
            TMP_Text label = UiTheme.Text(root, "Text", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 16, Color.white, "");
            var rows = (IList)typeof(AiCommanderPanel).GetField("costRows", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
            rows.Add((label, action, "", ""));
            var refresh = typeof(AiCommanderPanel).GetMethod("RefreshCostRows", BindingFlags.Instance | BindingFlags.NonPublic);
            weather.currentWeather = WeatherType.Clear; refresh.Invoke(panel, null); string before = label.text;
            weather.currentWeather = WeatherType.Heatwave; refresh.Invoke(panel, null);
            Check(label.text != before && label.text.Contains($"{OperationService.EffectiveCost(first, def)} Essence"), "Existing approval row refreshes with weather");
            var reserved = new HashSet<(Unit, string)> { (first, "ADD") };
            Check(OperationService.NearestAdept("Player1", target.transform.position, "ADD", reserved) == second, "Repeated casts share validator selector");
            var calculate = typeof(AiCommanderPanel).GetMethod("CalculateActionCostDisplay", BindingFlags.Instance | BindingFlags.NonPublic);
            string next = (string)calculate.Invoke(panel, new object[] { action, reserved });
            Check(next.Contains(second.unitId) && reserved.Contains((second, "ADD")), "Preview reserves candidate without gameplay mutation");
            action.operationType = "SUBTRACT"; action.targetUnitId = hidden.unitId;
            Check(panel.CalculateActionCostDisplay(action) == "Current cost: unknown • target unavailable • host rechecks", "Hidden target gives no candidate/position inference");
            action.targetUnitId = "missing";
            Check(panel.CalculateActionCostDisplay(action).Contains("unknown"), "Missing target unknown");
            bool languageExisted=PlayerPrefs.HasKey("set.language"); int oldLanguage=PlayerPrefs.GetInt("set.language");
            try
            {
                foreach(int language in new[]{0,1})
                {
                    PlayerPrefs.SetInt("set.language",language);
                    string explanation = MatchScoreboardUI.TelemetryExplanation("test");
                    var culture=System.Globalization.CultureInfo.InvariantCulture;
                    Check(explanation.Contains("V:5="+GameData.ValueMultiplier(5).ToString("0.##",culture)+"x")
                        && explanation.Contains("+"+GameData.Constants.obeliskEssenceAmount)
                        && explanation.Contains(GameData.Constants.obeliskEssenceIntervalSeconds.ToString("0.#",culture)), "Bilingual SSOT teaching values");
                }
            }
            finally { if(languageExisted) PlayerPrefs.SetInt("set.language",oldLanguage); else PlayerPrefs.DeleteKey("set.language"); }
            UnityEngine.Debug.Log("[PlayerInformationChecks] PASS");
        }
        finally
        {
            foreach (var unit in units) { OperationService.ApplyCooldownSnapshot(unit, null); FogOfWarManager.UnregisterUnit(unit); }
            if (existingGrid != null) typeof(GridManager).GetProperty("Context").GetSetMethod(true).Invoke(existingGrid, new object[] { previousContext });
            EditorSceneManager.CloseScene(scene, true); SceneManager.SetActiveScene(previous);
            if (existingEco != null) { existingEco.player1Economy = p1; existingEco.player2Economy = p2; }
        }
    }
    private static void Check(bool condition, string name) { if (!condition) throw new Exception(name); }
}
#endif
