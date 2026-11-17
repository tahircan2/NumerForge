#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class TrainingFlowChecks
{
    [MenuItem("NumerForge/Checks/Training progress")]
    public static void Run()
    {
        if (Application.isPlaying || RTSNetworkManager.Instance != null || TrainingFlow.Instance != null || FogOfWarManager.RegisteredUnits.Count != 0)
            throw new InvalidOperationException("Run without a runtime session or generated world.");
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var netField = typeof(RTSNetworkManager).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var motionField = typeof(UiMotion).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var previousMotion = motionField.GetValue(null);
        motionField.SetValue(null, new GameObject("TrainingCheckMotion").AddComponent<UiMotion>());
        var selected = typeof(TrainingFlow).GetProperty("Selected"); var oldSelected = selected.GetValue(null);
        var proofInstance = typeof(ObeliskProofManager).GetProperty("Instance"); var previousProof = proofInstance.GetValue(null);
        var units = new List<Unit>();
        try
        {
            var root = new GameObject("TrainingCheck"); root.SetActive(false);
            var net = root.AddComponent<RTSNetworkManager>(); netField.SetValue(null, net);
            net.offline = net.isHost = true; net.lobbyState = NetworkLobbyState.InGame;
            var flow = root.AddComponent<TrainingFlow>();
            typeof(TrainingFlow).GetField("initialized", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(flow, true);
            typeof(TrainingFlow).GetField("nextRefresh", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(flow, float.MaxValue);
            typeof(TrainingFlow).GetField("workersAtStart", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(flow, 1);
            var update = typeof(TrainingFlow).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            selected.SetValue(null, TrainingFlow.Lesson.Economy);
            flow.RecordDeposit("Player2"); Check(flow.Step == 0, "Opponent deposit must not advance the lesson.");
            net.offline = false; flow.RecordDeposit("Player1"); Check(flow.Step == 0, "Online actions must not affect training.");
            net.offline = true; flow.RecordDeposit("Player1"); Check(flow.Step == 1 && !flow.Completed, "A deposit must advance to production, not complete it.");
            for (int i = 0; i < 2; i++)
            {
                var u = root.AddComponent<Unit>(); u.teamId = "Player1"; u.unitType = UnitType.Worker; u.currentHealth = 100;
                units.Add(u); FogOfWarManager.RegisterUnit(u);
                update.Invoke(flow, null);
                Check(flow.Completed == (i == 1), "Production must wait for a newly existing worker, not a queued one.");
            }
            typeof(TrainingFlow).GetProperty("Completed").SetValue(flow, false);
            selected.SetValue(null, TrainingFlow.Lesson.Operations);
            flow.RecordCast(null, "ADD", null); Check(!flow.Completed, "Missing practice units cannot count as a successful cast.");
            var caster = units[0]; var target = units[1]; caster.unitType = UnitType.NumericAdept; target.unitType = UnitType.Spearman;
            typeof(TrainingFlow).GetField("adept", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(flow, caster);
            typeof(TrainingFlow).GetField("target", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(flow, target);
            flow.RecordCast(caster, "MEASURE", target); Check(!flow.Completed, "The requested ADD must actually happen.");
            selected.SetValue(null, TrainingFlow.Lesson.None); flow.RecordCast(caster, "ADD", target);
            Check(!flow.Completed, "Regular solo actions must not complete a lesson.");
            selected.SetValue(null, TrainingFlow.Lesson.Operations); flow.RecordCast(caster, "ADD", target);
            Check(flow.Completed, "The intended successful ADD must complete the operations lesson.");
            typeof(TrainingFlow).GetProperty("Completed").SetValue(flow, false);
            typeof(TrainingFlow).GetMethod("BuildUI", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(flow, null);
            var bindings = GameSettings.CommandDefaults.Select(k => GameSettings.CommandKey(k)).ToArray();
            var bindingPrefs = GameSettings.CommandDefaults.Select(k => PlayerPrefs.HasKey("set.key." + k)).ToArray();
            bool languageExisted = PlayerPrefs.HasKey("set.language"); int language = PlayerPrefs.GetInt("set.language");
            try
            {
                Check(GameSettings.TryBindCommand(UnityEngine.InputSystem.Key.R, UnityEngine.InputSystem.Key.N, out _), "Practice command must be rebindable.");
                foreach (int lang in new[] { 0, 1 })
                {
                    PlayerPrefs.SetInt("set.language", lang); GameSettings.ReloadPrefs();
                    typeof(TrainingFlow).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(flow, null);
                    var text = (TMPro.TMP_Text)typeof(TrainingFlow).GetField("instructions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(flow);
                    Check(text.text.Contains("N =") && text.text.Contains(lang == 0 ? "N tuşuna" : "Press N"), "Practice must show the live remapped ADD shortcut.");
                    Check(text.GetPreferredValues(text.text, 434, float.PositiveInfinity).y <= 166, "Authored practice guidance must fit its native panel.");
                    foreach (var key in new[] { "training.gather", "training.train", "training.proof", "training.proof.timeout", "training.complete" })
                        Check(text.GetPreferredValues(UiText.Format(key, 11, 10, GameData.Constants.obeliskProof.holdSeconds, GameData.GetOperation("ADD").paramMin), 434, float.PositiveInfinity).y <= 166,
                            key + " must fit in both languages.");
                }
            }
            finally
            {
                for (int i = 0; i < bindings.Length; i++) GameSettings.TryBindCommand(GameSettings.CommandDefaults[i], bindings[i], out _);
                for (int i = 0; i < bindingPrefs.Length; i++) if (!bindingPrefs[i]) PlayerPrefs.DeleteKey("set.key." + GameSettings.CommandDefaults[i]);
                if (languageExisted) PlayerPrefs.SetInt("set.language", language); else PlayerPrefs.DeleteKey("set.language"); GameSettings.ReloadPrefs();
                UiTheme.RefreshLanguage();
                PlayerPrefs.Save();
            }
            var proof = root.AddComponent<ObeliskProofManager>();
            Check(!proof.BeginPracticeEvent(), "Normal/operations mode must not skip a Proof opening wait.");
            proofInstance.SetValue(null, proof); selected.SetValue(null, TrainingFlow.Lesson.Proof);
            proof.ApplyHost(false, 11, 0, 0, 1);
            update.Invoke(flow, null);
            Check(!flow.Completed, "Opponent Proofs cannot complete the player's lesson.");
            typeof(TrainingFlow).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(flow, null);
            var timeoutText = (TMPro.TMP_Text)typeof(TrainingFlow).GetField("instructions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(flow);
            Check(timeoutText.text == UiText.Format("training.proof.timeout"), "An expired Proof must explain how to retry.");
            proof.ApplyHost(false, 11, 0, 1, 1); update.Invoke(flow, null);
            Check(flow.Completed, "A genuine own Proof score must complete the final lesson.");
            var poolField = typeof(FloatingText).GetField("pool", BindingFlags.Static | BindingFlags.NonPublic);
            var handleField = typeof(FloatingText).GetField("scene", BindingFlags.Static | BindingFlags.NonPublic);
            var activeField = typeof(FloatingText).GetField("active", BindingFlags.Static | BindingFlags.NonPublic);
            var oldPool = poolField.GetValue(null); var oldHandle = handleField.GetValue(null); var oldActive = activeField.GetValue(null);
            try
            {
                var stale = new GameObject("StaleFloatingText").AddComponent<TMPro.TextMeshPro>();
                var pool = new UnityEngine.Pool.ObjectPool<TMPro.TextMeshPro>(() => stale);
                pool.Release(stale); UnityEngine.Object.DestroyImmediate(stale.gameObject); // Previous lesson has unloaded.
                poolField.SetValue(null, pool); handleField.SetValue(null, default(Scene)); activeField.SetValue(null, 24);
                typeof(FloatingText).GetMethod("EnsureScenePool", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
                Check(poolField.GetValue(null) == null && (int)activeField.GetValue(null) == 0,
                    "Lesson reload must discard destroyed pooled texts and reset the active-text cap.");
            }
            finally { poolField.SetValue(null, oldPool); handleField.SetValue(null, oldHandle); activeField.SetValue(null, oldActive); }
            Debug.Log("[TrainingFlowChecks] PASS — real objective progression and regular/online/opponent isolation.");
        }
        finally
        {
            foreach (var unit in units) FogOfWarManager.UnregisterUnit(unit);
            selected.SetValue(null, oldSelected); netField.SetValue(null, null);
            proofInstance.SetValue(null, previousProof);
            motionField.SetValue(null, previousMotion);
            SceneManager.SetActiveScene(previous); EditorSceneManager.CloseScene(scene, true);
        }
    }
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
}
#endif
