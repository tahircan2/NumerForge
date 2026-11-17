using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ClientNetworkSync — Phase 5 Real-Time Inter-Process Synchronization.
/// Runs on Client (Player2) process and applies the Host's 10Hz state snapshots,
/// delivered over the Fusion connection (F7-04).
/// Keeps unit positions, HP, resources, and combat state synchronized in real-time.
/// </summary>
public class ClientNetworkSync : MonoBehaviour
{
    private static ClientNetworkSync instance;
    public static ClientNetworkSync Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<ClientNetworkSync>();
            return instance;
        }
        private set => instance = value;
    }

    [Header("Sync Configuration")]
    public bool isConnectedToHost = false;
    public float currentPingMs = 0f;
    public float lastPacketReceivedTime = 0f;
    public string OutcomeMatchId { get; private set; }
    public List<AiActionOutcome> ActionOutcomes { get; private set; } = new();
    private int outcomeVersion = -1;
    public float OutcomeReceivedAt { get; private set; } = float.NegativeInfinity;

    public void ResetOutcomes()
    {
        OutcomeMatchId = null;
        ActionOutcomes.Clear();
        outcomeVersion = -1;
        OutcomeReceivedAt = float.NegativeInfinity;
    }

    private void ApplyOutcomes(UnityLiveStateBridge.LiveStateResponse snap, string team)
    {
        if (snap.player_id != team || string.IsNullOrEmpty(snap.outcome_match_id) || snap.snapshot_version <= outcomeVersion
            || snap.action_outcomes == null || snap.action_outcomes.Count > 2 * AiRequestRouter.TrainingReceiptLimit) return;
        OutcomeMatchId = snap.outcome_match_id;
        ActionOutcomes = snap.action_outcomes;
        outcomeVersion = snap.snapshot_version;
        OutcomeReceivedAt = Time.unscaledTime;
    }

    // Latest host sample per unit. Between snapshots a replica keeps moving at the speed measured from the last two
    // samples (capped extrapolation) and eases onto the new sample, so 10 Hz packets look continuous.
    private class Track
    {
        public Vector3 pos, vel, smoothVel;
        public double receivedAt, simulationTime;
        public float rotY, sampleInterval;
    }
    private readonly Dictionary<string, Track> tracks = new Dictionary<string, Track>();
    private const float SmoothTime = 0.09f;
    private readonly Dictionary<string, float> clientSpawnedTimes = new Dictionary<string, float>();

    // One failing snapshot section (bad enum, unknown key, null name) must not skip the others; warn first, then every 5 s.
    private const float SectionWarnInterval = 5f;
    private readonly Dictionary<string, float> sectionWarnedAt = new Dictionary<string, float>();
    private Action<string> beforeSection; // test seam (NetworkReplicaChecks), null in play
    private static string LocalId => RTSNetworkManager.Instance != null ? RTSNetworkManager.Instance.localPlayerId : "Player2";

    private static bool ShouldWarn(Dictionary<string, float> last, string name, float now)
    {
        if (last.TryGetValue(name, out float t) && now - t < SectionWarnInterval) return false;
        last[name] = now;
        return true;
    }

    private void Warn(string name, Exception ex)
    {
        if (ShouldWarn(sectionWarnedAt, name, Time.realtimeSinceStartup))
            Debug.LogWarning($"[ClientNetworkSync] Snapshot section '{name}' failed: {ex.Message}");
    }

    private void Section(string name, Action apply)
    {
        try { beforeSection?.Invoke(name); apply(); }
        catch (Exception ex) { Warn(name, ex); }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Update()
    {
        // Only run sync polling on secondary client instances
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority) return;

        // Lobby state arrives over Fusion (FusionCommands.Rpc_LobbyState).
        if (RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame) return;

        // Snapshots arrive over Fusion (FusionSession.OnSnapshotData); only interpolation runs per frame.
        // 2. Smoothly interpolate unit positions towards authoritative Host positions (60+ FPS)
        InterpolatePositions(Time.deltaTime);
    }

    private void InterpolatePositions(float frameDelta)
    {
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead) continue;
            string key = !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name;
            if (!tracks.TryGetValue(key, out Track t)) continue;

            // Match the measured host cadence; a fixed 250 ms ceiling froze replicas between 300 ms samples.
            float predictionWindow = Mathf.Clamp(t.sampleInterval * 2f, 0.25f, 0.75f);
            Vector3 desired = t.pos + t.vel * Mathf.Clamp((float)(Time.timeAsDouble - t.receivedAt), 0f, predictionWindow);
            Vector3 cur = u.transform.position;
            desired.y = cur.y; // ground height is the unit's own
            if ((desired - cur).sqrMagnitude > 6.25f)
            {
                u.transform.position = desired; // teleport or first appearance
                t.smoothVel = Vector3.zero;
            }
            else
            {
                Vector3 next = Vector3.SmoothDamp(cur, desired, ref t.smoothVel, SmoothTime, 40f, frameDelta);
                Vector3 step = next - cur;
                step.y = 0f;
                u.transform.position = new Vector3(next.x, cur.y, next.z);
                if (step.sqrMagnitude > 1e-6f)
                    u.transform.rotation = Quaternion.Slerp(u.transform.rotation, Quaternion.LookRotation(step.normalized), frameDelta * 12f);
                else
                    u.transform.rotation = Quaternion.Slerp(u.transform.rotation, Quaternion.Euler(0, t.rotY, 0), frameDelta * 8f);
            }

            if (FusionSession.DiagnosticsEnabled)
            {
                float speed = new Vector2(t.vel.x, t.vel.z).magnitude;
                if (speed > 0.5f)
                {
                    FusionSession.ClientMovingFrames++;
                    Vector3 moved = u.transform.position - cur;
                    if (new Vector2(moved.x, moved.z).magnitude < 0.25f * speed * frameDelta) FusionSession.ClientStallFrames++;
                }
            }
        }
    }

    public void ApplyHostSnapshot(string json, float pingMs)
    {
        isConnectedToHost = true;
        currentPingMs = pingMs;
        lastPacketReceivedTime = Time.time;
        UnityLiveStateBridge.LiveStateResponse snap;
        try { snap = JsonUtility.FromJson<UnityLiveStateBridge.LiveStateResponse>(json); }
        catch (Exception ex) { Warn("parse", ex); return; }
        if (snap == null) return;
        string me = LocalId;
        // Same order as before: fog first, units before buildings (garrison refers to building ids).
        Section("outcomes", () => ApplyOutcomes(snap, me));

        // Fog first: units and buildings below are drawn against the host's grid, never a local guess.
        Section("vision", () =>
        {
            if (snap.vision != null && FogOfWarManager.Instance != null
                && !FogOfWarManager.Instance.ApplyHostVision(me, snap.vision.width, snap.vision.height, snap.vision.map_hash, snap.vision.cells))
                Debug.LogWarning("[ClientNetworkSync] Host vision grid rejected (size/map/data mismatch).");
        });

        Section("economy", () =>
        {
            // 1. Sync Economy & Resources
            if (snap.resources != null && PlayerEconomy.Instance != null)
            {
                var eco = PlayerEconomy.Instance.GetEconomy(me);
                if (eco != null)
                {
                    eco.food = snap.resources.food;
                    eco.wood = snap.resources.wood;
                    eco.gold = snap.resources.gold;
                    eco.numberEssence = snap.resources.number_essence;
                    eco.currentPopulation = snap.resources.current_population;
                    eco.maxPopulation = snap.resources.population_cap;
                    eco.currentAge = snap.resources.current_age;

                    if (snap.technologies != null && snap.technologies.researched != null)
                    {
                        // Apply newly researched host technologies locally so our own units' stats match.
                        foreach (string key in snap.technologies.researched)
                        {
                            var tech = GameData.FindTechnology(key);
                            if (tech != null) PlayerEconomy.Instance.CompleteResearch(tech, me);
                        }
                    }

                    PlayerEconomy.Instance.NotifyResourcesChanged();
                }
            }
        });

        // 2. Sync Weather
        Section("weather", () =>
        {
            if (snap.weather != null && WeatherManager.Instance != null)
                WeatherManager.Instance.SyncFromHost(snap.weather.current_weather, snap.weather.remaining_seconds, snap.weather.next_weather, snap.weather.after_next_weather);
        });

        Section("proof", () => ObeliskProofManager.Instance?.ApplyHost(snap.proof_active, snap.proof_target, snap.proof_remaining, snap.proofs_p1, snap.proofs_p2));

        Section("victory", () =>
        {
            if (!string.IsNullOrEmpty(snap.match_winner) && GameVictoryManager.Instance != null)
            {
                if (!GameVictoryManager.Instance.IsGameEnded) MatchStats.Apply(snap.match_stats);
                GameVictoryManager.Instance.ApplyHostResult(snap.match_winner, snap.match_surrender, snap.match_proof);
            }
        });

        // 3. Sync Resource Nodes
        Section("nodes", () =>
        {
            if (snap.resource_nodes != null)
            {
                var nodesByName = new Dictionary<string, ResourceNode>();
                foreach (var n in FogOfWarManager.RegisteredResources)
                    if (n != null) nodesByName.TryAdd(n.name, n);
                foreach (var nDto in snap.resource_nodes)
                {
                    if (string.IsNullOrEmpty(nDto.node_name) || !nodesByName.TryGetValue(nDto.node_name, out var n)) continue;
                    n.amountRemaining = nDto.amount_remaining;
                    n.maxAmount = nDto.max_amount;
                    if (nDto.is_depleted && n.gameObject.activeSelf)
                    {
                        n.gameObject.SetActive(false);
                    }
                }
            }
        });

        // 4. Sync Units. An empty list is authoritative too: every stale client unit must go.
        Section("units", () =>
        {
            if (snap.all_units != null)
            {
                HashSet<string> activeHostUnitIds = new HashSet<string>();
                var unitsById = new Dictionary<string, Unit>();
                foreach (var u in FogOfWarManager.RegisteredUnits)
                {
                    if (u == null) continue;
                    if (!string.IsNullOrEmpty(u.unitId)) unitsById.TryAdd(u.unitId, u);
                    else unitsById.TryAdd(u.name, u);
                }
                foreach (var uDto in snap.all_units)
                {
                    if (string.IsNullOrEmpty(uDto.unit_id)) continue;
                    if (uDto.hp > 0) activeHostUnitIds.Add(uDto.unit_id);
                    // One bad unit must not freeze the rest; it stays in the active set so cleanup keeps it.
                    try
                    {
                        string team = !string.IsNullOrEmpty(uDto.team_id)
                            ? uDto.team_id
                            : (uDto.unit_id.StartsWith("Player1") ? "Player1" : (uDto.unit_id.StartsWith("Player2") ? "Player2" : "Unknown"));
                        SyncUnitState(uDto, new Vector3(uDto.pos_x, uDto.pos_y, uDto.pos_z), team, unitsById, snap.simulation_time);
                    }
                    catch (Exception ex) { Warn("unit", ex); }
                }

                // Clean up units that died on Host and are no longer in activeHostUnitIds
                var allClientUnits = new List<Unit>(FogOfWarManager.RegisteredUnits);
                string localTeam = me;
                foreach (var cu in allClientUnits)
                {
                    if (cu == null || cu.IsDead) continue;
                    string uid = !string.IsNullOrEmpty(cu.unitId) ? cu.unitId : cu.name;
                    if (!activeHostUnitIds.Contains(uid))
                    {
                        // Check if unit was recently spawned locally (within 1.5s) to avoid race condition
                        if (clientSpawnedTimes.TryGetValue(uid, out float spawnT) && Time.time - spawnT < 1.5f)
                        {
                            continue;
                        }
                        tracks.Remove(uid);
                        // Host sends enemies only while Visible; absence means fog, not death (deaths arrive as hp 0).
                        if (cu.teamId != localTeam) { Destroy(cu.gameObject); continue; }
                        Debug.Log($"[ClientNetworkSync] 💀 Own unit '{uid}' missing from host snapshot - destroying on client.");
                        cu.TakeDamage(99999);
                    }
                }
            }
        });

        // 6. Sync Buildings (HP, destruction, dynamic spawning)
        Section("buildings", () =>
        {
            if (snap.buildings != null)
            {
                var allBuildings = new List<Building>(FogOfWarManager.RegisteredBuildings);
                HashSet<string> activeHostBuildingIds = new HashSet<string>();
                var hostBuildingIds = new HashSet<string>();
                foreach (var bDto in snap.buildings)
                    if (!string.IsNullOrEmpty(bDto.building_id)) hostBuildingIds.Add(bDto.building_id);

                foreach (var bDto in snap.buildings)
                {
                    if (!bDto.is_destroyed && bDto.hp > 0 && !string.IsNullOrEmpty(bDto.building_id))
                    {
                        activeHostBuildingIds.Add(bDto.building_id);
                    }
                    try { ApplyBuildingDto(bDto, allBuildings, hostBuildingIds); }
                    catch (Exception ex) { Warn("building", ex); }
                }

                // Destroy any client ghost building missing from active host buildings
                string localBuildingTeam = me;
                foreach (var cb in allBuildings)
                {
                    if (cb == null || cb.IsDestroyed) continue;
                    if (!activeHostBuildingIds.Contains(cb.buildingId ?? ""))
                    {
                        // Position adoption above assigns the host ID only to a matching type/team.
                        // Host sends an enemy building only once seen; absence is fog, not destruction.
                        if (cb.teamId != localBuildingTeam) { Destroy(cb.gameObject); continue; }
                        Debug.Log($"[ClientNetworkSync] 💥 Destroying client ghost building '{cb.name}' missing from host snapshot.");
                        cb.TakeDamage(99999);
                    }
                }
            }
        });
    }

    private void ApplyBuildingDto(UnityLiveStateBridge.LiveBuildingDto bDto, List<Building> allBuildings, HashSet<string> hostBuildingIds)
    {
        // F3.8: match by the host-assigned buildingId, not the "{team}_{type}" GameObject
        // name — identical buildings of the same type/team share that name, so name
        // matching (and any fuzzy fallback on it) can silently target the wrong building.
        Building found = null;
        Vector3 dtoPos = new Vector3(bDto.pos_x, bDto.pos_y, bDto.pos_z);

        foreach (var b in allBuildings)
        {
            if (b != null && !string.IsNullOrEmpty(bDto.building_id) && b.buildingId == bDto.building_id)
            {
                found = b;
                break;
            }
        }
        if (found == null)
        {
            foreach (var b in allBuildings)
            {
                if (CanAdoptBuilding(b, bDto) && !hostBuildingIds.Contains(b.buildingId ?? ""))
                {
                    found = b;
                    break;
                }
            }
        }

        if (found == null && !bDto.is_destroyed && bDto.hp > 0)
        {
            found = SpawnClientReplicatedBuilding(bDto.building_id, bDto.building_name, bDto.building_type, bDto.team_id, dtoPos, bDto.hp, bDto.max_hp, bDto.is_under_construction);
            allBuildings.Add(found);
        }

        // A construction replica is a plain Building. Completion must instantiate its real behaviour.
        if (found != null && found.IsUnderConstruction && !bDto.is_under_construction && !bDto.is_destroyed && bDto.hp > 0)
        {
            found.ObstacleCleared = true; // Keep the shared footprint blocked for its replacement.
            FogOfWarManager.UnregisterBuilding(found);
            allBuildings.Remove(found);
            found.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(found.gameObject);
            else DestroyImmediate(found.gameObject);
            found = SpawnClientReplicatedBuilding(bDto.building_id, bDto.building_name, bDto.building_type, bDto.team_id, dtoPos, bDto.hp, bDto.max_hp, false);
            allBuildings.Add(found);
        }

        if (found != null)
        {
            // A position match carries a locally made id; commands only reach the host under the host's id.
            if (!string.IsNullOrEmpty(bDto.building_id)) found.buildingId = bDto.building_id;
            // IsDestroyed reads currentHealth: destroy before copying a 0 hp in.
            if ((bDto.is_destroyed || bDto.hp <= 0) && !found.IsDestroyed)
            {
                found.TakeDamage(99999);
            }
            else if (!found.IsDestroyed)
            {
                found.currentHealth = bDto.hp;
                found.maxHealth = bDto.max_hp;
                found.IsUnderConstruction = bDto.is_under_construction;
                found.ConstructionProgress = bDto.construction_progress;
                found.HostQueueCount = bDto.queue_count;
                found.HasRallyPoint = bDto.has_rally;
                found.RallyPoint = bDto.rally;
                found.HostTrainEndsAt = bDto.queue_seconds >= 0f ? Time.time + bDto.queue_seconds : -1f;
                found.HostTrainingUnit = bDto.queue_head >= 0 ? (UnitType)bDto.queue_head : (UnitType?)null;
                if (found is Academy academy)
                {
                    academy.HostResearchQueueCount = bDto.research_queue_count;
                    academy.HostResearch = string.IsNullOrEmpty(bDto.research) ? null : GameData.FindTechnology(bDto.research);
                    academy.HostResearchProgress = bDto.research_progress;
                }
            }
        }
    }

    private static bool CanAdoptBuilding(Building building, UnityLiveStateBridge.LiveBuildingDto dto) =>
        building != null && !building.IsDestroyed && building.teamId == dto.team_id
        && Enum.TryParse<BuildingType>(dto.building_type, out var type) && building.buildingType == type
        && (building.transform.position - new Vector3(dto.pos_x, dto.pos_y, dto.pos_z)).sqrMagnitude < 0.64f;

    private void SyncUnitState(UnityLiveStateBridge.LiveUnitDto dto, Vector3 hostPos, string teamId, Dictionary<string, Unit> unitsById, double simulationTime)
    {
        string unitId = dto.unit_id, stateStr = dto.state;
        int hp = dto.hp;
        float rotY = dto.rot_y;
        unitsById.TryGetValue(unitId, out Unit targetUnit);
        bool spawned = targetUnit == null && hp > 0;
        if (spawned)
            unitsById[unitId] = targetUnit = SpawnClientReplicatedUnit(unitId, dto.unit_type, hostPos, rotY, teamId);

        if (targetUnit != null)
        {
            // IsDead reads currentHealth, so the death check must run before hp is copied in.
            if (hp <= 0 || (!spawned && targetUnit.IsDead))
            {
                if (!targetUnit.IsDead) targetUnit.TakeDamage(9999);
                tracks.Remove(unitId);
                return;
            }
            if (!spawned && hp < targetUnit.currentHealth) targetUnit.PlayHit();
            if ((targetUnit.garrisonedIn ?? "") != (dto.garrisoned_in ?? "")) targetUnit.SetGarrisoned(dto.garrisoned_in);
            targetUnit.currentHealth = hp;
            targetUnit.maxHealth = dto.max_hp;
            targetUnit.attackDamage = dto.attack_damage;
            targetUnit.armor = dto.armor;
            targetUnit.attackRange = dto.attack_range;
            targetUnit.attackCooldown = dto.attack_cooldown;
            targetUnit.moveSpeed = dto.move_speed;
            targetUnit.formationMoveSpeed = dto.formation_speed > 0f ? dto.formation_speed : (float?)null;
            targetUnit.visionRange = dto.vision_range;
            targetUnit.holdGround = dto.hold_ground;
            // The host plays the exact operation; a client only sees the state change. Enemy Value is 0 until revealed.
            if (!spawned && dto.value_revealed && !targetUnit.isValueRevealed) VfxPool.Play("Op_Measure", targetUnit.transform.position);
            else if (!spawned && dto.value_revealed && dto.value != targetUnit.unitValue)
                VfxPool.Play(dto.value > targetUnit.unitValue ? "Op_Add" : "Op_Subtract", targetUnit.transform.position);
            targetUnit.unitValue = dto.value;
            targetUnit.isValueRevealed = dto.value_revealed;
            if (targetUnit.unitType == UnitType.NumericAdept && teamId == SelectionManager.Instance?.playerTeam) OperationService.ApplyCooldownSnapshot(targetUnit, dto.op_cd);
            if (targetUnit is WorkerUnit worker)
            {
                worker.carriedAmount = dto.carry_amount;
                worker.carryBonus = dto.carry_bonus;
                if (Enum.TryParse<ResourceType>(dto.carry_type, out var carried)) worker.carriedResourceType = carried;
                worker.HostWorkKind = dto.work_kind;
            }

            string key = !string.IsNullOrEmpty(targetUnit.unitId) ? targetUnit.unitId : targetUnit.name;
            float dist = Vector3.Distance(targetUnit.transform.position, hostPos);
            if (dist > 2.5f)
            {
                targetUnit.transform.position = hostPos;
            }

            if (!tracks.TryGetValue(key, out Track t))
                tracks[key] = t = new Track { pos = hostPos, simulationTime = simulationTime };
            double dt = simulationTime - t.simulationTime;
            if (dt > 0)
            {
                t.sampleInterval = (float)dt;
                // Speed over the last sample gap (xz only); a unit that did not move gets zero, so it stops at once.
                Vector3 v = (hostPos - t.pos) / (float)dt;
                v.y = 0f;
                t.vel = v.sqrMagnitude > 100f ? Vector3.zero : v;
            }
            else t.vel = Vector3.zero;
            t.pos = hostPos;
            t.simulationTime = simulationTime;
            t.receivedAt = Time.timeAsDouble;
            if (dist > 2.5f) t.smoothVel = Vector3.zero;
            t.rotY = rotY;
            if (Enum.TryParse<UnitState>(stateStr, true, out var parsedState)) targetUnit.state = parsedState;
        }
    }

    private Unit SpawnClientReplicatedUnit(string unitId, string unitTypeStr, Vector3 pos, float rotY, string teamId)
    {
        Enum.TryParse<UnitType>(unitTypeStr, out var uType);

        Unit unit = Unit.Create(uType, teamId, pos);
        unit.name = unitId;
        unit.unitId = unitId;
        unit.transform.rotation = Quaternion.Euler(0, rotY, 0);
        FogOfWarManager.RegisterUnit(unit); // Start registers a frame late; a second snapshot this frame must find it

        clientSpawnedTimes[unitId] = Time.time;
        // Own units never come out of fog, so a new one was just trained; an enemy may only have been revealed.
        if (RTSNetworkManager.Instance != null && teamId == RTSNetworkManager.Instance.localPlayerId) VfxPool.Play("Unit_Spawn", pos);

        Debug.Log($"[ClientNetworkSync] Spawned replicated unit '{unitId}' ({teamId}) at {pos}");
        return unit;
    }

    private Building SpawnClientReplicatedBuilding(string buildingId, string buildingName, string buildingTypeStr, string teamId, Vector3 pos, int hp, int maxHp, bool isUnderConstruction)
    {
        Enum.TryParse<BuildingType>(buildingTypeStr, out var bType);
        Building building = Building.Create(bType, teamId, pos, buildingId, isUnderConstruction); // host id before Start, or Start assigns a fresh GUID
        building.name = buildingName;
        building.currentHealth = hp;
        building.maxHealth = maxHp;
        FogOfWarManager.RegisterBuilding(building); // Start may not run before another snapshot arrives.

        // P0-3 & Kök Neden #3: Stamp obstacle footprint on client A* grid
        GridManager.Instance?.StampBuildingObstacle(building);

        Debug.Log($"[ClientNetworkSync] Spawned replicated building '{buildingName}' ({bType}, {teamId}) at {pos}");
        return building;
    }
}
