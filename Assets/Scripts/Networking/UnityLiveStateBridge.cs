using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// UnityLiveStateBridge — Phase 4 Step 4.1 Live State HTTP Server.
/// Master Spec Section 41, 46, 47, 49:
/// Provides lightweight, non-blocking HTTP endpoints (http://127.0.0.1:8765/snapshot)
/// for the Python MCP server and LangGraph AI agent to read real-time, authoritative,
/// fog-filtered game state directly from Unity Play Mode.
/// </summary>
public class UnityLiveStateBridge : MonoBehaviour
{
    public static UnityLiveStateBridge Instance { get; private set; }

    [Header("Server Configuration")]
    public int port = 8765;
    public string urlPrefix = "http://127.0.0.1:8765/";
    public bool isServerRunning => isRunning;

    private HttpListener listener;
    private bool isRunning = false;
    private float lastSnapshotUpdateTime = 0f;
    private const float SnapshotUpdateInterval = 0.1f; // 10Hz snapshot refresh

    // Cached JSON strings built on the Unity Main Thread (100% thread safe, 0ms latency)
    private string cachedSnapshotP1 = "{}";
    private string cachedSnapshotP2 = "{}";
    private string cachedResourcesP1 = "{}";
    private string cachedResourcesP2 = "{}";
    private string cachedArmyP1 = "{}";
    private string cachedArmyP2 = "{}";
    private string cachedEnemiesP1 = "[]";
    private string cachedEnemiesP2 = "[]";
    private string cachedTechP1 = "{}";
    private string cachedTechP2 = "{}";
    private string cachedWeatherP1 = "{}";
    private string cachedWeatherP2 = "{}";
    private string cachedBuildSitesP1 = "{\"build_sites\":[]}";
    private string cachedBuildSitesP2 = "{\"build_sites\":[]}";
    private float lastBuildSitesUpdateTime = -999f;
    private const float BuildSitesUpdateInterval = 2f;
    private const int MaxBuildSitesPerType = 5;
    private const int MaxBuildSiteRadius = 24;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        StartBridgeServer();
    }

    private static readonly System.Collections.Concurrent.ConcurrentQueue<ActionRequestPayload> pendingActionRequests = new System.Collections.Concurrent.ConcurrentQueue<ActionRequestPayload>();

    private struct LobbyActionRequest
    {
        public string action; // "JOIN" or "READY"
        public string playerId;
        public bool isReady;
    }
    private static readonly System.Collections.Concurrent.ConcurrentQueue<LobbyActionRequest> pendingLobbyActions = new System.Collections.Concurrent.ConcurrentQueue<LobbyActionRequest>();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, float> recentlyDeadUnits = new System.Collections.Concurrent.ConcurrentDictionary<string, float>();

    private volatile string cachedMatchTimeStr = "0.0";
    private volatile string cachedCountdownStr = "3.0";
    private volatile bool cachedHostReady = false;
    private volatile bool cachedClientReady = false;
    private volatile bool cachedClientConnected = false;
    private volatile bool cachedMatchStarted = false;
    private volatile bool cachedHostConnected = false;

    private void Update()
    {
        cachedMatchTimeStr = Time.time.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
        if (RTSNetworkManager.Instance != null)
        {
            cachedHostConnected = true;
            cachedClientConnected = RTSNetworkManager.Instance.isClientConnected;
            cachedHostReady = RTSNetworkManager.Instance.isHostReady;
            cachedClientReady = RTSNetworkManager.Instance.isClientReady;
            cachedMatchStarted = RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame;
            cachedCountdownStr = RTSNetworkManager.Instance.countdownTimer.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            cachedHostConnected = false;
            cachedClientConnected = false;
            cachedHostReady = false;
            cachedClientReady = false;
            cachedMatchStarted = false;
            cachedCountdownStr = "3.0";
        }

        while (pendingLobbyActions.TryDequeue(out var lobbyAct))
        {
            if (RTSNetworkManager.Instance != null)
            {
                if (lobbyAct.action == "JOIN")
                {
                    RTSNetworkManager.Instance.RegisterPlayerJoin(lobbyAct.playerId);
                    RTSNetworkManager.Instance.isClientConnected = true;
                    RTSNetworkManager.Instance.NotifyLobbyStateChanged();
                }
                else if (lobbyAct.action == "READY")
                {
                    bool isP2 = lobbyAct.playerId.Equals("Player2", StringComparison.OrdinalIgnoreCase);
                    if (isP2)
                    {
                        RTSNetworkManager.Instance.isClientReady = lobbyAct.isReady;
                    }
                    else
                    {
                        RTSNetworkManager.Instance.isHostReady = lobbyAct.isReady;
                    }
                    RTSNetworkManager.Instance.CheckBothReady();
                    RTSNetworkManager.Instance.NotifyLobbyStateChanged();
                }
            }
        }

        while (pendingActionRequests.TryDequeue(out var req))
        {
            if (req == null) continue;
            if (req.action_type == "MOVE")
            {
                NetworkedActionRequest.Instance?.ExecuteHostMoveValidation(req.player_id, req.unit_id, new Vector3(req.target_x, req.target_y, req.target_z));
            }
            else if (req.action_type == "STOP" || req.action_type == "HOLD_GROUND")
            {
                NetworkedActionRequest.Instance?.ExecuteHostStopValidation(req.player_id, req.unit_id, req.action_type == "HOLD_GROUND" ? req.op_param != 0 : (bool?)null);
            }
            else if (req.action_type == "SURRENDER")
            {
                // The only remote peer is the client; the body's player_id is not trusted to pick the loser.
                if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame)
                    GameVictoryManager.Instance?.Surrender(RTSNetworkManager.Instance.clientPlayerId);
            }
            else if (req.action_type == "ATTACK_UNIT")
            {
                NetworkedActionRequest.Instance?.ExecuteHostAttackUnitValidation(req.player_id, req.unit_id, req.target_id);
            }
            else if (req.action_type == "ATTACK_BUILDING")
            {
                NetworkedActionRequest.Instance?.ExecuteHostAttackBuildingValidation(req.player_id, req.unit_id, req.target_id);
            }
            else if (req.action_type == "GATHER")
            {
                NetworkedActionRequest.Instance?.ExecuteHostGatherValidation(req.player_id, req.unit_id, req.target_id);
            }
            else if (req.action_type == "DROP_OFF")
            {
                NetworkedActionRequest.Instance?.ExecuteHostDropOffValidation(req.player_id, req.unit_id);
            }
            else if (req.action_type == "HARVEST_OBELISK")
            {
                NetworkedActionRequest.Instance?.ExecuteHostHarvestObeliskValidation(req.player_id, req.unit_id, req.target_id);
            }
            else if (req.action_type == "TRAIN")
            {
                if (Enum.TryParse<BuildingType>(req.building_type, out var bType))
                {
                    NetworkedActionRequest.Instance?.ExecuteHostTrainValidation(req.player_id, bType);
                }
            }
            else if (req.action_type == "BUILD")
            {
                if (Enum.TryParse<BuildingType>(req.building_type, out var bType))
                {
                    NetworkedActionRequest.Instance?.ExecuteHostBuildValidation(req.player_id, req.unit_id, bType, new Vector3(req.target_x, req.target_y, req.target_z));
                }
            }
            else if (req.action_type == "RESEARCH")
            {
                NetworkedActionRequest.Instance?.ExecuteHostResearchValidation(req.player_id, req.target_id);
            }
            else if (req.action_type == "CAST_OPERATION")
            {
                NetworkedActionRequest.Instance?.ExecuteHostOperationValidation(req.player_id, req.target_id, req.unit_id, req.op_param);
            }
        }
    }

    private void LateUpdate()
    {
        if (!isRunning) return;

        if (Time.time - lastSnapshotUpdateTime >= SnapshotUpdateInterval)
        {
            lastSnapshotUpdateTime = Time.time;
            RefreshCachedSnapshots();
        }
    }

    private void OnDestroy()
    {
        StopBridgeServer();
    }

    private void OnApplicationQuit()
    {
        StopBridgeServer();
    }

    // ── Server Lifecycle ──────────────────────────────────────────────────

    public void StartBridgeServer()
    {
        if (isRunning) return;

        try
        {
            listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Prefixes.Add($"http://localhost:{port}/");

            // Also attempt to bind to local machine IP for LAN / VPN / WAN play
            string localIp = RTSNetworkManager.Instance != null ? RTSNetworkManager.Instance.GetLocalIPAddress() : "127.0.0.1";
            if (!string.IsNullOrEmpty(localIp) && localIp != "127.0.0.1")
            {
                try
                {
                    listener.Prefixes.Add($"http://{localIp}:{port}/");
                }
                catch { /* Ignore if duplicate */ }
            }

            // Attempt wildcard binding if elevated, otherwise fallback gracefully
            try
            {
                listener.Prefixes.Add($"http://*:{port}/");
            }
            catch { /* Ignore wildcard if non-admin */ }

            listener.Start();
            isRunning = true;

            Task.Run(ListenLoop);
            Debug.Log($"[UnityLiveStateBridge] 🌐 Live Bridge HTTP Server started on port {port} (127.0.0.1, {localIp})");
        }
        catch (Exception ex)
        {
            // If wildcard caused failure, retry with just 127.0.0.1 and local IP
            try
            {
                listener = new HttpListener();
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                listener.Prefixes.Add($"http://localhost:{port}/");
                string localIp = RTSNetworkManager.Instance != null ? RTSNetworkManager.Instance.GetLocalIPAddress() : "127.0.0.1";
                if (!string.IsNullOrEmpty(localIp) && localIp != "127.0.0.1")
                {
                    listener.Prefixes.Add($"http://{localIp}:{port}/");
                }
                listener.Start();
                isRunning = true;
                Task.Run(ListenLoop);
                Debug.Log($"[UnityLiveStateBridge] 🌐 Live Bridge HTTP Server started on fallback prefixes (127.0.0.1:{port}, {localIp}:{port})");
                return;
            }
            catch (Exception) { /* Handled below */ }

            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                Debug.Log($"[UnityLiveStateBridge] ℹ️ Secondary Instance (Client / Player2 Mode) active. Live HTTP Server is served by Host on port {port}.");
            }
            else
            {
                Debug.LogWarning($"[UnityLiveStateBridge] Port {port} listener active on existing process: {ex.Message}");
            }
            isRunning = false;
        }
    }

    public void StopBridgeServer()
    {
        if (!isRunning) return;

        isRunning = false;
        try
        {
            if (listener != null)
            {
                listener.Stop();
                listener.Close();
                listener = null;
            }
            Debug.Log("[UnityLiveStateBridge] 🛑 Live Bridge HTTP Server stopped.");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[UnityLiveStateBridge] Error closing listener: {ex.Message}");
        }
    }

    // ── Request Dispatcher (Background Thread) ───────────────────────────

    private async Task ListenLoop()
    {
        while (isRunning && listener != null && listener.IsListening)
        {
            try
            {
                HttpListenerContext context = await listener.GetContextAsync();
                _ = Task.Run(() => ProcessHttpRequest(context));
            }
            catch (HttpListenerException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex)
            {
                if (isRunning)
                    Debug.LogWarning($"[UnityLiveStateBridge] Request error: {ex.Message}");
            }
        }
    }

    private void ProcessHttpRequest(HttpListenerContext context)
    {
        try
        {
            var request = context.Request;
            var response = context.Response;

            response.ContentType = "application/json; charset=utf-8";

            // Security boundary: Unity and the MCP server never send Origin; a browser page always does.
            // No CORS headers, so a web page can neither read state nor drive the host.
            if (!string.IsNullOrEmpty(request.Headers["Origin"]))
            {
                response.StatusCode = (int)HttpStatusCode.Forbidden;
                response.Close();
                return;
            }

            string path = request.Url.AbsolutePath.ToLowerInvariant();
            // Security boundary: the only remote peer is the client (Player2). A LAN caller can never
            // claim Player1 (host view/actions); loopback callers are the host machine (MCP, same-PC test).
            bool remote = request.RemoteEndPoint == null || !IPAddress.IsLoopback(request.RemoteEndPoint.Address);
            // MCP tools send player=1|2; action/lobby callers send player_id=PlayerN.
            string playerId = remote ? "Player2"
                : request.QueryString["player_id"] ?? (request.QueryString["player"] == "2" ? "Player2" : "Player1");
            bool isP2 = playerId.Equals("Player2", StringComparison.OrdinalIgnoreCase);

            string responseJson;
            string matchTimeStr = cachedMatchTimeStr;
            string countdownStr = cachedCountdownStr;

            switch (path)
            {
                case "/":
                case "/health":
                case "/status":
                    responseJson = $"{{\"status\":\"ok\",\"game\":\"CSE-377 RTS\",\"server_time\":\"{DateTime.UtcNow:o}\",\"match_time\":{matchTimeStr},\"port\":{port}}}";
                    break;

                case "/join":
                case "/connect":
                    pendingLobbyActions.Enqueue(new LobbyActionRequest { action = "JOIN", playerId = playerId });
                    cachedClientConnected = true;
                    responseJson = $"{{\"status\":\"joined\",\"player_id\":\"{playerId}\",\"is_client_connected\":true,\"is_host_ready\":{(cachedHostReady ? "true" : "false")},\"is_client_ready\":{(cachedClientReady ? "true" : "false")},\"countdown\":{countdownStr}}}";
                    break;

                case "/ready":
                    string readyVal = request.QueryString["ready"] ?? "true";
                    bool isReady = bool.TryParse(readyVal, out bool r) ? r : true;
                    pendingLobbyActions.Enqueue(new LobbyActionRequest { action = "READY", playerId = playerId, isReady = isReady });
                    if (isP2) cachedClientReady = isReady;
                    else cachedHostReady = isReady;
                    responseJson = $"{{\"status\":\"ok\",\"player_id\":\"{playerId}\",\"is_ready\":{isReady.ToString().ToLowerInvariant()},\"is_host_ready\":{(cachedHostReady ? "true" : "false")},\"is_client_ready\":{(cachedClientReady ? "true" : "false")},\"countdown\":{countdownStr}}}";
                    break;

                case "/lobby_status":
                    bool hConn = cachedHostConnected || (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority);
                    bool cConn = cachedClientConnected || (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.isClientConnected);
                    bool hReady = cachedHostReady || (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.isHostReady);
                    bool cReady = cachedClientReady || (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.isClientReady);
                    bool mStart = cachedMatchStarted || (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState == NetworkLobbyState.InGame);
                    string cdown = RTSNetworkManager.Instance != null ? RTSNetworkManager.Instance.countdownTimer.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) : countdownStr;
                    responseJson = $"{{\"host_connected\":{(hConn ? "true" : "false")},\"client_connected\":{(cConn ? "true" : "false")},\"host_ready\":{(hReady ? "true" : "false")},\"client_ready\":{(cReady ? "true" : "false")},\"match_started\":{(mStart ? "true" : "false")},\"countdown\":{cdown},\"map_preset\":\"{LobbyNetworkUI.SelectedPresetId}\",\"seed\":{LobbyNetworkUI.SelectedSeed}}}";
                    break;

                case "/action_request":
                    if (request.HttpMethod == "POST")
                    {
                        using (var reader = new StreamReader(request.InputStream, request.ContentEncoding))
                        {
                            string jsonPayload = reader.ReadToEnd();
                            var payload = JsonUtility.FromJson<ActionRequestPayload>(jsonPayload);
                            if (payload != null)
                            {
                                if (remote) payload.player_id = playerId;
                                pendingActionRequests.Enqueue(payload);
                                responseJson = "{\"status\":\"queued\"}";
                                Debug.Log($"[UnityLiveStateBridge] 📨 Queued HTTP Action: {payload.action_type} for {payload.player_id} / unit: {payload.unit_id}");
                            }
                            else
                            {
                                responseJson = "{\"status\":\"error\",\"message\":\"invalid json payload\"}";
                            }
                        }
                    }
                    else
                    {
                        responseJson = "{\"status\":\"error\",\"message\":\"use POST for /action_request\"}";
                    }
                    break;

                case "/snapshot":
                    responseJson = isP2 ? cachedSnapshotP2 : cachedSnapshotP1;
                    break;

                case "/resources":
                    responseJson = isP2 ? cachedResourcesP2 : cachedResourcesP1;
                    break;

                case "/army":
                    responseJson = isP2 ? cachedArmyP2 : cachedArmyP1;
                    break;

                case "/enemies":
                    responseJson = isP2 ? cachedEnemiesP2 : cachedEnemiesP1;
                    break;

                case "/tech":
                case "/technology":
                    responseJson = isP2 ? cachedTechP2 : cachedTechP1;
                    break;

                case "/weather":
                    responseJson = isP2 ? cachedWeatherP2 : cachedWeatherP1;
                    break;

                case "/build_sites":
                    responseJson = isP2 ? cachedBuildSitesP2 : cachedBuildSitesP1;
                    break;

                default:
                    response.StatusCode = (int)HttpStatusCode.NotFound;
                    responseJson = $"{{\"error\":\"Not Found\",\"path\":\"{path}\"}}";
                    break;
            }

            byte[] buffer = Encoding.UTF8.GetBytes(responseJson);
            response.ContentLength64 = buffer.Length;
            using (Stream output = response.OutputStream)
            {
                output.Write(buffer, 0, buffer.Length);
            }
        }
        catch (Exception)
        {
            try { context.Response.Close(); } catch { }
        }
    }

    // ── Main Thread Snapshot Builder ─────────────────────────────────────

    private void RefreshCachedSnapshots()
    {
        string matchId = RTSNetworkManager.Instance != null ? RTSNetworkManager.Instance.roomName : "IkiMasa_Room_1";

        // Build Player1 Snapshot
        var snapP1 = VisibilityService.FilterFor("Player1", matchId);
        var respP1 = BuildResponseDto("Player1", snapP1);
        cachedSnapshotP1 = JsonUtility.ToJson(respP1);
        cachedResourcesP1 = JsonUtility.ToJson(respP1.resources);
        cachedArmyP1 = JsonUtility.ToJson(ArmyWithUnits(respP1));
        cachedEnemiesP1 = JsonUtility.ToJson(new VisibleEnemyListWrapper { visible_enemies = respP1.visible_enemies });
        cachedTechP1 = JsonUtility.ToJson(respP1.technologies);

        // Build Player2 Snapshot
        var snapP2 = VisibilityService.FilterFor("Player2", matchId);
        var respP2 = BuildResponseDto("Player2", snapP2);
        cachedSnapshotP2 = JsonUtility.ToJson(respP2);
        cachedResourcesP2 = JsonUtility.ToJson(respP2.resources);
        cachedArmyP2 = JsonUtility.ToJson(ArmyWithUnits(respP2));
        cachedEnemiesP2 = JsonUtility.ToJson(new VisibleEnemyListWrapper { visible_enemies = respP2.visible_enemies });
        cachedTechP2 = JsonUtility.ToJson(respP2.technologies);

        cachedWeatherP1 = JsonUtility.ToJson(respP1.weather);
        cachedWeatherP2 = JsonUtility.ToJson(respP2.weather);

        // Placement scans are far heavier than the 10 Hz snapshot and change only with buildings/fog.
        if (Time.time - lastBuildSitesUpdateTime >= BuildSitesUpdateInterval)
        {
            lastBuildSitesUpdateTime = Time.time;
            cachedBuildSitesP1 = JsonUtility.ToJson(BuildSitesFor("Player1"));
            cachedBuildSitesP2 = JsonUtility.ToJson(BuildSitesFor("Player2"));
        }
    }

    /// <summary>
    /// Valid BUILD target tiles per constructible building type, nearest to the player's Town Center first.
    /// Uses the same BuildingPlacementManager.IsPlacementLocationValid(tile) the ActionPlan validator runs,
    /// so any returned tile passes validation at scan time. Tiles the team has never explored are left out
    /// (no fog leak). Grid-tile convention: 0-based column/row, same as ActionPlan target_tile.
    /// </summary>
    private BuildSitesDto BuildSitesFor(string teamId)
    {
        var dto = new BuildSitesDto { player_id = teamId, build_sites = new List<BuildSiteDto>() };
        var gm = GridManager.Instance;
        if (gm == null || PlayerEconomy.Instance == null) return dto;

        Building townCenter = null;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b != null && !b.IsDestroyed && b.teamId == teamId && b.buildingType == BuildingType.TownCenter) { townCenter = b; break; }
        }
        if (townCenter == null) return dto;

        int w = gm.gridSizeX, h = gm.gridSizeY;
        float cell = gm.nodeRadius * 2f;
        Vector2Int origin = CoordinateUtility.WorldToGrid(townCenter.transform.position, w, h, cell);
        var fog = FogOfWarManager.Instance;

        foreach (BuildingType type in Enum.GetValues(typeof(BuildingType)))
        {
            var def = GameData.GetBuilding(type);
            if (def.isStartingBuilding) continue;

            var site = new BuildSiteDto { building_type = type.ToString(), tiles = new List<BuildTileDto>() };
            site.can_start = BuildingPlacementManager.CanStartBuilding(type, teamId, out string reason);
            site.reason = reason ?? "";

            for (int r = 1; r <= MaxBuildSiteRadius && site.tiles.Count < MaxBuildSitesPerType; r++)
            {
                for (int dx = -r; dx <= r && site.tiles.Count < MaxBuildSitesPerType; dx++)
                {
                    for (int dy = -r; dy <= r && site.tiles.Count < MaxBuildSitesPerType; dy++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue; // ring perimeter only
                        var tile = new Vector2Int(origin.x + dx, origin.y + dy);
                        if (!BuildingPlacementManager.IsPlacementLocationValid(type, tile, teamId, out _)) continue;
                        if (fog != null && fog.GetTileStateAtWorldPos(teamId, CoordinateUtility.GridToWorld(tile, w, h, cell)) == FogState.Unexplored) continue;
                        if (OverlapsListedSite(site.tiles, tile, def.footprintTiles)) continue;
                        site.tiles.Add(new BuildTileDto { x = tile.x, y = tile.y });
                    }
                }
            }
            dto.build_sites.Add(site);
        }
        return dto;
    }

    // Spread the suggestions out: two listed tiles for one type never describe overlapping footprints.
    private static bool OverlapsListedSite(List<BuildTileDto> listed, Vector2Int tile, int footprint)
    {
        foreach (var t in listed)
            if (Mathf.Abs(t.x - tile.x) < footprint && Mathf.Abs(t.y - tile.y) < footprint) return true;
        return false;
    }

    private LiveStateResponse BuildResponseDto(string playerId, AiSafeSnapshot snap)
    {
        var resp = new LiveStateResponse
        {
            timestamp = DateTime.UtcNow.ToString("o"),
            match_id = snap.matchId,
            player_id = playerId,
            snapshot_version = snap.snapshotVersion,
            resources = new LiveResourcesDto
            {
                food = snap.food,
                wood = snap.wood,
                gold = snap.gold,
                number_essence = PlayerEconomy.Instance != null ? PlayerEconomy.Instance.GetEconomy(playerId).numberEssence : 0,
                current_population = snap.currentPopulation,
                population_cap = snap.populationCap,
                current_age = snap.currentAge
            },
            army_counts = CalculateArmyCounts(playerId),
            own_army = new List<LiveUnitDto>(),
            visible_enemies = new List<LiveVisibleEnemyDto>(),
            all_units = BuildAllLiveUnitDtos(),
            buildings = BuildLiveBuildingDtos(),
            resource_nodes = BuildLiveResourceNodeDtos(),
            technologies = new LiveTechDto
            {
                current_age = snap.currentAge,
                researched = GetResearchedTechNames(playerId),
                unlocked_operations = GetUnlockedOperations(snap.currentAge),
                population_cap = snap.populationCap
            },
            weather = new LiveWeatherDto
            {
                zone = snap.weather?.zone ?? "contested_center",
                current_weather = snap.weather?.currentWeather ?? "Clear",
                remaining_seconds = snap.weather?.remainingSeconds ?? 0,
                next_weather = snap.weather?.nextWeather ?? "Clear",
                forecast_available = snap.weather?.forecastAvailable ?? false
            },
            match_winner = GameVictoryManager.Instance != null ? GameVictoryManager.Instance.Winner ?? "" : "",
            match_surrender = GameVictoryManager.Instance != null && GameVictoryManager.Instance.EndedBySurrender
        };

        if (snap.ownArmy != null)
        {
            foreach (var u in snap.ownArmy)
            {
                resp.own_army.Add(new LiveUnitDto
                {
                    unit_id = u.unitId,
                    unit_type = u.unitType,
                    hp = u.hp,
                    max_hp = u.maxHp,
                    value = u.value,
                    grid_x = u.gridPosition.x,
                    grid_y = u.gridPosition.y,
                    pos_x = u.worldPosition.x,
                    pos_y = u.worldPosition.y,
                    pos_z = u.worldPosition.z,
                    state = u.currentState
                });
            }
        }

        if (snap.visibleEnemies != null)
        {
            foreach (var e in snap.visibleEnemies)
            {
                resp.visible_enemies.Add(new LiveVisibleEnemyDto
                {
                    unit_id = e.unitId,
                    unit_type = e.unitType,
                    hp = e.hp,
                    max_hp = e.maxHp,
                    value = e.value,
                    value_revealed = e.valueRevealed,
                    zone = e.zone,
                    pos_x = e.worldPosition.x,
                    pos_y = e.worldPosition.y,
                    pos_z = e.worldPosition.z
                });
            }
        }

        return resp;
    }

    private List<LiveUnitDto> BuildAllLiveUnitDtos()
    {
        List<LiveUnitDto> list = new List<LiveUnitDto>();
        Unit[] allUnits = FindObjectsByType<Unit>();
        HashSet<string> aliveIds = new HashSet<string>();

        foreach (var u in allUnits)
        {
            if (u == null) continue;
            string uid = !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name;
            if (u.IsDead)
            {
                recentlyDeadUnits[uid] = Time.time + 2.0f;
                continue;
            }

            aliveIds.Add(uid);
            list.Add(new LiveUnitDto
            {
                unit_id = uid,
                unit_type = u.unitType.ToString(),
                team_id = u.teamId,
                hp = u.currentHealth,
                max_hp = u.maxHealth,
                value = u.unitValue,
                grid_x = 0,
                grid_y = 0,
                pos_x = u.transform.position.x,
                pos_y = u.transform.position.y,
                pos_z = u.transform.position.z,
                rot_y = u.transform.eulerAngles.y,
                state = u.state.ToString()
            });
        }

        // Emit recently dead units with hp = 0 so clients receive an explicit death signal
        foreach (var kvp in recentlyDeadUnits)
        {
            if (aliveIds.Contains(kvp.Key))
            {
                recentlyDeadUnits.TryRemove(kvp.Key, out _);
                continue;
            }
            if (Time.time <= kvp.Value)
            {
                list.Add(new LiveUnitDto
                {
                    unit_id = kvp.Key,
                    unit_type = "Dead",
                    team_id = kvp.Key.StartsWith("Player1") ? "Player1" : "Player2",
                    hp = 0,
                    max_hp = 1,
                    value = 0,
                    grid_x = 0,
                    grid_y = 0,
                    pos_x = 0,
                    pos_y = 0,
                    pos_z = 0,
                    rot_y = 0,
                    state = "Dead"
                });
            }
            else
            {
                recentlyDeadUnits.TryRemove(kvp.Key, out _);
            }
        }

        return list;
    }

    private List<LiveBuildingDto> BuildLiveBuildingDtos()
    {
        List<LiveBuildingDto> list = new List<LiveBuildingDto>();
        Building[] allBuildings = FindObjectsByType<Building>();
        foreach (var b in allBuildings)
        {
            if (b == null) continue;
            list.Add(new LiveBuildingDto
            {
                building_id = b.buildingId,
                building_name = b.name,
                building_type = b.buildingType.ToString(),
                team_id = b.teamId,
                hp = b.currentHealth,
                max_hp = b.maxHealth,
                is_destroyed = b.IsDestroyed,
                is_under_construction = b.IsUnderConstruction,
                pos_x = b.transform.position.x,
                pos_y = b.transform.position.y,
                pos_z = b.transform.position.z
            });
        }
        return list;
    }

    private List<LiveResourceNodeDto> BuildLiveResourceNodeDtos()
    {
        List<LiveResourceNodeDto> list = new List<LiveResourceNodeDto>();
        ResourceNode[] allNodes = FindObjectsByType<ResourceNode>();
        foreach (var n in allNodes)
        {
            if (n == null) continue;
            list.Add(new LiveResourceNodeDto
            {
                node_name = n.name,
                resource_type = n.resourceType.ToString(),
                amount_remaining = n.amountRemaining,
                max_amount = n.maxAmount,
                is_depleted = n.IsDepleted,
                pos_x = n.transform.position.x,
                pos_y = n.transform.position.y,
                pos_z = n.transform.position.z
            });
        }
        return list;
    }

    // /army adds own unit ids so an AI plan can name a friendly CAST_OPERATION target by Unit.unitId.
    private static LiveArmyDto ArmyWithUnits(LiveStateResponse resp)
    {
        var c = resp.army_counts;
        return new LiveArmyDto
        {
            worker = c.worker, spearman = c.spearman, archer = c.archer, cavalry = c.cavalry,
            siege = c.siege, numeric_adept = c.numeric_adept, units = resp.own_army
        };
    }

    private LiveArmyCountsDto CalculateArmyCounts(string playerId)
    {
        var counts = new LiveArmyCountsDto();
        Unit[] allUnits = FindObjectsByType<Unit>();
        foreach (var u in allUnits)
        {
            if (u == null || u.teamId != playerId || u.IsDead) continue;

            switch (u.unitType)
            {
                case UnitType.Worker:       counts.worker++; break;
                case UnitType.Spearman:     counts.spearman++; break;
                case UnitType.Archer:       counts.archer++; break;
                case UnitType.Cavalry:      counts.cavalry++; break;
                case UnitType.Siege:        counts.siege++; break;
                case UnitType.NumericAdept: counts.numeric_adept++; break;
            }
        }
        return counts;
    }

    private List<string> GetResearchedTechNames(string playerId)
    {
        return new List<string>(PlayerEconomy.Instance.GetEconomy(playerId).researched);
    }

    private List<string> GetUnlockedOperations(int age)
    {
        var ops = new List<string>();
        foreach (var op in GameData.Operations)
        {
            if (op.age <= age) ops.Add(op.name);
        }
        return ops;
    }

    // ── Serializable DTO Classes ──────────────────────────────────────────

    [Serializable]
    public class LiveStateResponse
    {
        public string timestamp;
        public string match_id;
        public string player_id;
        public int snapshot_version;
        public LiveResourcesDto resources;
        public LiveArmyCountsDto army_counts;
        public List<LiveUnitDto> own_army;
        public List<LiveVisibleEnemyDto> visible_enemies;
        public List<LiveUnitDto> all_units;
        public List<LiveBuildingDto> buildings;
        public List<LiveResourceNodeDto> resource_nodes;
        public LiveTechDto technologies;
        public LiveWeatherDto weather;
        public string match_winner;
        public bool match_surrender;
    }

    [Serializable]
    public class LiveBuildingDto
    {
        public string building_id;
        public string building_name;
        public string building_type;
        public string team_id;
        public int hp;
        public int max_hp;
        public bool is_destroyed;
        public bool is_under_construction;
        public float pos_x;
        public float pos_y;
        public float pos_z;
    }

    [Serializable]
    public class LiveResourceNodeDto
    {
        public string node_name;
        public string resource_type;
        public int amount_remaining;
        public int max_amount;
        public bool is_depleted;
        public float pos_x;
        public float pos_y;
        public float pos_z;
    }

    [Serializable]
    public class LiveResourcesDto
    {
        public int food;
        public int wood;
        public int gold;
        public int number_essence;
        public int current_population;
        public int population_cap;
        public int current_age;
    }

    [Serializable]
    public class LiveArmyCountsDto
    {
        public int worker;
        public int spearman;
        public int archer;
        public int cavalry;
        public int siege;
        public int numeric_adept;
    }

    [Serializable]
    public class LiveArmyDto : LiveArmyCountsDto
    {
        public List<LiveUnitDto> units;
    }

    [Serializable]
    public class LiveUnitDto
    {
        public string unit_id;
        public string unit_type;
        public string team_id;
        public int hp;
        public int max_hp;
        public int value;
        public int grid_x;
        public int grid_y;
        public float pos_x;
        public float pos_y;
        public float pos_z;
        public float rot_y;
        public string state;
    }

    [Serializable]
    public class LiveVisibleEnemyDto
    {
        public string unit_id;
        public string unit_type;
        public int hp;
        public int max_hp;
        public int value;
        public bool value_revealed;
        public string zone;
        public float pos_x;
        public float pos_y;
        public float pos_z;
    }

    [Serializable]
    public class LiveTechDto
    {
        public int current_age;
        public List<string> researched;
        public List<string> unlocked_operations;
        public int population_cap;
    }

    [Serializable]
    public class LiveWeatherDto
    {
        public string zone;
        public string current_weather;
        public int remaining_seconds;
        public string next_weather;
        public bool forecast_available;
    }

    [Serializable]
    private class VisibleEnemyListWrapper
    {
        public List<LiveVisibleEnemyDto> visible_enemies;
    }

    [Serializable]
    public class BuildTileDto
    {
        public int x;
        public int y;
    }

    [Serializable]
    public class BuildSiteDto
    {
        public string building_type;
        public bool can_start;      // age, prerequisites and cost (BuildingPlacementManager.CanStartBuilding)
        public string reason;       // why can_start is false, else empty
        public List<BuildTileDto> tiles;
    }

    [Serializable]
    public class BuildSitesDto
    {
        public string player_id;
        public List<BuildSiteDto> build_sites;
    }
}
