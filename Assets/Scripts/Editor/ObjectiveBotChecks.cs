#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ObjectiveBotChecks
{
    [MenuItem("NumerForge/Checks/Objective bot")]
    public static void Run()
    {
        if (Application.isPlaying || FogOfWarManager.RegisteredUnits.Count != 0) throw new InvalidOperationException("Run outside Play Mode without a generated world.");
        var previous = SceneManager.GetActiveScene();
        var existing = PlayerEconomy.Existing;
        var old1 = existing != null ? existing.player1Economy : null;
        var old2 = existing != null ? existing.player2Economy : null;
        var cooldownCasters = new System.Collections.Generic.List<Unit>();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            var economy = PlayerEconomy.Instance;
            economy.player1Economy = TeamEconomyData.CreateStarting(); economy.player2Economy = TeamEconomyData.CreateStarting();
            foreach (var eco in new[] { economy.player1Economy, economy.player2Economy })
            { eco.currentAge = GameData.Technologies.Where(t => t.IsAge).Max(t => t.age); eco.numberEssence = int.MaxValue; }
            var root = new GameObject("ObjectiveCheck"); root.SetActive(false);
            Unit Make(string id, int value, string team = "Player1")
            {
                var unit = root.AddComponent<Unit>(); unit.unitId = id; unit.teamId = team;
                unit.unitType = UnitType.Spearman; unit.currentHealth = unit.maxHealth = 100;
                unit.unitValue = value; unit.moveSpeed = 3; return unit;
            }
            int target = GameData.Constants.obeliskProof.targetMin;
            var a = Make("a", target / 2); var b = Make("b", target - a.unitValue);
            var enemy = Make("enemy", target, "Player2");
            var worker = Make("worker", target); worker.unitType = UnitType.Worker;
            var dead = Make("dead", target); dead.currentHealth = 0;
            var garrison = Make("garrison", target); garrison.garrisonedIn = "home";
            var all = new[] { enemy, worker, dead, garrison, b, a };
            var group = SoloBotController.ProofGroup(all, "Player1", target, Vector3.zero, 100);
            Check(group != null && group.Count == 2 && group[0] == a && group[1] == b, "Exact own military group, deterministic id ties.");
            Check(SoloBotController.ProofGroup(all.Reverse(), "Player1", target, Vector3.zero, 100).SequenceEqual(group), "Input enumeration does not change tied choices.");
            Check(SoloBotController.ProofGroup(all, "Player1", target, Vector3.zero, 0) == null, "Expired window cannot claim a group.");
            Check(SoloBotController.ProofGroup(new[] { a }, "Player1", target, Vector3.zero, 100) == null, "A unit cannot be used twice.");
            Check(SoloBotController.ProofGroup(all, "Player1", int.MaxValue, Vector3.zero, 100) == null, "Target bound prevents unbounded allocation.");
            a.unitValue--;
            Check(SoloBotController.ProofGroup(all, "Player1", target, Vector3.zero, 100) == null, "Missing one Value has no exact group.");
            var add = GameData.GetOperation("ADD"); int before = a.unitValue;
            Check(SoloBotController.ProofGroup(all, "Player1", target, Vector3.zero, 100, a, OperationService.ValueAfter(add, before, 1)) != null
                && a.unitValue == before, "Adept adjustment forecast uses shared math without changing a unit.");
            a.unitValue++; a.transform.position = Vector3.right * 1000;
            Check(SoloBotController.ProofGroup(all, "Player1", target, Vector3.zero, 10) == null, "Unreachable-in-time group is rejected.");
            a.transform.position = Vector3.zero; a.moveSpeed = 0;
            Check(SoloBotController.ProofGroup(all, "Player1", target, Vector3.zero, 100) != null, "A stationary unit already in the zone counts.");
            // AR-Q7: cast target is the best one an Adept reaches, in the current age, without reading hidden Values.
            GameObject Body(Vector3 at) { var go = new GameObject("cast"); go.transform.SetParent(root.transform); go.transform.position = at; return go; }
            Unit Placed(string id, int value, string team, Vector3 at) { var u = Body(at).AddComponent<Unit>(); u.unitId = id; u.teamId = team; u.unitType = UnitType.Spearman; u.currentHealth = u.maxHealth = 100; u.unitValue = value; return u; }
            var adept = Placed("adept", 1, "Player1", Vector3.zero); adept.unitType = UnitType.NumericAdept;
            var sub = GameData.GetOperation("SUBTRACT");
            var far = Placed("far", 9, "Player2", Vector3.right * (sub.range + 5)); far.isValueRevealed = true;
            var near = Placed("near", 3, "Player2", Vector3.right * (sub.range - 1)); near.isValueRevealed = true;
            var adepts = new System.Collections.Generic.List<Unit> { adept };
            Check(SoloBotController.CastTarget(sub, new[] { far, near }, e => e.isValueRevealed, adepts, "Player1", sub.age) == near, "Reachable target wins over a stronger far one.");
            Check(SoloBotController.CastTarget(sub, new[] { far }, e => e.isValueRevealed, adepts, "Player1", sub.age) == null, "No reachable target, no cast attempt.");
            var div = GameData.GetOperation("DIVIDE");
            Check(div.age < 2 || SoloBotController.CastTarget(div, new[] { near }, e => true, adepts, "Player1", div.age - 1) == null, "An operation above the current age is not tried.");
            var meas = GameData.GetOperation("MEASURE");
            var hidA = Placed("hidA", 1, "Player2", Vector3.right); var hidB = Placed("hidB", 9, "Player2", Vector3.left);
            Check(SoloBotController.CastTarget(meas, new[] { hidA, hidB }, e => !e.isValueRevealed, adepts, "Player1", meas.age) == hidA, "Hidden Values are not compared.");
            foreach (string team in new[] { "Player1", "Player2" })
            {
                string rival = team == "Player1" ? "Player2" : "Player1";
                var ready = Placed("ready-" + team, 1, team, Vector3.zero); ready.unitType = UnitType.NumericAdept;
                var busy = Placed("busy-" + team, 1, team, Vector3.right * sub.range * 3); busy.unitType = UnitType.NumericAdept;
                var low = Placed("low-" + team, 3, rival, ready.transform.position); low.isValueRevealed = true;
                var high = Placed("high-" + team, 9, rival, busy.transform.position); high.isValueRevealed = true;
                var candidates = new System.Collections.Generic.List<Unit> { ready, busy };
                cooldownCasters.Add(busy);
                OperationService.ApplyCooldownSnapshot(busy, sub.name + "=60");
                Check(SoloBotController.CastTarget(sub, new[] { high, low }, e => e.isValueRevealed, candidates, team, sub.age) == low,
                    team + ": a ready lower-Value target wins over one reachable only by a cooling caster.");
                Check(SoloBotController.CastTarget(sub, new[] { high }, e => true, candidates, team, sub.age) == null,
                    team + ": no ready caster reaches the target, so no doomed attempt.");
                OperationService.ApplyCooldownSnapshot(busy, "");
                Check(SoloBotController.CastTarget(sub, new[] { high, low }, e => true, candidates, team, sub.age) == high,
                    team + ": the stronger target returns when its caster is ready.");
                var eco = economy.GetEconomy(team); eco.numberEssence = 0;
                Check(SoloBotController.CastTarget(sub, new[] { high, low }, e => true, candidates, team, sub.age) == null,
                    team + ": insufficient Essence leaves no cast candidate.");
                eco.numberEssence = int.MaxValue;
            }
            foreach (var unit in all) FogOfWarManager.RegisterUnit(unit);
            var obelisk = root.AddComponent<ArithmeticObelisk>(); FogOfWarManager.RegisterObelisk(obelisk);
            var proof = root.AddComponent<ObeliskProofManager>();
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(ObeliskProofManager).GetProperty("Active").SetValue(proof, true);
            typeof(ObeliskProofManager).GetProperty("Target").SetValue(proof, target);
            typeof(ObeliskProofManager).GetProperty("Remaining").SetValue(proof, 100f);
            typeof(ObeliskProofManager).GetField("started", flags).SetValue(proof, true);
            typeof(ObeliskProofManager).GetField("hold1", flags).SetValue(proof, GameData.Constants.obeliskProof.holdSeconds);
            var update = typeof(ObeliskProofManager).GetMethod("Update", flags);
            update.Invoke(proof, null);
            Check(proof.ProofsP1 == 0 && (float)typeof(ObeliskProofManager).GetField("hold1", flags).GetValue(proof) == 0,
                "Both sides matching resets the hold instead of granting a Proof.");
            enemy.currentHealth = 0;
            typeof(ObeliskProofManager).GetField("hold1", flags).SetValue(proof, GameData.Constants.obeliskProof.holdSeconds);
            update.Invoke(proof, null);
            Check(proof.ProofsP1 == 1, "An uncontested exact own group scores through canonical objective logic.");
            foreach (var unit in all) FogOfWarManager.UnregisterUnit(unit);
            FogOfWarManager.UnregisterObelisk(obelisk);
            Debug.Log("[ObjectiveBotChecks] PASS");
        }
        finally
        {
            foreach (var caster in cooldownCasters) OperationService.ApplyCooldownSnapshot(caster, "");
            if (existing != null) { existing.player1Economy = old1; existing.player2Economy = old2; }
            EditorSceneManager.CloseScene(scene, true); SceneManager.SetActiveScene(previous);
        }
    }
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static SoloBotController liveBot;
    private static float nextDecision, deadline;
    private static int initialProofs;
    public static string LiveResult { get; private set; }

    public static void StartLivePractice()
    {
        if (!Application.isPlaying || TrainingFlow.Selected != TrainingFlow.Lesson.Proof || liveBot != null
            || !RTSNetworkManager.Instance.offline || !RTSNetworkManager.Instance.isHost)
            throw new InvalidOperationException("Start in the local Proof lesson without another live check.");
        liveBot = new GameObject("ObjectiveBotNativeCheck").AddComponent<SoloBotController>();
        liveBot.enabled = false; liveBot.Team = "Player1";
        typeof(SoloBotController).GetMethod("Begin", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(liveBot, new object[] { "Normal" });
        nextDecision = Time.time; deadline = Time.time + ObeliskProofManager.Instance.Remaining + 2;
        initialProofs = ObeliskProofManager.Instance.ProofsP1;
        LiveResult = "RUNNING"; EditorApplication.update += LiveStep;
    }
    private static void LiveStep()
    {
        if (!Application.isPlaying || liveBot == null) { FinishLive("CANCELLED"); return; }
        if (ObeliskProofManager.Instance.ProofsP1 > initialProofs) { FinishLive("PASS native exploration / adjustment / movement / Proof scoring"); return; }
        if (Time.time >= deadline) { FinishLive("FAIL Proof window expired"); return; }
        if (Time.time < nextDecision) return;
        nextDecision = Time.time + GameData.GetBotDifficulty("Normal").decisionSeconds;
        try
        {
            var home = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(b => b.teamId == "Player1");
            typeof(SoloBotController).GetMethod("TryProof", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(liveBot, new object[] { home });
        }
        catch (Exception exception) { FinishLive("FAIL " + exception); }
    }
    private static void FinishLive(string result)
    {
        EditorApplication.update -= LiveStep; LiveResult = result;
        if (liveBot != null)
        {
            typeof(SoloBotController).GetMethod("ReleaseProofUnits", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(liveBot, null);
            UnityEngine.Object.Destroy(liveBot.gameObject); liveBot = null;
        }
        Debug.Log("[ObjectiveBotChecks] " + result);
    }
}
#endif
