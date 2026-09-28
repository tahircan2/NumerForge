using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// ClientNetworkSync — Phase 5 Real-Time Inter-Process Synchronization.
/// Runs on Client (Player2) process to poll state snapshots from Host (Player1)
/// at 10Hz over http://127.0.0.1:8765/snapshot?player_id=Player2.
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
    public float pollInterval = 0.1f; // 10Hz snapshot polling
    public bool isConnectedToHost = false;
    public float currentPingMs = 0f;
    public float lastPacketReceivedTime = 0f;

    private float lastPollTime = 0f;
    private float lastLobbyPollTime = 0f;
    private float lastJoinAttemptTime = 0f;
    private bool isPolling = false;
    private bool isLobbyPolling = false;
    private bool isJoining = false;

    // Cache of target positions, rotations and states for per-frame 60fps smooth movement interpolation
    private readonly Dictionary<string, Vector3> targetPositions = new Dictionary<string, Vector3>();
    private readonly Dictionary<string, float> targetRotations = new Dictionary<string, float>();
    private readonly Dictionary<string, string> targetStates = new Dictionary<string, string>();
    private readonly Dictionary<string, float> clientSpawnedTimes = new Dictionary<string, float>();

    public string GetHostBaseUrl()
    {
        string ip = (RTSNetworkManager.Instance != null && !string.IsNullOrEmpty(RTSNetworkManager.Instance.remoteHostIp))
            ? RTSNetworkManager.Instance.remoteHostIp
            : "127.0.0.1";
        int port = (RTSNetworkManager.Instance != null) ? RTSNetworkManager.Instance.networkPort : 8765;
        return $"http://{ip}:{port}";
    }

    public string GetSnapshotUrl()
    {
        string pId = (RTSNetworkManager.Instance != null && !string.IsNullOrEmpty(RTSNetworkManager.Instance.localPlayerId))
            ? RTSNetworkManager.Instance.localPlayerId
            : "Player2";
        return $"{GetHostBaseUrl()}/snapshot?player_id={pId}";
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

    private void Start()
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendJoinRequest();
        }
    }

    private void Update()
    {
        // Only run sync polling on secondary client instances
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority) return;

        // Check if we are still in Lobby or in Match
        bool isInGame = RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame;

        if (!isInGame)
        {
            // Auto-retry Join every 1.5 seconds until successfully connected to Host
            if (!isConnectedToHost && Time.time - lastJoinAttemptTime >= 1.5f && !isJoining)
            {
                lastJoinAttemptTime = Time.time;
                SendJoinRequest();
            }

            // Poll lobby status from host at 3Hz
            if (Time.time - lastLobbyPollTime >= 0.33f && !isLobbyPolling)
            {
                lastLobbyPollTime = Time.time;
                StartCoroutine(PollLobbyStatusCoroutine());
            }
            return;
        }

        // 1. Poll snapshot from Host at 10Hz
        if (Time.time - lastPollTime >= pollInterval && !isPolling)
        {
            lastPollTime = Time.time;
            StartCoroutine(FetchHostSnapshotCoroutine());
        }

        // 2. Smoothly interpolate unit positions towards authoritative Host positions (60+ FPS)
        InterpolatePositions();
    }

    public void SendJoinRequest()
    {
        StartCoroutine(SendJoinRequestCoroutine());
    }

    private IEnumerator SendJoinRequestCoroutine()
    {
        if (isJoining) yield break;
        isJoining = true;

        string pId = (RTSNetworkManager.Instance != null && !string.IsNullOrEmpty(RTSNetworkManager.Instance.localPlayerId))
            ? RTSNetworkManager.Instance.localPlayerId
            : "Player2";
        string url = $"{GetHostBaseUrl()}/join?player_id={pId}";

        using (UnityWebRequest www = UnityWebRequest.Get(url))
        {
            www.timeout = 2;
            yield return www.SendWebRequest();

            if (www.result == UnityWebRequest.Result.Success)
            {
                isConnectedToHost = true;
                lastPacketReceivedTime = Time.time;
                Debug.Log($"[ClientNetworkSync] 🤝 Successfully joined Host at {url}");
                if (RTSNetworkManager.Instance != null)
                {
                    RTSNetworkManager.Instance.isClientConnected = true;
                    RTSNetworkManager.Instance.NotifyLobbyStateChanged();
                }
            }
            else
            {
                isConnectedToHost = false;
            }
        }
        isJoining = false;
    }

    public void SendReadyStatus(bool isReady)
    {
        StartCoroutine(SendReadyStatusCoroutine(isReady));
    }

    private IEnumerator SendReadyStatusCoroutine(bool isReady)
    {
        string pId = (RTSNetworkManager.Instance != null && !string.IsNullOrEmpty(RTSNetworkManager.Instance.localPlayerId))
            ? RTSNetworkManager.Instance.localPlayerId
            : "Player2";
        string url = $"{GetHostBaseUrl()}/ready?player_id={pId}&ready={isReady.ToString().ToLowerInvariant()}";

        using (UnityWebRequest www = UnityWebRequest.Get(url))
        {
            www.timeout = 3;
            yield return www.SendWebRequest();

            if (www.result == UnityWebRequest.Result.Success)
            {
                Debug.Log($"[ClientNetworkSync] Sent Ready={isReady} to Host.");
                if (RTSNetworkManager.Instance != null)
                {
                    RTSNetworkManager.Instance.isClientReady = isReady;
                    RTSNetworkManager.Instance.NotifyLobbyStateChanged();
                }
            }
        }
    }

    private IEnumerator PollLobbyStatusCoroutine()
    {
        isLobbyPolling = true;
        string url = $"{GetHostBaseUrl()}/lobby_status";
        float startTime = Time.realtimeSinceStartup;

        using (UnityWebRequest www = UnityWebRequest.Get(url))
        {
            www.timeout = 2;
            yield return www.SendWebRequest();

            if (www.result == UnityWebRequest.Result.Success)
            {
                isConnectedToHost = true;
                currentPingMs = (Time.realtimeSinceStartup - startTime) * 1000f;
                lastPacketReceivedTime = Time.time;

                try
                {
                    string json = www.downloadHandler.text;
                    var status = JsonUtility.FromJson<LobbyStatusDto>(json);
                    if (status != null && RTSNetworkManager.Instance != null)
                    {
                        // If host is listening but does not have client recorded as joined, re-register join automatically
                        if (!status.client_connected && Time.time - lastJoinAttemptTime >= 1.5f && !isJoining)
                        {
                            lastJoinAttemptTime = Time.time;
                            SendJoinRequest();
                        }

                        RTSNetworkManager.Instance.UpdateLobbyStatusFromHost(status.host_ready, status.client_ready, status.client_connected, status.countdown, status.match_started);

                        if (!string.IsNullOrEmpty(status.map_preset) && Enum.TryParse(status.map_preset, out MapPresetId pId))
                        {
                            LobbyNetworkUI.SelectedPresetId = pId;
                        }
                        if (status.seed > 0)
                        {
                            LobbyNetworkUI.SelectedSeed = status.seed;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[ClientNetworkSync] Could not parse lobby status: {ex.Message}");
                }
            }
            else
            {
                isConnectedToHost = false;
            }
        }
        isLobbyPolling = false;
    }

#pragma warning disable 0649
    [Serializable]
    private class LobbyStatusDto
    {
        public bool host_connected;
        public bool client_connected;
        public bool host_ready;
        public bool client_ready;
        public bool match_started;
        public float countdown;
        public string map_preset;
        public uint seed;
    }
#pragma warning restore 0649

    private void InterpolatePositions()
    {
        Unit[] units = FindObjectsByType<Unit>();
        string localId = RTSNetworkManager.Instance != null ? RTSNetworkManager.Instance.localPlayerId : "Player2";

        foreach (var u in units)
        {
            if (u == null || u.IsDead) continue;

            string key = !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name;
            if (targetPositions.TryGetValue(key, out Vector3 targetPos))
            {
                // Align Y to prevent vertical bouncing
                targetPos.y = u.transform.position.y;

                bool isRemote = (u.teamId != localId);
                float dist = Vector3.Distance(u.transform.position, targetPos);

                if (isRemote)
                {
                    if (dist > 2.5f)
                    {
                        // Instant snap on large discrepancy, teleport, or first appearance
                        u.transform.position = targetPos;
                    }
                    else if (dist > 0.05f)
                    {
                        float step = Mathf.Max(u.moveSpeed, 3.5f) * Time.deltaTime * 1.5f;
                        u.transform.position = Vector3.MoveTowards(u.transform.position, targetPos, step);

                        // Smooth rotation towards movement direction
                        Vector3 moveDir = targetPos - u.transform.position;
                        moveDir.y = 0;
                        if (moveDir.sqrMagnitude > 0.001f)
                        {
                            u.transform.rotation = Quaternion.Slerp(u.transform.rotation, Quaternion.LookRotation(moveDir.normalized), Time.deltaTime * 12f);
                        }
                    }
                    else if (targetRotations.TryGetValue(key, out float targetRotY))
                    {
                        u.transform.rotation = Quaternion.Slerp(u.transform.rotation, Quaternion.Euler(0, targetRotY, 0), Time.deltaTime * 8f);
                    }
                }
                else
                {
                    // Locally owned unit: Client has authoritative prediction, only reconcile if severe drift > 2.0m
                    if (dist > 2.0f)
                    {
                        u.transform.position = Vector3.MoveTowards(u.transform.position, targetPos, Time.deltaTime * 2.0f);
                    }
                }
            }

            bool isRemoteUnit = (u.teamId != localId);
            if (isRemoteUnit && targetStates.TryGetValue(key, out string stateStr))
            {
                if (Enum.TryParse<UnitState>(stateStr, true, out var parsedState))
                {
                    u.state = parsedState;
                }
            }
        }
    }

    private IEnumerator FetchHostSnapshotCoroutine()
    {
        isPolling = true;
        string url = GetSnapshotUrl();
        float startTime = Time.realtimeSinceStartup;

        using (UnityWebRequest www = UnityWebRequest.Get(url))
        {
            www.timeout = 2;
            yield return www.SendWebRequest();

            if (www.result == UnityWebRequest.Result.Success)
            {
                isConnectedToHost = true;
                currentPingMs = (Time.realtimeSinceStartup - startTime) * 1000f;
                lastPacketReceivedTime = Time.time;

                string json = www.downloadHandler.text;
                ApplyHostSnapshot(json);
            }
            else
            {
                isConnectedToHost = false;
                if (Time.time - lastPacketReceivedTime > 3f)
                {
                    Debug.LogWarning($"[ClientNetworkSync] ⚠️ Lost connection to Host ({url}): {www.error}");
                }
            }
        }
        isPolling = false;
    }

    private void ApplyHostSnapshot(string json)
    {
        try
        {
            var snap = JsonUtility.FromJson<UnityLiveStateBridge.LiveStateResponse>(json);
            if (snap == null) return;

            // 1. Sync Economy & Resources
            if (snap.resources != null && PlayerEconomy.Instance != null)
            {
                var eco = PlayerEconomy.Instance.GetEconomy("Player2");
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
                            if (tech != null) PlayerEconomy.Instance.CompleteResearch(tech, "Player2");
                        }
                    }

                    PlayerEconomy.Instance.NotifyResourcesChanged();
                }
            }

            // 2. Sync Weather
            if (snap.weather != null && WeatherManager.Instance != null)
            {
                WeatherManager.Instance.SyncFromHost(snap.weather.current_weather, snap.weather.remaining_seconds, snap.weather.next_weather);
            }

            if (!string.IsNullOrEmpty(snap.match_winner) && GameVictoryManager.Instance != null)
            {
                GameVictoryManager.Instance.ApplyHostResult(snap.match_winner, snap.match_surrender);
            }

            // 3. Sync Resource Nodes
            if (snap.resource_nodes != null)
            {
                ResourceNode[] allNodes = FindObjectsByType<ResourceNode>();
                foreach (var nDto in snap.resource_nodes)
                {
                    foreach (var n in allNodes)
                    {
                        if (n != null && n.name == nDto.node_name)
                        {
                            n.amountRemaining = nDto.amount_remaining;
                            n.maxAmount = nDto.max_amount;
                            if (nDto.is_depleted && n.gameObject.activeSelf)
                            {
                                n.gameObject.SetActive(false);
                            }
                            break;
                        }
                    }
                }
            }

            // 4. Sync Units (Prioritize all_units for 100% authoritative multiplayer replication)
            if (snap.all_units != null && snap.all_units.Count > 0)
            {
                HashSet<string> activeHostUnitIds = new HashSet<string>();
                foreach (var uDto in snap.all_units)
                {
                    if (uDto.hp > 0) activeHostUnitIds.Add(uDto.unit_id);
                    string team = !string.IsNullOrEmpty(uDto.team_id)
                        ? uDto.team_id
                        : (uDto.unit_id.StartsWith("Player1") ? "Player1" : (uDto.unit_id.StartsWith("Player2") ? "Player2" : "Unknown"));
                    SyncUnitState(uDto.unit_id, uDto.unit_type, uDto.hp, uDto.max_hp, new Vector3(uDto.pos_x, uDto.pos_y, uDto.pos_z), uDto.rot_y, uDto.state, team);
                }

                // Clean up units that died on Host and are no longer in activeHostUnitIds
                Unit[] allClientUnits = FindObjectsByType<Unit>();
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
                        Debug.Log($"[ClientNetworkSync] 💀 Remote unit '{uid}' missing from host snapshot - destroying on client.");
                        targetPositions.Remove(uid);
                        targetRotations.Remove(uid);
                        targetStates.Remove(uid);
                        cu.TakeDamage(99999);
                    }
                }
            }
            else
            {
                if (snap.own_army != null)
                {
                    foreach (var uDto in snap.own_army)
                    {
                        SyncUnitState(uDto.unit_id, uDto.unit_type, uDto.hp, uDto.max_hp, new Vector3(uDto.pos_x, uDto.pos_y, uDto.pos_z), uDto.rot_y, uDto.state, "Player2");
                    }
                }
                if (snap.visible_enemies != null)
                {
                    foreach (var eDto in snap.visible_enemies)
                    {
                        SyncUnitState(eDto.unit_id, eDto.unit_type, eDto.hp, eDto.max_hp, new Vector3(eDto.pos_x, eDto.pos_y, eDto.pos_z), 0f, "Idle", "Player1");
                    }
                }
            }

            // 6. Sync Buildings (HP, destruction, dynamic spawning)
            if (snap.buildings != null)
            {
                Building[] allBuildings = FindObjectsByType<Building>();
                HashSet<string> activeHostBuildingIds = new HashSet<string>();

                foreach (var bDto in snap.buildings)
                {
                    if (!bDto.is_destroyed && bDto.hp > 0 && !string.IsNullOrEmpty(bDto.building_id))
                    {
                        activeHostBuildingIds.Add(bDto.building_id);
                    }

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
                    if (found == null && bDto.pos_x != 0)
                    {
                        foreach (var b in allBuildings)
                        {
                            if (b != null && Vector3.Distance(b.transform.position, dtoPos) < 0.8f)
                            {
                                found = b;
                                break;
                            }
                        }
                    }

                    if (found != null)
                    {
                        if (string.IsNullOrEmpty(found.buildingId)) found.buildingId = bDto.building_id;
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
                        }
                    }
                    else if (!bDto.is_destroyed && bDto.hp > 0 && bDto.pos_x != 0)
                    {
                        SpawnClientReplicatedBuilding(bDto.building_id, bDto.building_name, bDto.building_type, bDto.team_id, dtoPos, bDto.hp, bDto.max_hp, bDto.is_under_construction);
                    }
                }

                // Destroy any client ghost building missing from active host buildings
                foreach (var cb in allBuildings)
                {
                    if (cb == null || cb.IsDestroyed) continue;
                    if (!activeHostBuildingIds.Contains(cb.buildingId ?? ""))
                    {
                        bool matchesPos = false;
                        foreach (var bDto in snap.buildings)
                        {
                            if (!bDto.is_destroyed && Vector3.Distance(cb.transform.position, new Vector3(bDto.pos_x, bDto.pos_y, bDto.pos_z)) < 0.8f)
                            {
                                matchesPos = true;
                                break;
                            }
                        }

                        if (!matchesPos)
                        {
                            Debug.Log($"[ClientNetworkSync] 💥 Destroying client ghost building '{cb.name}' missing from host snapshot.");
                            cb.TakeDamage(99999);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ClientNetworkSync] Error applying snapshot: {ex.Message}");
        }
    }

    private void SyncUnitState(string unitId, string unitTypeStr, int hp, int maxHp, Vector3 hostPos, float rotY, string stateStr, string teamId)
    {
        Unit[] units = FindObjectsByType<Unit>();
        Unit targetUnit = null;
        foreach (var u in units)
        {
            if (u != null && (u.unitId == unitId || u.name == unitId))
            {
                targetUnit = u;
                break;
            }
        }

        if (targetUnit != null)
        {
            // IsDead reads currentHealth, so the death check must run before hp is copied in.
            if (hp <= 0 || targetUnit.IsDead)
            {
                if (!targetUnit.IsDead) targetUnit.TakeDamage(9999);
                targetPositions.Remove(unitId);
                targetRotations.Remove(unitId);
                targetStates.Remove(unitId);
                return;
            }
            targetUnit.currentHealth = hp;
            targetUnit.maxHealth = maxHp;

            string key = !string.IsNullOrEmpty(targetUnit.unitId) ? targetUnit.unitId : targetUnit.name;
            float dist = Vector3.Distance(targetUnit.transform.position, hostPos);
            if (dist > 2.5f)
            {
                targetUnit.transform.position = hostPos;
            }

            targetPositions[key] = hostPos;
            targetPositions[unitId] = hostPos;
            targetRotations[key] = rotY;
            targetRotations[unitId] = rotY;
            targetStates[key] = stateStr;
            targetStates[unitId] = stateStr;
        }
        else if (hp > 0 && hostPos != Vector3.zero)
        {
            // Spawn unit on client if it was trained on host
            SpawnClientReplicatedUnit(unitId, unitTypeStr, hostPos, rotY, stateStr, teamId); // HP arrives with the next snapshot
        }
    }

    private void SpawnClientReplicatedUnit(string unitId, string unitTypeStr, Vector3 pos, float rotY, string stateStr, string teamId)
    {
        Enum.TryParse<UnitType>(unitTypeStr, out var uType);

        Unit unit = Unit.Create(uType, teamId, pos);
        unit.name = unitId;
        unit.unitId = unitId;
        unit.transform.rotation = Quaternion.Euler(0, rotY, 0);

        targetPositions[unitId] = pos;
        targetRotations[unitId] = rotY;
        targetStates[unitId] = stateStr;
        clientSpawnedTimes[unitId] = Time.time;

        Debug.Log($"[ClientNetworkSync] Spawned replicated unit '{unitId}' ({teamId}) at {pos}");
    }

    private void SpawnClientReplicatedBuilding(string buildingId, string buildingName, string buildingTypeStr, string teamId, Vector3 pos, int hp, int maxHp, bool isUnderConstruction)
    {
        Enum.TryParse<BuildingType>(buildingTypeStr, out var bType);
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = buildingName;
        obj.transform.position = pos;
        Vector3 scale = (bType == BuildingType.TownCenter) ? new Vector3(3f, 2f, 3f) : new Vector3(2.5f, 2f, 2.5f);
        obj.transform.localScale = scale;

        Color teamCol = (teamId == "Player1") ? new Color(0.15f, 0.5f, 0.95f) : new Color(0.9f, 0.2f, 0.2f);
        Renderer r = obj.GetComponent<Renderer>();
        if (r != null) r.material.color = teamCol;

        Building building = null;
        switch (bType)
        {
            case BuildingType.TownCenter:    building = obj.AddComponent<TownCenter>(); break;
            case BuildingType.Barracks:      building = obj.AddComponent<Barracks>(); break;
            case BuildingType.ArcheryRange:  building = obj.AddComponent<ArcheryRange>(); break;
            case BuildingType.Stable:        building = obj.AddComponent<Stable>(); break;
            case BuildingType.SiegeWorkshop: building = obj.AddComponent<SiegeWorkshop>(); break;
            case BuildingType.Observatory:   building = obj.AddComponent<Observatory>(); break;
            case BuildingType.Academy:       building = obj.AddComponent<Academy>(); break;
            default:                         building = obj.AddComponent<Building>(); break;
        }

        building.buildingId = buildingId; // must be set before Start() runs, or Start() assigns a fresh GUID that won't match the host's
        building.teamId = teamId;
        building.buildingType = bType;
        building.currentHealth = hp;
        building.maxHealth = maxHp;
        building.IsUnderConstruction = isUnderConstruction;

        if (WorldDecorator.Instance != null)
        {
            WorldDecorator.Instance.DecorateBuilding(building);
        }

        // P0-3 & Kök Neden #3: Stamp obstacle footprint on client A* grid
        GridManager.Instance?.StampBuildingObstacle(building);

        Debug.Log($"[ClientNetworkSync] Spawned replicated building '{buildingName}' ({bType}, {teamId}) at {pos}");
    }
}
