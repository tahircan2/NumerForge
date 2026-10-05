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
                ((Dictionary<Key, Button>)Field(hud, "commandShortcuts"))[Map(Key.R)].onClick.Invoke();
                Check((Unit)Field(hud, "pendingCaster") == second, "No silent caster switching");
                Prepare();
                Call(hud, "ClearCommandGrid");
                Check(Field(hud, "pendingCaster") == null, "Selection changes cancel targeting");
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
    private static object Field(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    private static void CheckLabelFit(RectTransform grid)
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(grid);
        foreach (var text in grid.GetComponentsInChildren<TMP_Text>())
        {
            text.ForceMeshUpdate(true, true);
            Check(!text.isTextOverflowing, "Command label clipped: " + text.text);
        }
    }
    private static void Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
#endif
