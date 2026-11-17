using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class NetworkReplicaChecks
{
    [MenuItem("Tools/CSE377/Checks/Network Replicas")]
    public static void Run()
    {
        if (Application.isPlaying || FogOfWarManager.RegisteredUnits.Count != 0 || FogOfWarManager.RegisteredBuildings.Count != 0
            || WorldDecorator.Instance != null || (GridManager.Instance != null && GridManager.Instance.Grid != null))
            throw new InvalidOperationException("Run replica checks outside Play Mode with no generated world.");

        var previous = SceneManager.GetActiveScene();
        var existingEconomy = UnityEngine.Object.FindAnyObjectByType<PlayerEconomy>();
        var previousP1 = existingEconomy != null ? existingEconomy.player1Economy : null;
        var previousP2 = existingEconomy != null ? existingEconomy.player2Economy : null;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            var go = new GameObject("NetworkReplicaChecks");
            go.SetActive(false); // No singleton registration or DontDestroyOnLoad.
            var sync = go.AddComponent<ClientNetworkSync>();
            var worker = new UnityLiveStateBridge.LiveUnitDto
            {
                unit_id = "replica-check-worker", unit_type = "Worker", team_id = "Player2", state = "Carrying",
                hp = 17, max_hp = 40, value = 7, value_revealed = true, carry_amount = 3, carry_type = "Wood",
                work_kind = 0, garrisoned_in = "replica-check-tc", hold_ground = true,
                attack_damage = 13, armor = 4, attack_range = 2, attack_cooldown = 1.2f, move_speed = 4, vision_range = 8, carry_bonus = 5
            };
            var academy = new UnityLiveStateBridge.LiveBuildingDto
            {
                building_id = "replica-check-academy", building_name = "Check Academy", building_type = "Academy", team_id = "Player2",
                hp = 50, max_hp = 100, queue_count = 2, queue_seconds = 4, queue_head = (int)UnitType.Worker,
                research = "Wheelbarrow", research_queue_count = 1, research_progress = 0.4f,
                has_rally = true, rally = Vector3.right * 3
            };
            var site = new UnityLiveStateBridge.LiveBuildingDto
            {
                building_id = "replica-check-site", building_name = "Check Site", building_type = "Barracks", team_id = "Player2",
                pos_z = 8, hp = 20, max_hp = 100, is_under_construction = true, construction_progress = 0.35f, queue_seconds = -1
            };
            var snapshot = new UnityLiveStateBridge.LiveStateResponse
            {
                player_id = "Player2", snapshot_version = 10, outcome_match_id = "outcome-fixture",
                action_outcomes = new List<AiActionOutcome> { new() { id = "receipt", planId = "plan", actionIndex = 0, actionType = "TRAIN_UNIT", state = "Completed" } },
                simulation_time = 100, all_units = new List<UnityLiveStateBridge.LiveUnitDto> { worker },
                buildings = new List<UnityLiveStateBridge.LiveBuildingDto> { academy, site }
            };
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            Check(sync.OutcomeMatchId == "outcome-fixture" && sync.ActionOutcomes.Count == 1 && sync.ActionOutcomes[0].state == "Completed",
                "Own outcome DTO survives real snapshot serialization and application.");
            snapshot.snapshot_version = 9;
            snapshot.action_outcomes[0].state = "Queued";
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            Check(sync.ActionOutcomes[0].state == "Completed", "Out-of-order outcome snapshot cannot regress terminal state.");
            snapshot.snapshot_version = 11;
            snapshot.player_id = "Player1";
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            Check(sync.ActionOutcomes[0].state == "Completed", "Another team's outcome packet is ignored.");
            snapshot.player_id = "Player2";
            snapshot.snapshot_version = 10;
            sync.ResetOutcomes();
            Check(sync.ActionOutcomes.Count == 0 && sync.OutcomeMatchId == null, "Session reset clears outcome cache.");
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            Check(sync.ActionOutcomes[0].state == "Queued", "A fresh session can accept a lower starting version.");
            var unit = FindUnit(worker.unit_id) as WorkerUnit;
            Check(unit != null && unit.transform.position == Vector3.zero, "Origin unit must spawn.");
            Check(unit.currentHealth == 17 && unit.maxHealth == 40 && unit.unitValue == 7 && unit.isValueRevealed,
                "First snapshot must apply HP and Value.");
            Check(unit.state == UnitState.Carrying && unit.carriedAmount == 3 && unit.carriedResourceType == ResourceType.Wood
                && unit.HostWorkKind == 0 && unit.garrisonedIn == worker.garrisoned_in && !unit.GetComponent<Collider>().enabled,
                "First snapshot must apply activity, cargo and garrison.");
            var building = FindBuilding(academy.building_id) as Academy;
            Check(building != null && building.transform.position == Vector3.zero && building.HostQueueCount == 2
                && building.HostTrainingUnit == UnitType.Worker && Mathf.Abs(building.HostTrainEndsAt - Time.time - 4) < 0.01f,
                "Origin building must spawn with its production queue.");
            Check(building.HostResearch == GameData.FindTechnology("Wheelbarrow") && building.HostResearchQueueCount == 1
                && Mathf.Abs(building.HostResearchProgress - 0.4f) < 0.001f, "First snapshot must apply research.");
            Check(unit.holdGround && building.HasRallyPoint && building.RallyPoint == academy.rally,
                "First snapshot must apply authoritative stance and rally point.");
            Check(unit.attackDamage == worker.attack_damage && unit.armor == worker.armor && unit.moveSpeed == worker.move_speed
                && unit.attackRange == worker.attack_range && unit.carryBonus == worker.carry_bonus,
                "Replica stats and worker capacity must match the host rather than local team upgrades.");
            var construction = FindBuilding(site.building_id);
            Check(construction != null && construction.IsUnderConstruction && Mathf.Abs(construction.ConstructionProgress - 0.35f) < 0.001f,
                "X=0 construction site must spawn with progress.");

            var adopt = typeof(ClientNetworkSync).GetMethod("CanAdoptBuilding", BindingFlags.NonPublic | BindingFlags.Static);
            Check((bool)adopt.Invoke(null, new object[] { building, academy }), "Matching origin building must be adoptable.");
            academy.team_id = "Player1";
            Check(!(bool)adopt.Invoke(null, new object[] { building, academy }), "Position must not override team.");
            academy.team_id = "Player2";
            academy.building_type = "TownCenter";
            Check(!(bool)adopt.Invoke(null, new object[] { building, academy }), "Position must not override type.");
            academy.building_type = "Academy";
            site.is_under_construction = false;
            site.queue_count = 1;
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            construction = FindBuilding(site.building_id);
            Check(construction is Barracks && !construction.IsUnderConstruction && construction.HostQueueCount == 1,
                "Completed construction must become a working typed building on the client.");
            building.buildingId = "local-placeholder";
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            Check(building.buildingId == academy.building_id && FogOfWarManager.RegisteredBuildings.Count == 2,
                "Position adoption must use host ID without duplicating buildings before Start.");

            worker.garrisoned_in = null;
            worker.hold_ground = false;
            worker.pos_x = 0.5f;
            snapshot.simulation_time += 0.1;
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0); // Same local frame, different host sample.
            var tracks = (IDictionary)typeof(ClientNetworkSync).GetField("tracks", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(sync);
            object track = tracks[worker.unit_id];
            var velocity = track.GetType().GetField("vel");
            Check(Mathf.Abs(((Vector3)velocity.GetValue(track)).x - 5f) < 0.001f, "Velocity must use host time, not receipt spacing.");
            Check(!unit.IsGarrisoned && unit.GetComponent<Collider>().enabled, "Unload must restore the replica collider.");
            Check(!unit.holdGround, "Host stance changes must update the replica.");
            if (!FusionSession.DiagnosticsEnabled)
            {
                int moving = FusionSession.ClientMovingFrames, stalled = FusionSession.ClientStallFrames;
                typeof(ClientNetworkSync).GetMethod("InterpolatePositions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(sync, new object[] { 0.02f });
                Check(moving == FusionSession.ClientMovingFrames && stalled == FusionSession.ClientStallFrames, "Routine frames must not collect diagnostics.");
            }
            worker.pos_x += 1.5f;
            snapshot.simulation_time += 0.3;
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            unit.transform.position = new Vector3(worker.pos_x + 1.25f, 0, 0);
            track.GetType().GetField("smoothVel").SetValue(track, Vector3.zero);
            track.GetType().GetField("receivedAt").SetValue(track, Time.timeAsDouble - 0.35);
            typeof(ClientNetworkSync).GetMethod("InterpolatePositions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(sync, new object[] { 1f / 240f });
            Check(unit.transform.position.x > worker.pos_x + 1.25f,
                "A 350 ms packet gap at a measured 300 ms cadence must not freeze moving replicas at the fixed 250 ms prediction ceiling.");
            snapshot.simulation_time += 0.1;
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            Check((Vector3)velocity.GetValue(track) == Vector3.zero, "Stationary host sample must stop extrapolation immediately.");
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            Check((Vector3)velocity.GetValue(track) == Vector3.zero && FogOfWarManager.RegisteredUnits.Count == 1,
                "Duplicate timestamp must remain finite and must not duplicate units before Start.");
            // Photon phase 1: a throwing section must not stop the rest; its warning is rate limited.
            var warned = new Dictionary<string, float>();
            var shouldWarn = typeof(ClientNetworkSync).GetMethod("ShouldWarn", BindingFlags.NonPublic | BindingFlags.Static);
            bool Warn(string n, float t) => (bool)shouldWarn.Invoke(null, new object[] { warned, n, t });
            Check(Warn("a", 0f) && !Warn("a", 4.9f) && Warn("a", 5f) && Warn("b", 5.1f), "Section warning is first per section, then at most every 5 s.");
            var seam = typeof(ClientNetworkSync).GetField("beforeSection", BindingFlags.Instance | BindingFlags.NonPublic);
            seam.SetValue(sync, (Action<string>)(s => { if (s == "outcomes") throw new InvalidOperationException("injected"); }));
            worker.hp = 21; academy.hp = 60; snapshot.simulation_time += 0.1;
            sync.ApplyHostSnapshot(JsonUtility.ToJson(snapshot), 0);
            seam.SetValue(sync, null);
            Check(unit.currentHealth == 21 && building.currentHealth == 60, "A throwing early section must not stop units and buildings from applying.");
            Check(!RTSNetworkManager.MapHandshakeTimedOut(100f, 100f + RTSNetworkManager.MapHandshakeTimeoutSeconds - 0.1f)
                && RTSNetworkManager.MapHandshakeTimedOut(100f, 100f + RTSNetworkManager.MapHandshakeTimeoutSeconds),
                "The host gives up on a missing map ack after the timeout, not before.");
            Check(!MapNetworkHandshake.VerifyClientAck(new MapReadyAckPayload("Player2", "", false, "CLIENT_EXCEPTION: x"), "hash", out string ackReason)
                && ackReason == "CLIENT_EXCEPTION: x", "A failed client map apply reaches the host as an abort reason.");
            Check(FusionSession.VersionAccepted(System.Text.Encoding.UTF8.GetBytes("1.0"), "1.0")
                && !FusionSession.VersionAccepted(System.Text.Encoding.UTF8.GetBytes("1.1"), "1.0")
                && !FusionSession.VersionAccepted(null, "1.0") && !FusionSession.VersionAccepted(new byte[0], "1.0"),
                "Joins need the host's exact build version; a missing token is refused.");
            Check(!string.IsNullOrEmpty(UiText.Format("network.refused", "1.0")) && !string.IsNullOrEmpty(UiText.Format("lobby.start_failed", "X")),
                "Refusal and start-failure texts exist.");
            var session = go.AddComponent<FusionSession>();
            var pending = (Dictionary<Fusion.PlayerRef, (int sequence, float sentAt)>)typeof(FusionSession)
                .GetField("awaitingAck", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
            var peer = Fusion.PlayerRef.FromIndex(1);
            var ready = typeof(FusionSession).GetMethod("SnapshotReady", BindingFlags.Instance | BindingFlags.NonPublic);
            var ack = typeof(FusionSession).GetMethod("SnapshotAcked", BindingFlags.Instance | BindingFlags.NonPublic);
            pending[peer] = (2, Time.realtimeSinceStartup);
            Check(!(bool)ready.Invoke(session, new object[] { peer }), "In-flight snapshot must bound normal traffic.");
            ack.Invoke(session, new object[] { peer, 1 });
            Check(pending.Count == 1, "Stale acknowledgement must not release a newer snapshot.");
            pending[peer] = (2, Time.realtimeSinceStartup - 3f);
            Check((bool)ready.Invoke(session, new object[] { peer }), "Lost acknowledgement must recover.");
            ack.Invoke(session, new object[] { peer, 2 });
            Check(pending.Count == 0 && session.WantFreshSnapshot, "Matching acknowledgement must request fresh state.");
            foreach (var method in typeof(FusionCommands).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                foreach (Fusion.RpcAttribute rpc in method.GetCustomAttributes(typeof(Fusion.RpcAttribute), false))
                    Check(!rpc.TickAligned, "Unity-driven commands must not wait for a remote simulation tick.");
            var first = Building.Create(BuildingType.TownCenter, "Player2", Vector3.zero, "check-first");
            var selected = Building.Create(BuildingType.TownCenter, "Player2", Vector3.right * 10, "check-selected");
            var foreign = Building.Create(BuildingType.TownCenter, "Player1", Vector3.left * 10, "check-foreign");
            FogOfWarManager.RegisterBuilding(first);
            FogOfWarManager.RegisterBuilding(selected);
            FogOfWarManager.RegisterBuilding(foreign);
            // Edit Mode does not run MonoBehaviour.Awake; initialise the same data used at match start.
            foreach (var town in new[] { first, selected, foreign })
                town.currentHealth = town.maxHealth = GameData.GetBuilding(town.buildingType).hp;
            var economy = PlayerEconomy.Instance;
            economy.player1Economy = TeamEconomyData.CreateStarting();
            economy.player2Economy = TeamEconomyData.CreateStarting();
            var commands = go.AddComponent<NetworkedActionRequest>();
            unit.isConstructing = true;
            unit.state = UnitState.Constructing;
            Check(commands.ExecuteHostStopValidation("Player2", unit.unitId, true)
                && unit.state == UnitState.Idle && !unit.isConstructing && unit.holdGround,
                "Stop must end worker activity rather than resuming construction on the next frame.");
            Check(commands.ExecuteHostTrainValidation("Player2", BuildingType.TownCenter, selected.buildingId)
                && selected.QueueCount == 1 && first.QueueCount == 0, "Training must use the selected production building.");
            Check(!commands.ExecuteHostTrainValidation("Player2", BuildingType.TownCenter, "missing")
                && !commands.ExecuteHostTrainValidation("Player2", BuildingType.TownCenter, foreign.buildingId)
                && !commands.ExecuteHostTrainValidation("Player2", BuildingType.Barracks, selected.buildingId)
                && first.QueueCount == 0 && foreign.QueueCount == 0, "Invalid selection must fail without falling back or spending on another building.");
            var bridge = go.AddComponent<UnityLiveStateBridge>();
            unit.currentHealth = 0;
            var unitView = typeof(UnityLiveStateBridge).GetMethod("BuildAllLiveUnitDtos", BindingFlags.Instance | BindingFlags.NonPublic);
            var ownDead = (List<UnityLiveStateBridge.LiveUnitDto>)unitView.Invoke(bridge, new object[] { "Player2" });
            var hiddenDead = (List<UnityLiveStateBridge.LiveUnitDto>)unitView.Invoke(bridge, new object[] { "Player1" });
            Check(ownDead.Exists(u => u.unit_id == worker.unit_id && u.team_id == "Player2" && u.hp == 0)
                && !hiddenDead.Exists(u => u.unit_id == worker.unit_id), "Death notifications must preserve owner and never cross into a hidden enemy view.");
            ((IDictionary)typeof(UnityLiveStateBridge).GetField("recentlyDeadUnits", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Clear();
            Debug.Log("[NetworkReplicaChecks] PASS: replica state, host-time velocity, ACK recovery, RPC pacing, selected-building authority, hidden deaths, section isolation, map-ack timeout and version gate.");
        }
        finally
        {
            if (existingEconomy != null)
            {
                existingEconomy.player1Economy = previousP1;
                existingEconomy.player2Economy = previousP2;
            }
            foreach (var unit in new List<Unit>(FogOfWarManager.RegisteredUnits))
                if (unit != null && unit.gameObject.scene == scene) FogOfWarManager.UnregisterUnit(unit);
            foreach (var building in new List<Building>(FogOfWarManager.RegisteredBuildings))
                if (building != null && building.gameObject.scene == scene) FogOfWarManager.UnregisterBuilding(building);
            SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static Unit FindUnit(string id) => new List<Unit>(FogOfWarManager.RegisteredUnits).Find(u => u.unitId == id);
    private static Building FindBuilding(string id) => new List<Building>(FogOfWarManager.RegisteredBuildings).Find(b => b.buildingId == id);
    private static void Check(bool passed, string message) { if (!passed) throw new InvalidOperationException(message); }
}
