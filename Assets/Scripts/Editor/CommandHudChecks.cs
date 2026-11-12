#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class CommandHudChecks
{
    [MenuItem("NumerForge/Checks/Unit command HUD")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run outside Play Mode.");
        var previous = SceneManager.GetActiveScene();
        var existingEconomy = UnityEngine.Object.FindAnyObjectByType<PlayerEconomy>();
        var previousP1 = existingEconomy != null ? existingEconomy.player1Economy : null;
        var previousP2 = existingEconomy != null ? existingEconomy.player2Economy : null;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var motionField = typeof(UiMotion).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var previousMotion = motionField.GetValue(null);
        motionField.SetValue(null, new GameObject("HudCheckMotion").AddComponent<UiMotion>());
        try
        {
            var eco = PlayerEconomy.Instance.GetEconomy("Player1");
            var oldAge = eco.currentAge; var oldEssence = eco.numberEssence;
            try
            {
                eco.currentAge = 3; eco.numberEssence = 10000;
                var hud = new GameObject("HudCheck", typeof(RectTransform)).AddComponent<AoEHUDManager>();
                hud.gameObject.AddComponent<Canvas>();
                var grid = UiTheme.Rect(hud.gameObject, "Grid", Vector2.zero, Vector2.one);
                var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
                layout.cellSize = new Vector2(168, 54); layout.spacing = new Vector2(6, 6);
                layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount; layout.constraintCount = 3;
                hud.commandGridContainer = grid;
                var buttons = (IList)Field(hud, "commandButtons");
                Key Map(Key key) => GameSettings.CommandKey(key);
                void Prepare() { foreach (GameObject go in buttons) UnityEngine.Object.DestroyImmediate(go); buttons.Clear(); }
                Unit Make(UnitType type, string id)
                {
                    var unit = (Unit)new GameObject(id).AddComponent(type == UnitType.Worker ? typeof(WorkerUnit) : typeof(Unit));
                    unit.unitId = id; unit.teamId = "Player1"; unit.unitType = type;
                    unit.currentHealth = unit.maxHealth = 100;
                    return unit;
                }
                foreach (UnitType type in Enum.GetValues(typeof(UnitType)))
                {
                    Prepare();
                    var unit = Make(type, "hud-" + type);
                    Call(hud, "RebuildCommandsForUnit", unit);
                    var active = grid.Cast<Transform>().Where(t => t.gameObject.activeSelf).ToArray();
                    Check(active[0].name == "CmdBtn_⏹️" && active[1].name == "CmdBtn_⚔️" && active[2].name == "CmdBtn_🛡️", "Fixed common slots: " + type);
                    var keys = (Dictionary<Key, Button>)Field(hud, "commandShortcuts");
                    Check(keys[Map(Key.Z)].transform == active[0] && keys[Map(Key.X)].transform == active[1] && keys[Map(Key.C)].transform == active[2], "Common key parity");
                    CheckLabelFit(grid);
                    if (type != UnitType.NumericAdept) continue;
                    Check(active.Length == 11, "Seven operations and direct parameter cell fit four rows");
                    Check(keys.ContainsKey(Map(Key.R)) && keys.ContainsKey(Map(Key.U)), "All operation shortcuts mapped");
                    keys[Map(Key.R)].onClick.Invoke(); // Exactly the callback dispatched by HandleCommandShortcuts.
                    Check(((GameData.OperationDef)Field(hud, "pendingOp")).name == "ADD", "Shared keyboard/mouse callback");
                    var param = grid.Find("OperationParameter");
                    param.Find("Parameter_3").GetComponent<Button>().onClick.Invoke();
                    Check((int)Field(hud, "opParam") == 3, "Direct N choice");
                    keys[Map(Key.Y)].onClick.Invoke();
                    Call(hud, "RefreshOperationButtons", unit);
                    Check(param.GetComponentsInChildren<Button>().All(b => !b.interactable), "Measure does not use N");
                    var names = active.Select(t => t.name).ToArray();
                    eco.currentAge = 1; eco.numberEssence = 0;
                    Call(hud, "RefreshOperationButtons", unit);
                    Check(!keys[Map(Key.R)].interactable && !keys[Map(Key.G)].interactable, "Insufficient essence and age locks");
                    Check(names.SequenceEqual(grid.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.name)), "Availability does not reorder slots");
                    eco.currentAge = 3; eco.numberEssence = 10000;
                    try
                    {
                        OperationService.ApplyCooldownSnapshot(unit, "ADD=8");
                        Call(hud, "RefreshOperationButtons", unit);
                        Check(!keys[Map(Key.R)].interactable && keys[Map(Key.R)].transform.Find("Label").GetComponent<TMP_Text>().text.Contains("CD"), "Real shared cooldown label/lock");
                        Check(names.SequenceEqual(grid.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.name)), "Cooldown does not reorder slots");
                        CheckLabelFit(grid);
                    }
                    finally { OperationService.ApplyCooldownSnapshot(unit, null); }
                }
                Prepare();
                var first = Make(UnitType.NumericAdept, "first-adept");
                var second = Make(UnitType.NumericAdept, "second-adept");
                var worker = Make(UnitType.Worker, "mixed-worker");
                Call(hud, "RebuildCommandsForGroup", new List<Unit> { first, worker, second }, 1, 2);
                Check((Unit)Field(hud, "commandCaster") == first, "Initial mixed caster explicit");
                grid.Find("CmdBtn_Caster").GetComponent<Button>().onClick.Invoke();
                Check((Unit)Field(hud, "commandCaster") == second, "Owner chooses next caster");
                second.unitValue = 7;
                Call(hud, "RefreshOperationButtons", second);
                var casterText = grid.Find("CmdBtn_Caster/Label").GetComponent<TMP_Text>().text;
                Check(casterText.Contains("2/2") && casterText.Contains(UiText.Format("unit.might.compact", 7)) && !casterText.Contains(second.unitId), "Friendly live caster identity");
                ((Dictionary<Key, Button>)Field(hud, "commandShortcuts"))[Map(Key.R)].onClick.Invoke();
                Check((Unit)Field(hud, "pendingCaster") == second, "No silent caster switching");
                Prepare();
                Call(hud, "ClearCommandGrid");
                Check(Field(hud, "pendingCaster") == null, "Selection changes cancel targeting");
                Check(HudTextReveal.RevealOffset(1, 120, false) == 0 && HudTextReveal.RevealOffset(4, 120, false) == 60
                    && HudTextReveal.RevealOffset(7, 120, false) == 120 && HudTextReveal.RevealOffset(8, 120, false) == 0, "Reveal pause / travel / end / reset");
                Check(HudTextReveal.RevealOffset(7, 120, true) == 120, "Reduced motion still reveals the end");
                foreach (var size in new[] { Vector3.zero, new Vector3(10, 0, 0), new Vector3(0, 0, 10), new Vector3(10, 0, 4) })
                {
                    var diameter = SelectionVisualizer.GroupDiameter(new Bounds(Vector3.zero, size));
                    Check(diameter.x >= 2.4f && diameter.z >= 2.4f
                        && Mathf.Pow(size.x / diameter.x, 2) + Mathf.Pow(size.z / diameter.z, 2) <= 1, "Formation corners inside one mark");
                }
                foreach (string name in new[] { "Friendly", "Enemy", "Resource", "Pop" })
                {
                    var effect = Resources.Load<GameObject>("VFX/PF_VFX_Select_" + name);
                    Check(effect != null, "Selection effect present: " + name);
                    foreach (var ps in effect.GetComponentsInChildren<ParticleSystem>(true))
                        Check(Mathf.Approximately(ps.main.simulationSpeed, .5f), "Selection rotation/simulation halved: " + name);
                }
                UnityEngine.Debug.Log("[CommandHudChecks] PASS");
            }
            finally { eco.currentAge = oldAge; eco.numberEssence = oldEssence; }
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
            SceneManager.SetActiveScene(previous);
            motionField.SetValue(null, previousMotion);
            if (existingEconomy != null) { existingEconomy.player1Economy = previousP1; existingEconomy.player2Economy = previousP2; }
        }
    }
    [MenuItem("NumerForge/Checks/Live HUD layout")]
    public static void RunLayout()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Run in a match in Play Mode.");
        Check(RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame, "Match must be fully started");
        Canvas.ForceUpdateCanvases();
        var hud = UnityEngine.Object.FindAnyObjectByType<AoEHUDManager>();
        var top = hud.transform.Find("AoE_TopRibbon");
        var names = new[] { "FoodText_Chip", "WoodText_Chip", "GoldText_Chip", "EssenceText_Chip", "PopText_Chip", "Age_Plaque", "WeatherText_Chip", "NetStatusText_Chip", "Scoreboard_TopBtn", "AICommander_Tab", "AI_StatusBadge" };
        var boxes = new List<Rect>();
        foreach (string name in names)
        {
            var rt = (RectTransform)(name == "AI_StatusBadge" ? hud.transform.Find(name + "_Viewport") : top.Find(name));
            var box = ScreenRect(rt);
            Check(box.xMin >= -.5f && box.xMax <= Screen.width + .5f && box.yMin >= 0 && box.yMax <= Screen.height + .5f, "Ribbon inside screen: " + name);

            boxes.Add(box);
            foreach (var text in rt.GetComponentsInChildren<TMP_Text>())
            { text.ForceMeshUpdate(); Check(!text.isTextTruncated || text.GetComponent<HudTextReveal>() != null, "Critical ribbon text: " + text.name); }
        }
        for (int i = 0; i < boxes.Count; i++)
            for (int j = i + 1; j < boxes.Count; j++)
                Check(!boxes[i].Overlaps(boxes[j]), "Ribbon chips do not overlap: " + names[i] + " / " + names[j]);
        float weatherRoom = hud.weatherText.rectTransform.parent.GetComponent<RectTransform>().rect.width;
        int savedLanguage = GameSettings.Language;
        try
        {
            for (int l = 0; l < 2; l++)
            {
                GameSettings.Language = l;
                foreach (string key in new[] { "weather.changing", "weather.rain", "weather.storm", "weather.heat", "weather.clear" })
                    Check(hud.weatherText.GetPreferredValues(UiText.Format(key, 120)).x <= weatherRoom, "Weather text fits its chip without scrolling: " + key + " language " + l);
            }
        }
        finally { GameSettings.Language = savedLanguage; }
        var toastBox = ScreenRect(hud.transform.Find("Toasts"));
        foreach (string name in new[] { "TacticalLens", "AICommander_Panel" })
        {
            var panel = hud.transform.Find(name);
            if (panel != null && panel.gameObject.activeInHierarchy) Check(!toastBox.Overlaps(ScreenRect(panel)), "Toasts clear drawer: " + name);
        }
        var drawer = hud.transform.Find("AICommander_Panel");
        if (drawer != null && drawer.gameObject.activeInHierarchy)
        {
            foreach (string name in new[] { "AI_Title", "AI_State", "Ask_Button/Label", "AI_QueryInput/Text Area/Placeholder" })
            {
                var text = drawer.Find(name).GetComponent<TMP_Text>(); text.ForceMeshUpdate();
                Check(!text.isTextOverflowing, "AI control text: " + name);
            }
            var input = (RectTransform)drawer.Find("AI_QueryInput");
            Check(input.rect.height >= 40, "AI query minimum height");
            Check(!ScreenRect(input).Overlaps(ScreenRect(drawer.Find("AI_ChatCard"))), "AI query clears chat");
        }
        hud.selectionSubtitleText.ForceMeshUpdate();
        Check(hud.selectionSubtitleText.GetComponent<HudTextReveal>() != null, "Composition reveals overflow");
        var age = (RectTransform)top.Find("Age_Plaque");
        bool compact = top.GetComponent<HudRibbonLayout>().Compact;
        Check(age.anchorMin == new Vector2(.5f, 1) && age.anchoredPosition == new Vector2(0, compact ? -64 : -6)
            && age.sizeDelta == new Vector2(300, compact ? 52 : 66), "Centered age plaque follows ribbon width");
        Check(((RectTransform)top).rect.height == (compact ? 120 : 68), "Ribbon rows follow canvas width");
        var portrait = (RectTransform)hud.portraitImage.transform.parent;
        Check(portrait.rect.width >= 130 && portrait.rect.height >= 130 && Mathf.Abs(portrait.rect.width-portrait.rect.height)<.5f, "Large square portrait fills its frame");
        var grid = (RectTransform)hud.commandGridContainer;
        CheckLabelFit(grid);
        Debug.Log("[CommandHudChecks] Live layout PASS " + Screen.width + "x" + Screen.height + " scale=" + GameSettings.UiScale + " language=" + GameSettings.Language);
    }

    private static Rect ScreenRect(Transform transform)
    {
        var corners = new Vector3[4]; ((RectTransform)transform).GetWorldCorners(corners);
        return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
    }
    private static object Field(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    private static void CheckLabelFit(RectTransform grid)
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(grid);
        foreach (var text in grid.GetComponentsInChildren<TMP_Text>())
        {
            Check(text.transform.parent.Find("ShortcutBadge") == null, "No visible key badges");
            text.ForceMeshUpdate(true, true);
            Check(!text.isTextOverflowing, "Command label clipped: " + text.text);
        }
    }
    private static void Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
#endif
