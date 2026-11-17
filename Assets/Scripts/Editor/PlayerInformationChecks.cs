#if UNITY_EDITOR
using System;
using System.Linq;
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
            Check(OperationService.ValueAfter(def, 9, 3) == 10, "ADD clamps at the existing Value ceiling.");
            Check(OperationService.ValueAfter(GameData.GetOperation("SUBTRACT"), 1, 3) == 0, "SUBTRACT clamps at zero.");
            Check(OperationService.ValueAfter(GameData.GetOperation("DIVIDE"), 9, 2) == 4, "DIVIDE uses integer division.");
            Check(OperationService.ValueAfter(GameData.GetOperation("POWER"), 4, 0) == 10, "POWER clamps the square.");
            Check(OperationService.ValueAfter(GameData.GetOperation("DERIVATIVE"), 9, 0) == 0, "DERIVATIVE resets Value.");
            foreach (var operation in GameData.Operations)
            {
                int n = operation.paramMax == 0 ? 0 : operation.paramMin;
                foreach (int beforeValue in new[] { 0, 2, 9, 10 })
                {
                    target.SetValue(beforeValue);
                    int predicted = OperationService.ValueAfter(operation, beforeValue, n);
                    typeof(OperationService).GetMethod("ApplyTo", BindingFlags.Static | BindingFlags.NonPublic)
                        .Invoke(null, new object[] { operation, n, target, 0f });
                    Check(target.unitValue == predicted, "Operation preview/application parity: " + operation.name);
                }
            }
            target.SetValue(9);
            int essenceBefore = eco.numberEssence;
            string preview = OperationService.Preview(first, def, target, 2);
            Check(preview.Contains("9") && preview.Contains("10") && target.unitValue == 9 && eco.numberEssence == essenceBefore,
                "Clamped preview never changes Value or Essence.");
            var hostileOp = GameData.GetOperation("SUBTRACT");
            Check(OperationService.Preview(first, hostileOp, hidden, hostileOp.paramMin)
                == OperationService.Preview(first, hostileOp, null, hostileOp.paramMin), "Hidden/absent operation target disclosure parity.");
            target.garrisonedIn = "test";
            Check(OperationService.Preview(first, def, target, 1) == OperationService.Preview(first, def, null, 1), "Garrisoned targets are unavailable.");
            target.garrisonedIn = null;
            target.unitValue = 3; first.unitValue = 2; hidden.unitValue = 10;
            Check(ObeliskProofManager.SelectedValueSum(new[] { first, target, hidden }, "Player1") == 5, "Selection sum is own military only.");
            target.unitType = UnitType.Worker;
            Check(ObeliskProofManager.SelectedValueSum(new[] { first, target }, "Player1") == 2, "Workers do not contribute.");
            target.unitType = UnitType.Spearman;
            target.transform.position = Vector3.one * (def.range + 1);
            Check(OperationService.Preview(first, def, target, 1).Contains(UiText.Format("preview.approach")), "Out-of-range preview describes the existing approach command.");
            Check(OperationService.TargetBlock(first, def, target, 0).StartsWith("parameter"), "Invalid parameters cannot bypass validation through approach.");
            target.transform.position = Vector3.zero;
            foreach (var kind in new[] { WeatherType.Clear, WeatherType.Heatwave })
            {
                weather.currentWeather = kind;
                string display = panel.CalculateActionCostDisplay(action);
                Check(display.Contains($"{OperationService.EffectiveCost(first, def)} {UiText.Translate("Essence")}") && display.Contains(first.unitId), "Effective weather cost and current caster");
                Check(display.Contains(GameSettings.Language==0 ? "Anlık tahmin" : "Current estimate") && display.Contains(GameSettings.Language==0 ? "sunucu yeniden kontrol eder" : "host rechecks"), "Honest current-state estimate");
            }
            Check(OperationService.EffectiveCost(first, def) != clearCost, "Fixture actually exercises non-neutral weather cost");
            var wholeZone = context.ContestedCenterBounds;
            var secondPosition = second.transform.position;
            second.transform.position = Vector3.right * (def.range * 0.75f);
            var tile = CoordinateUtility.WorldToGrid(second.transform.position, context.Width, context.Height, context.CellSize);
            context.ContestedCenterBounds = new RectInt(tile.x, tile.y, 1, 1);
            var playerField = typeof(AiCommanderPanel).GetField("_currentPlayerId", BindingFlags.Instance | BindingFlags.NonPublic);
            var executor = new GameObject("InformationExecutor").AddComponent<NetworkedActionRequest>();
            foreach (string team in new[] { "Player1", "Player2" })
            {
                first.teamId = second.teamId = target.teamId = team; playerField.SetValue(panel, team);
                var teamEco = PlayerEconomy.Instance.GetEconomy(team); int oldEssence = teamEco.numberEssence, oldAge = teamEco.currentAge;
                int cheap = OperationService.EffectiveCost(second, def), expensive = OperationService.EffectiveCost(first, def);
                Check(cheap < expensive, "Fixture separates discounted and neutral caster positions.");
                teamEco.numberEssence = cheap;
                Check(OperationService.NearestAdept(team, target.transform.position, def.name) == second,
                    team + ": an affordable weather-discounted caster wins over a nearer unaffordable one.");
                string estimate = panel.CalculateActionCostDisplay(action);
                Check(estimate.Contains(second.unitId) && estimate.Contains($"{cheap} {UiText.Translate("Essence")}"),
                    team + ": approval preview shows the affordable caster and its actual cost.");
                Check(GameActionValidator.ValidatePlan(new List<ActionData> { action }, null, team).AllValid,
                    team + ": authoritative dry-run accepts the affordable caster.");
                var multiply = GameData.GetOperation("MULTIPLY");
                teamEco.currentAge = Math.Max(teamEco.currentAge, multiply.age);
                var nextAction = new ActionData { actionType = "CAST_OPERATION", operationType = multiply.name,
                    operationValue = multiply.paramMin, targetUnitId = target.unitId };
                int planBudget = expensive + OperationService.EffectiveCost(second, multiply);
                Check(planBudget >= OperationService.EffectiveCost(first, multiply), "Initial bank permits the nearer second operation.");
                teamEco.numberEssence = planBudget;
                Check(GameActionValidator.ValidatePlan(new List<ActionData> { action, nextAction }, null, team).AllValid,
                    team + ": second operation uses remaining Essence to choose its affordable caster.");
                Check(teamEco.numberEssence == planBudget, team + ": dry-run never spends actual Essence.");
                var forecast = GameActionValidator.GetCurrentAuthoritativeState(team);
                var forecastCasts = new HashSet<(Unit, string)>();
                var previewMethod = typeof(AiCommanderPanel).GetMethod("CalculateActionCostDisplay", BindingFlags.Instance | BindingFlags.NonPublic);
                string firstRow = (string)previewMethod.Invoke(panel, new object[] { action, forecastCasts, forecast });
                string secondRow = (string)previewMethod.Invoke(panel, new object[] { nextAction, forecastCasts, forecast });
                Check(firstRow.Contains(first.unitId) && secondRow.Contains(second.unitId) && forecast.numberEssence == 0,
                    team + ": sequential preview uses the same affordable casters as validation.");
                Check(teamEco.numberEssence == planBudget && target.unitValue == 3
                    && OperationService.CooldownRemaining(first, def.name) == 0 && OperationService.CooldownRemaining(second, multiply.name) == 0,
                    team + ": preview never spends, changes Value or starts a cooldown.");
                teamEco.numberEssence = planBudget - 1;
                Check(!GameActionValidator.ValidatePlan(new List<ActionData> { action, nextAction }, null, team).AllValid,
                    team + ": insufficient total Essence still rejects the complete plan.");
                var oldOps = (int[])MatchStats.Current.opsMask.Clone();
                try
                {
                    teamEco.numberEssence = planBudget;
                    Check(executor.ExecuteHostOperationValidation(team, def.name, target.unitId, action.operationValue),
                        team + ": first host operation executes.");
                    Check(executor.ExecuteHostOperationValidation(team, multiply.name, target.unitId, multiply.paramMin),
                        team + ": second host operation executes with remaining Essence.");
                    int expected = OperationService.ValueAfter(multiply, OperationService.ValueAfter(def, 3, action.operationValue), multiply.paramMin);
                    Check(teamEco.numberEssence == 0 && target.unitValue == expected
                        && OperationService.CooldownRemaining(first, def.name) > 0
                        && OperationService.CooldownRemaining(second, multiply.name) > 0
                        && OperationService.CooldownRemaining(first, multiply.name) == 0,
                        team + ": host spends the forecast total and uses the forecast casters.");
                }
                finally
                {
                    Array.Copy(oldOps, MatchStats.Current.opsMask, oldOps.Length);
                    OperationService.ApplyCooldownSnapshot(first, ""); OperationService.ApplyCooldownSnapshot(second, "");
                    target.SetValue(3);
                }
                teamEco.numberEssence = cheap;
                var reservedCaster = new HashSet<(Unit, string)> { (second, def.name) };
                Check(OperationService.NearestAdept(team, target.transform.position, def.name, reservedCaster) == first,
                    team + ": a reserved caster is not reused; nearest blocked fallback remains available for an error.");
                teamEco.numberEssence = 0;
                Check(OperationService.NearestAdept(team, target.transform.position, def.name) == first
                    && !GameActionValidator.ValidatePlan(new List<ActionData> { action }, null, team).AllValid,
                    team + ": all blocked keeps nearest fallback and fails validation.");
                Check(OperationService.NearestAdept(team, target.transform.position) == first,
                    team + ": no-operation selection still means nearest available Adept.");
                teamEco.numberEssence = oldEssence; teamEco.currentAge = oldAge;
            }
            first.teamId = second.teamId = target.teamId = "Player1"; playerField.SetValue(panel, "Player1");
            context.ContestedCenterBounds = wholeZone; second.transform.position = secondPosition;
            var root = new GameObject("CostRow", typeof(RectTransform));
            TMP_Text label = UiTheme.Text(root, "Text", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 16, Color.white, "");
            var rows = (IList)typeof(AiCommanderPanel).GetField("costRows", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
            rows.Add((label, action, "", ""));
            var refresh = typeof(AiCommanderPanel).GetMethod("RefreshCostRows", BindingFlags.Instance | BindingFlags.NonPublic);
            weather.currentWeather = WeatherType.Clear; refresh.Invoke(panel, null); string before = label.text;
            weather.currentWeather = WeatherType.Heatwave; refresh.Invoke(panel, null);
            Check(label.text != before && label.text.Contains($"{OperationService.EffectiveCost(first, def)} {UiText.Translate("Essence")}"), "Existing approval row refreshes with weather");
            var reserved = new HashSet<(Unit, string)> { (first, "ADD") };
            Check(OperationService.NearestAdept("Player1", target.transform.position, "ADD", reserved) == second, "Repeated casts share validator selector");
            var calculate = typeof(AiCommanderPanel).GetMethod("CalculateActionCostDisplay", BindingFlags.Instance | BindingFlags.NonPublic);
            string next = (string)calculate.Invoke(panel, new object[] { action, reserved, null });
            Check(next.Contains(second.unitId) && reserved.Contains((second, "ADD")), "Preview reserves candidate without gameplay mutation");
            action.operationType = "SUBTRACT"; action.targetUnitId = hidden.unitId;
            string unavailable=GameSettings.Language==0 ? "Anlık maliyet: bilinmiyor • hedef kullanılamıyor • sunucu yeniden kontrol eder" : "Current cost: unknown • target unavailable • host rechecks";
            Check(panel.CalculateActionCostDisplay(action) == unavailable, "Hidden target gives no candidate/position inference");
            action.targetUnitId = "missing";
            Check(panel.CalculateActionCostDisplay(action)==unavailable, "Missing and hidden targets have identical disclosure");
            bool languageExisted=PlayerPrefs.HasKey("set.language"); int oldLanguage=PlayerPrefs.GetInt("set.language");
            try
            {
                foreach(int language in new[]{0,1})
                {
                    PlayerPrefs.SetInt("set.language",language); GameSettings.ReloadPrefs();
                    string explanation = MatchScoreboardUI.TelemetryExplanation("test");
                    var culture=System.Globalization.CultureInfo.InvariantCulture;
                    string might = MatchScoreboardUI.MightTip();
                    Check(might.Contains(UiText.Format("unit.might")) && might.Contains("5 → "+GameData.ValueMultiplier(5).ToString("0.##",culture)+"x")
                        && explanation.Contains("+"+GameData.Constants.obeliskEssenceAmount)
                        && explanation.Contains(GameData.Constants.obeliskEssenceIntervalSeconds.ToString("0.#",culture)), "Bilingual SSOT teaching values");
                }
            }
            finally { if(languageExisted) PlayerPrefs.SetInt("set.language",oldLanguage); else PlayerPrefs.DeleteKey("set.language"); GameSettings.ReloadPrefs(); }
            // Exercise the real panel reformat path: language changes must never approve or replace its pending plan.
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var motionField=typeof(UiMotion).GetField("instance",BindingFlags.Static|BindingFlags.NonPublic);
            var previousMotion=motionField.GetValue(null);
            motionField.SetValue(null,new GameObject("InformationMotion").AddComponent<UiMotion>());
            var content=new GameObject("LanguageActions",typeof(RectTransform),typeof(UnityEngine.UI.VerticalLayoutGroup),typeof(UnityEngine.UI.ContentSizeFitter));
            var rect=(RectTransform)content.transform; rect.sizeDelta=new Vector2(120,100);
            var view=new GameObject("LanguageActionsViewport",typeof(RectTransform),typeof(Canvas),typeof(UnityEngine.UI.ScrollRect));
            view.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            var viewport=(RectTransform)view.transform; viewport.sizeDelta=new Vector2(120,40);
            rect.SetParent(viewport,false); rect.anchorMin=new Vector2(0,1); rect.anchorMax=Vector2.one; rect.pivot=new Vector2(0.5f,1); rect.sizeDelta=new Vector2(0,100);
            var scroll=view.GetComponent<UnityEngine.UI.ScrollRect>(); scroll.viewport=viewport; scroll.content=rect; scroll.horizontal=false;
            var layout=content.GetComponent<UnityEngine.UI.VerticalLayoutGroup>(); layout.childControlWidth=true; layout.childForceExpandWidth=true; layout.childControlHeight=true; layout.childForceExpandHeight=false;
            content.GetComponent<UnityEngine.UI.ContentSizeFitter>().verticalFit=UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            typeof(AiCommanderPanel).GetField("actionsContainer",flags).SetValue(panel,rect);
            typeof(AiCommanderPanel).GetField("panelRoot",flags).SetValue(panel,panel.gameObject);
            var plan=new ActionPlanData { actions=new List<ActionData>{action},summary="Ayarlar",confidence=0.75f };
            typeof(AiCommanderPanel).GetField("_shownPlan",flags).SetValue(panel,plan);
            typeof(AiCommanderPanel).GetField("_pendingPlan",flags).SetValue(panel,plan);
            try
            {
                typeof(AiCommanderPanel).GetMethod("PopulateUI",flags).Invoke(panel,new object[]{plan,null});
                Canvas.ForceUpdateCanvases(); refresh.Invoke(panel,null); Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition=0;
                // Runtime destroys old rows at frame end; drain this isolated Editor fixture explicitly before reformat.
                foreach(Transform child in rect.Cast<Transform>().ToArray()) UnityEngine.Object.DestroyImmediate(child.gameObject);
                PlayerPrefs.SetInt("set.language",1-GameSettings.Language); GameSettings.ReloadPrefs();
                typeof(AiCommanderPanel).GetMethod("Update",flags).Invoke(panel,null);
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(rect); refresh.Invoke(panel,null);
                Check(ReferenceEquals(typeof(AiCommanderPanel).GetField("_pendingPlan",flags).GetValue(panel),plan),"Language reformat preserves pending approval identity");
                Check(Mathf.Abs(scroll.verticalNormalizedPosition)<0.01f,"Language reformat preserves scroll position after wrapped height recalculation");
                var card=rect.GetComponentInChildren<TMP_Text>();
                Check(card.text.Contains(GameSettings.Language==0?"sunucu yeniden kontrol eder":"host rechecks"),"Existing approval card follows language");
                Check(card.GetComponentInParent<UnityEngine.UI.LayoutElement>().preferredHeight>56,"Narrow card expands to show full authoritative warning (width="+card.rectTransform.rect.width+", preferred="+card.GetComponentInParent<UnityEngine.UI.LayoutElement>().preferredHeight+")");
            }
            finally { motionField.SetValue(null,previousMotion); if(languageExisted) PlayerPrefs.SetInt("set.language",oldLanguage); else PlayerPrefs.DeleteKey("set.language"); GameSettings.ReloadPrefs(); }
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
