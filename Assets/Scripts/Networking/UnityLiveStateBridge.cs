using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// UnityLiveStateBridge — Phase 4 Step 4.1 Live State HTTP Server.
/// Master Spec Section 41, 46, 47, 49:
/// Provides lightweight, non-blocking HTTP endpoints (http://127.0.0.1:8765/snapshot)
/// for the Python MCP server and AI agent to read real-time, authoritative,
/// fog-filtered game state directly from Unity Play Mode.
/// Host only (A4): a client PC runs no bridge; its AI questions reach the host's AI service over Fusion.
/// </summary>
public class UnityLiveStateBridge : MonoBehaviour
{
    public static UnityLiveStateBridge Instance { get; private set; }

    [Header("Server Configuration")]
    public int port = 8765;
    public string urlPrefix = "http://127.0.0.1:8765/";
    public bool isServerRunning => serving;

    private HttpListener listener;
    private bool isRunning = false;
    // Stop/Start only toggle this: Mono's HttpListener keeps the port after Close once it has served a request, so a
    // reopened listener cannot bind (Leave → solo/host lost the AI bridge). The socket closes on destroy/quit only.
    private volatile bool serving;
    private float lastSnapshotUpdateTime = 0f;
    private const float SnapshotUpdateInterval = 0.1f; // 10Hz snapshot refresh, only while a remote peer or the HTTP bridge is reading (a 200-unit refresh allocates ~1 MB)
    private const long HttpActiveMs = 5000;
    // Written on the main thread, read by request threads. Identity comes from the session, never from a request.
    private volatile string localTeam = "Player1";
    private bool IsHostBridge => RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.IsHostAuthority;
    private long lastHttpTick = long.MinValue / 2;
    private long lastRefreshTick;
    private static long NowMs() => DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;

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
    private volatile string cachedEventsP1 = "{\"events\":[]}";
    private volatile string cachedEventsP2 = "{\"events\":[]}";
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

    // Only the host (or an offline match) serves; a client never opens the port.
    private void Start()
    {
        if (IsHostBridge) StartBridgeServer();
    }

    // ── Request tickets (A4, plan §3.3) ──────────────────────────────────
    // Security boundary: the host's AiRequestRouter issues one ticket per AI question for the asking connection's team.
    // A request carrying a valid ticket reads that team's fog-filtered view; no ticket → the local team only.
    public const string TicketHeader = "X-NumerForge-Ticket";
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string team, long expiresMs)> tickets =
        new System.Collections.Concurrent.ConcurrentDictionary<string, (string, long)>();

    public static string IssueTicket(string team, float seconds)
    {
        var bytes = new byte[16];
        using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
        string ticket = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        long now = NowMs();
        foreach (var kv in tickets) if (kv.Value.expiresMs < now) tickets.TryRemove(kv.Key, out _);
        tickets[ticket] = (team, now + (long)(seconds * 1000f));
        return ticket;
    }

    public static void RevokeTicket(string ticket)
    {
        if (ticket != null) tickets.TryRemove(ticket, out _);
    }

    private static bool TryResolveTicket(string ticket, out string team)
    {
        team = null;
        if (!tickets.TryGetValue(ticket, out var entry) || entry.expiresMs < NowMs()) return false;
        team = entry.team;
        return true;
    }

    // Evaluation: a plan validated by the real GameActionValidator on the main thread; never executed.
    private static readonly System.Collections.Concurrent.ConcurrentQueue<(string json, string team, TaskCompletionSource<string> done)> pendingValidations =
        new System.Collections.Concurrent.ConcurrentQueue<(string, string, TaskCompletionSource<string>)>();

    [Serializable] private class PlanCheckDto { public string action_type; public bool valid; public string code; public string message; }
    [Serializable] private class PlanValidationDto { public string player_id; public bool all_valid; public List<PlanCheckDto> results = new List<PlanCheckDto>(); }

    private static string ValidatePlanJson(string json, string team)
    {
        var dto = new PlanValidationDto { player_id = team };
        ActionPlanData plan = null;
        try { plan = JsonUtility.FromJson<ActionPlanData>(json); } catch (ArgumentException) { }
        if (plan == null) return JsonUtility.ToJson(dto);
        plan.Normalize();
        plan.actions = GoalMacros.Expand(plan.actions, team);
        var (allValid, results) = GameActionValidator.ValidatePlan(plan.actions, null, team);
        dto.all_valid = allValid;
        for (int i = 0; i < results.Count; i++)
            dto.results.Add(new PlanCheckDto
            {
                action_type = plan.actions != null && i < plan.actions.Count ? plan.actions[i].actionType : "",
                valid = results[i].IsValid, code = results[i].RejectionCode, message = results[i].Message
            });
        return JsonUtility.ToJson(dto);
    }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string view, string id), (float until, string owner)> recentlyDeadUnits = new System.Collections.Concurrent.ConcurrentDictionary<(string, string), (float, string)>();

    private volatile string cachedMatchTimeStr = "0.0";

    // Security/stability boundary: ProcessHttpRequest runs on a pool thread and reads only these main-thread caches.
    private void Update()
    {
        if (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam)) localTeam = SelectionManager.Instance.playerTeam;
        cachedMatchTimeStr = Time.time.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);

        while (pendingValidations.TryDequeue(out var v))
        {
            try { v.done.TrySetResult(ValidatePlanJson(v.json, v.team)); }
            catch (Exception ex) { v.done.TrySetException(ex); }
        }

    }

    private void LateUpdate()
    {
        // Multiplayer does not depend on the optional localhost AI listener binding successfully.
        if (!IsHostBridge) return;

        var fusion = FusionSession.Instance;
        bool consumed = (fusion != null && fusion.Runner != null && fusion.Runner.IsRunning && fusion.Runner.ActivePlayers.Count() > 1)
            || NowMs() - Interlocked.Read(ref lastHttpTick) < HttpActiveMs;
        // A peer's ack means it is idle: refresh early (min 50 ms apart) so its next snapshot is not up to a tick old.
        float since = Time.unscaledTime - lastSnapshotUpdateTime;
        if (consumed && (since >= SnapshotUpdateInterval || (since >= 0.05f && fusion != null && fusion.WantFreshSnapshot)))
        {
            lastSnapshotUpdateTime = Time.unscaledTime;
            RefreshCachedSnapshots();
            Interlocked.Exchange(ref lastRefreshTick, NowMs());
        }
    }

    /// <summary>Lobby return: pause and drop the last match's views. The bridge is never destroyed mid-session, because
    /// Mono keeps the port after Close and a recreated bridge could not bind it (the next match had no live data).</summary>
    public void ResetForLobby()
    {
        serving = false;
        recentlyDeadUnits.Clear();
        cachedSnapshotP1 = cachedSnapshotP2 = cachedResourcesP1 = cachedResourcesP2 = cachedArmyP1 = cachedArmyP2 = "{}";
        cachedTechP1 = cachedTechP2 = cachedWeatherP1 = cachedWeatherP2 = "{}";
        cachedEnemiesP1 = cachedEnemiesP2 = "[]";
        cachedEventsP1 = cachedEventsP2 = "{\"events\":[]}";
        cachedBuildSitesP1 = cachedBuildSitesP2 = "{\"build_sites\":[]}";
        lastSnapshotUpdateTime = 0f;
        lastBuildSitesUpdateTime = -999f;
    }

    private void OnDestroy()
    {
        CloseListener();
        recentlyDeadUnits.Clear();
    }

    private void OnApplicationQuit()
    {
        CloseListener();
    }

    // ── Server Lifecycle ──────────────────────────────────────────────────

    public void StartBridgeServer()
    {
        if (isRunning)
        {
            if (!serving) Debug.Log($"[UnityLiveStateBridge] Live Bridge HTTP Server resumed on 127.0.0.1:{port}");
            serving = true;
            return;
        }

        // Security boundary: loopback only. The bridge serves the local AI/MCP stack; peers talk over Fusion.
        try
        {
            listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Prefixes.Add($"http://localhost:{port}/");
            listener.Start();
            isRunning = true;
            serving = true;
            Task.Run(ListenLoop);
            Debug.Log($"[UnityLiveStateBridge] Live Bridge HTTP Server started on 127.0.0.1:{port}");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[UnityLiveStateBridge] Port {port} unavailable: {ex.Message}");
            isRunning = false;
        }
    }

    public void StopBridgeServer()
    {
        if (!serving) return;
        serving = false;
        Debug.Log("[UnityLiveStateBridge] Live Bridge HTTP Server paused.");
    }

    private void CloseListener()
    {
        serving = false;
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
            if (!serving)
            {
                response.StatusCode = (int)HttpStatusCode.ServiceUnavailable;
                response.Close();
                return;
            }

            string path = request.Url.AbsolutePath.ToLowerInvariant();
            // Security boundary: the team comes from the router's ticket, else it is the local session's team. The query
            // string may name a team (MCP tools send player=1|2, the evaluation runner player_id=PlayerN) but never
            // selects one.
            string playerId = localTeam;
            string ticket = request.Headers[TicketHeader];
            if (!string.IsNullOrEmpty(ticket) && !TryResolveTicket(ticket, out playerId))
            {
                response.StatusCode = (int)HttpStatusCode.Forbidden;
                byte[] expired = Encoding.UTF8.GetBytes("{\"error\":\"unknown or expired AI request ticket\"}");
                response.ContentLength64 = expired.Length;
                using (Stream o = response.OutputStream) o.Write(expired, 0, expired.Length);
                return;
            }
            string requested = request.QueryString["player_id"] ?? (request.QueryString["player"] == "2" ? "Player2" : request.QueryString["player"] == "1" ? "Player1" : null);
            if (requested != null && !requested.Equals(playerId, StringComparison.OrdinalIgnoreCase))
            {
                response.StatusCode = (int)HttpStatusCode.Forbidden;
                byte[] denied = Encoding.UTF8.GetBytes("{\"error\":\"bridge serves the local player's team only\"}");
                response.ContentLength64 = denied.Length;
                using (Stream o = response.OutputStream) o.Write(denied, 0, denied.Length);
                return;
            }
            bool isP2 = playerId == "Player2";

            string responseJson;
            string matchTimeStr = cachedMatchTimeStr;
            // Cold cache: wake the main-thread refresh and wait for it, so the first reader never gets a stale or "{}" snapshot.
            long before = Interlocked.Read(ref lastRefreshTick);
            bool cold = NowMs() - Interlocked.Read(ref lastHttpTick) >= HttpActiveMs;
            Interlocked.Exchange(ref lastHttpTick, NowMs());
            for (int i = 0; cold && i < 50 && Interlocked.Read(ref lastRefreshTick) == before; i++) Thread.Sleep(10);

            switch (path)
            {
                case "/":
                case "/health":
                case "/status":
                    responseJson = $"{{\"status\":\"ok\",\"game\":\"CSE-377 RTS\",\"server_time\":\"{DateTime.UtcNow:o}\",\"match_time\":{matchTimeStr},\"port\":{port}}}";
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

                case "/events":
                    responseJson = isP2 ? cachedEventsP2 : cachedEventsP1;
                    break;

                case "/build_sites":
                    responseJson = isP2 ? cachedBuildSitesP2 : cachedBuildSitesP1;
                    break;

                case "/validate_plan":
                    if (!IsHostBridge)
                    {
                        response.StatusCode = (int)HttpStatusCode.NotImplemented;
                        responseJson = "{\"error\":\"plan validation runs on the host\"}";
                        break;
                    }
                    if (request.HttpMethod != "POST" || request.ContentLength64 > 16384)
                    {
                        response.StatusCode = (int)HttpStatusCode.BadRequest;
                        responseJson = "{\"error\":\"POST an ActionPlan JSON body (<= 16 KB)\"}";
                        break;
                    }
                    string body;
                    using (var reader = new StreamReader(request.InputStream, Encoding.UTF8)) body = reader.ReadToEnd();
                    var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                    pendingValidations.Enqueue((body, playerId, done));
                    if (done.Task.Wait(3000)) responseJson = done.Task.Result;
                    else
                    {
                        response.StatusCode = (int)HttpStatusCode.ServiceUnavailable;
                        responseJson = "{\"error\":\"validator timeout (is Play Mode running?)\"}";
                    }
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
        string matchId = RTSNetworkManager.Instance != null ? RTSNetworkManager.Instance.roomName : "NumerForge_Room_1";
        bool httpActive = NowMs() - Interlocked.Read(ref lastHttpTick) < HttpActiveMs;
        var fusion = FusionSession.Instance;
        if (!httpActive)
        {
            // The only remote seat is Player2. Do not scan AI build sites or serialize two HTTP views per network tick.
            if (fusion == null || !fusion.CanSendSnapshot) return;
            var network = BuildResponseDto("Player2", VisibilityService.FilterFor("Player2", matchId));
            // These duplicate unit lists are for AI readers, not client replication.
            network.own_army = null;
            network.visible_enemies = null;
            network.army_counts = null;
            network.plan_decisions = null;
            network.vision = VisionFor("Player2");
            fusion.PushSnapshots(null, JsonUtility.ToJson(network));
            return;
        }

        // Build Player1 Snapshot
        var snapP1 = VisibilityService.FilterFor("Player1", matchId);
        var respP1 = BuildResponseDto("Player1", snapP1);
        // Own state only, so nothing fog-hidden; HTTP readers only, never the per-tick network snapshot.
        respP1.legal_actions = GameActionValidator.LegalActions("Player1");
        cachedSnapshotP1 = JsonUtility.ToJson(respP1);
        cachedResourcesP1 = JsonUtility.ToJson(respP1.resources);
        cachedArmyP1 = JsonUtility.ToJson(ArmyWithUnits(respP1));
        cachedEnemiesP1 = JsonUtility.ToJson(new VisibleEnemyListWrapper { visible_enemies = respP1.visible_enemies });
        cachedTechP1 = JsonUtility.ToJson(respP1.technologies);

        // Build Player2 Snapshot
        var snapP2 = VisibilityService.FilterFor("Player2", matchId);
        var respP2 = BuildResponseDto("Player2", snapP2);
        respP2.legal_actions = GameActionValidator.LegalActions("Player2");
        cachedSnapshotP2 = JsonUtility.ToJson(respP2);
        cachedResourcesP2 = JsonUtility.ToJson(respP2.resources);
        cachedArmyP2 = JsonUtility.ToJson(ArmyWithUnits(respP2));
        cachedEnemiesP2 = JsonUtility.ToJson(new VisibleEnemyListWrapper { visible_enemies = respP2.visible_enemies });
        cachedTechP2 = JsonUtility.ToJson(respP2.technologies);

        if (fusion != null && fusion.CanSendSnapshot)
        {
            respP1.plan_decisions = respP2.plan_decisions = null;
            respP1.legal_actions = respP2.legal_actions = null;
            respP1.vision = VisionFor("Player1");
            respP2.vision = VisionFor("Player2");
            fusion.PushSnapshots(JsonUtility.ToJson(respP1), JsonUtility.ToJson(respP2));
        }

        cachedWeatherP1 = JsonUtility.ToJson(respP1.weather);
        cachedWeatherP2 = JsonUtility.ToJson(respP2.weather);
        if (ProactiveAlertService.Instance != null)
        {
            cachedEventsP1 = ProactiveAlertService.Instance.ToJson("Player1");
            cachedEventsP2 = ProactiveAlertService.Instance.ToJson("Player2");
        }

        // Placement scans are far heavier than the 10 Hz snapshot and change only with buildings/fog. Unscaled time:
        // a paused match (timeScale 0) still answers with the current buildings and resources.
        if (Time.unscaledTime - lastBuildSitesUpdateTime >= BuildSitesUpdateInterval)
        {
            lastBuildSitesUpdateTime = Time.unscaledTime;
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
            if (type == BuildingType.GatheringCamp) AddCampTiles(site, teamId, def.footprintTiles, w, h, cell);

            foreach (var tile in BuildingPlacementManager.ValidTilesAround(type, teamId, origin, MaxBuildSiteRadius))
            {
                if (fog != null && fog.GetTileStateAtWorldPos(teamId, CoordinateUtility.GridToWorld(tile, w, h, cell)) == FogState.Unexplored) continue;
                if (OverlapsListedSite(site.tiles, tile, def.footprintTiles)) continue;
                site.tiles.Add(new BuildTileDto { x = tile.x, y = tile.y });
                if (site.tiles.Count >= MaxBuildSitesPerType) break;
            }
            dto.build_sites.Add(site);
        }
        return dto;
    }

    // ponytail: nearest explored node per resource that no drop-off already serves; a cluster-size score if camps land on lone trees.
    private const float CampMinDropDistance = 10f;
    private const int CampSearchRadius = 4;

    /// <summary>A Gathering Camp belongs beside the resource it serves: per resource type, the free tile next to the
    /// nearest explored node that is not already near a Town Center or camp, marked with what it is near.</summary>
    internal static void AddCampTiles(BuildSiteDto site, string teamId, int footprint, int w, int h, float cell)
    {
        var fog = FogOfWarManager.Instance;
        var drops = new List<Vector3>();
        Vector3 home = Vector3.zero;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || b.teamId != teamId) continue;
            if (b.buildingType == BuildingType.TownCenter) home = b.transform.position;
            if (b.buildingType == BuildingType.TownCenter || b.buildingType == BuildingType.GatheringCamp) drops.Add(b.transform.position);
        }
        var nodes = UnityEngine.Object.FindObjectsByType<ResourceNode>();
        foreach (var type in new[] { ResourceType.Wood, ResourceType.Gold, ResourceType.Food })
        {
            ResourceNode best = null;
            float bestDist = float.MaxValue;
            foreach (var n in nodes)
            {
                if (n == null || n.IsDepleted || n.resourceType != type || !n.UsableBy(teamId)) continue;
                Vector3 p = n.transform.position;
                if (fog != null && fog.GetTileStateAtWorldPos(teamId, p) == FogState.Unexplored) continue;
                bool served = false;
                foreach (var d in drops) if (Flat(d, p) < CampMinDropDistance) { served = true; break; }
                float dist = Flat(home, p);
                if (!served && dist < bestDist) { best = n; bestDist = dist; }
            }
            if (best == null) continue;
            foreach (var tile in BuildingPlacementManager.ValidTilesAround(BuildingType.GatheringCamp, teamId,
                         CoordinateUtility.WorldToGrid(best.transform.position, w, h, cell), CampSearchRadius))
            {
                if (fog != null && fog.GetTileStateAtWorldPos(teamId, CoordinateUtility.GridToWorld(tile, w, h, cell)) == FogState.Unexplored) continue;
                if (OverlapsListedSite(site.tiles, tile, footprint)) continue;
                site.tiles.Add(new BuildTileDto { x = tile.x, y = tile.y, near = type.ToString() });
                break;
            }
        }
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    // Spread the suggestions out: two listed tiles for one type never describe overlapping footprints.
    private static bool OverlapsListedSite(List<BuildTileDto> listed, Vector2Int tile, int footprint)
    {
        foreach (var t in listed)
            if (Mathf.Abs(t.x - tile.x) < footprint && Mathf.Abs(t.y - tile.y) < footprint) return true;
        return false;
    }

    // Network-only: the client's fog is this grid; AI/HTTP readers never get it.
    private static LiveVisionDto VisionFor(string team)
    {
        var fog = FogOfWarManager.Instance;
        if (fog == null) return null;
        return new LiveVisionDto
        {
            width = fog.SizeX,
            height = fog.SizeY,
            map_hash = MapLifecycleManager.Instance?.ActiveContext?.Config?.mapHash,
            cells = fog.EncodeVision(team)
        };
    }

    private LiveStateResponse BuildResponseDto(string playerId, AiSafeSnapshot snap)
    {
        var resp = new LiveStateResponse
        {
            timestamp = DateTime.UtcNow.ToString("o"),
            simulation_time = Time.timeAsDouble,
            match_id = snap.matchId,
            player_id = playerId,
            snapshot_version = snap.snapshotVersion,
            outcome_match_id = snap.outcomeMatchId,
            action_outcomes = snap.actionOutcomes,
            plan_decisions = snap.planDecisions,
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
            buildings_lost = BuildingLosses(playerId),
            own_army = new List<LiveUnitDto>(),
            visible_enemies = new List<LiveVisibleEnemyDto>(),
            all_units = BuildAllLiveUnitDtos(playerId),
            buildings = BuildLiveBuildingDtos(playerId),
            resource_nodes = BuildLiveResourceNodeDtos(playerId),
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
                after_next_weather = snap.weather?.afterNextWeather ?? "Unknown",
                forecast_available = snap.weather?.forecastAvailable ?? false
            },
            match_winner = GameVictoryManager.Instance != null ? GameVictoryManager.Instance.Winner ?? "" : "",
            match_surrender = GameVictoryManager.Instance != null && GameVictoryManager.Instance.EndedBySurrender,
            match_proof = GameVictoryManager.Instance != null && GameVictoryManager.Instance.EndedByProof,
            hypotheses = ActiveHypothesisIds(),
            match_stats = GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded ? MatchStats.ToJson() : "",
            proof_active = ObeliskProofManager.Instance != null && ObeliskProofManager.Instance.Active,
            proof_target = ObeliskProofManager.Instance != null ? ObeliskProofManager.Instance.Target : 0,
            proof_remaining = ObeliskProofManager.Instance != null ? ObeliskProofManager.Instance.Remaining : 0f,
            proofs_p1 = ObeliskProofManager.Instance != null ? ObeliskProofManager.Instance.ProofsP1 : 0,
            proofs_p2 = ObeliskProofManager.Instance != null ? ObeliskProofManager.Instance.ProofsP2 : 0,
            proof_ring_total = ObeliskProofManager.ValueSum(playerId),
            seen_enemies = SeenEnemies(playerId),
            zones_explored = ZonesExplored(playerId),
            advisor = ProactiveAlertService.Instance != null ? ProactiveAlertService.Instance.SignalsFor(playerId) : null,
            selected_unit_ids = SelectedUnitIds(playerId)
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
                    grid_x = e.gridPosition.x,
                    grid_y = e.gridPosition.y,
                    pos_x = e.worldPosition.x,
                    pos_y = e.worldPosition.y,
                    pos_z = e.worldPosition.z
                });
            }
        }

        return resp;
    }

    // The player's selected units ("send these"): this machine's own, or the ids a client sent with its question.
    private static List<string> SelectedUnitIds(string team)
    {
        var list = new List<string>();
        var sel = SelectionManager.Instance;
        if (sel == null || sel.playerTeam != team) return AiRequestRouter.PeerSelection(team);
        foreach (var u in sel.SelectedUnits)
            if (u != null && !u.IsDead && u.teamId == team) list.Add(u.unitId);
        return list;
    }

    // Enemy units the team saw and does not see now, grouped by type and public zone (no tiles): the AI may use what
    // the player has already seen, never what they have not.
    private static List<SeenEnemyDto> SeenEnemies(string team)
    {
        var list = new List<SeenEnemyDto>();
        var fog = FogOfWarManager.Instance;
        if (fog == null) return list;
        foreach (var s in fog.LastSeenUnits(team).Values)
        {
            if (s.unit != null && !s.unit.IsDead && !s.unit.IsGarrisoned && VisibilityService.IsEnemyVisible(team, s.unit.transform.position))
                continue; // in visible_enemies
            string type = s.type.ToString(), zone = VisibilityService.GetZoneName(s.position);
            var e = list.Find(x => x.unit_type == type && x.zone == zone);
            if (e == null) list.Add(e = new SeenEnemyDto { unit_type = type, zone = zone });
            e.count++;
            e.seen_at = Math.Max(e.seen_at, s.seenAt);
        }
        return list;
    }

    // Share of each named zone the team has ever seen (its own fog only), so the adviser does not send a Scout to
    // a zone the player has already explored.
    private static List<ZoneExploredDto> ZonesExplored(string team)
    {
        var list = new List<ZoneExploredDto>();
        var fog = FogOfWarManager.Instance;
        var zones = GridManager.Instance != null ? GridManager.Instance.Context?.Economy?.semanticZones : null;
        if (fog == null || zones == null || fog.SizeX <= 0) return list;
        foreach (var z in zones)
            list.Add(new ZoneExploredDto { zone = z.zoneId, explored_pct = KnowledgeCoverage.ExploredPercent(
                (x, y) => fog.GetTileState(team, x, y) != FogState.Unexplored, fog.SizeX, fog.SizeY, z.bounds) });
        return list;
    }

    // Own units + enemies on a tile Visible to `team`; a fogged enemy must never reach that player's process.
    private List<LiveUnitDto> BuildAllLiveUnitDtos(string team)
    {
        List<LiveUnitDto> list = new List<LiveUnitDto>();
        HashSet<string> aliveIds = new HashSet<string>();

        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null) continue;
            string uid = !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name;
            if (u.IsDead)
            {
                if (u.teamId == team || (!u.IsGarrisoned && VisibilityService.IsEnemyVisible(team, u.transform.position)))
                    recentlyDeadUnits[(team, uid)] = (Time.time + 2.0f, u.teamId);
                continue;
            }

            aliveIds.Add(uid);
            bool enemy = u.teamId != team;
            if (enemy && (u.IsGarrisoned || !VisibilityService.IsEnemyVisible(team, u.transform.position))) continue;
            list.Add(new LiveUnitDto
            {
                unit_id = uid,
                unit_type = u.unitType.ToString(),
                team_id = u.teamId,
                hp = u.currentHealth,
                max_hp = u.maxHealth,
                attack_damage = u.attackDamage,
                armor = u.armor,
                attack_range = u.attackRange,
                attack_cooldown = u.attackCooldown,
                move_speed = u.moveSpeed,
                formation_speed = u.teamId == team ? u.formationMoveSpeed ?? 0f : 0f,
                vision_range = u.visionRange,
                value = enemy && !u.isValueRevealed ? 0 : u.unitValue,
                value_revealed = u.isValueRevealed,
                grid_x = 0,
                grid_y = 0,
                pos_x = u.transform.position.x,
                pos_y = u.transform.position.y,
                pos_z = u.transform.position.z,
                rot_y = u.transform.eulerAngles.y,
                state = u.state.ToString(),
                hold_ground = !enemy && u.holdGround,
                carry_amount = u is WorkerUnit cw ? cw.carriedAmount : 0,
                carry_bonus = u is WorkerUnit capacityWorker ? capacityWorker.carryBonus : 0,
                carry_type = u is WorkerUnit cw2 ? cw2.carriedResourceType.ToString() : null,
                work_kind = u is WorkerUnit cw3 ? cw3.SyncedWorkKind : -1,
                garrisoned_in = u.garrisonedIn,
                op_cd = !enemy && u.unitType == UnitType.NumericAdept ? OperationService.CooldownSnapshot(u) : null
            });
        }

        // Emit recently dead units with hp = 0 so clients receive an explicit death signal
        foreach (var kvp in recentlyDeadUnits)
        {
            if (kvp.Key.view != team) continue;
            if (aliveIds.Contains(kvp.Key.id))
            {
                recentlyDeadUnits.TryRemove(kvp.Key, out _);
                continue;
            }
            if (Time.time <= kvp.Value.until)
            {
                list.Add(new LiveUnitDto
                {
                    unit_id = kvp.Key.id,
                    unit_type = "Dead",
                    team_id = kvp.Value.owner,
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

    // Own buildings live; an enemy building live only while its tile is Visible to `team`, else as last seen
    // (never seen → not sent). A ghost is dropped once `team` sees its tile again and the building is gone.
    private List<LiveBuildingDto> BuildLiveBuildingDtos(string team)
    {
        List<LiveBuildingDto> list = new List<LiveBuildingDto>();
        HashSet<string> sent = new HashSet<string>();
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null) continue;
            var dto = new LiveBuildingDto
            {
                building_id = b.buildingId,
                building_name = b.name,
                building_type = b.buildingType.ToString(),
                team_id = b.teamId,
                hp = b.currentHealth,
                max_hp = b.maxHealth,
                is_destroyed = b.IsDestroyed,
                is_under_construction = b.IsUnderConstruction,
                construction_progress = b.IsUnderConstruction ? b.ConstructionProgress : 0f,
                pos_x = b.transform.position.x,
                pos_y = b.transform.position.y,
                pos_z = b.transform.position.z,
                visible = true,
                seen_at = Time.timeAsDouble
            };
            SetTile(b.transform.position, out dto.grid_x, out dto.grid_y);
            if (b.teamId == team)
            {
                if (b is Farm ownFarm && ownFarm.Field != null && !b.IsUnderConstruction && !b.IsDestroyed)
                {
                    dto.field_food = ownFarm.Field.amountRemaining;
                    dto.field_sowing_seconds = ownFarm.Field.SowingSecondsLeft;
                    dto.field_slots_free = Mathf.Max(0, ownFarm.Field.maxGatherers - ownFarm.Field.GathererCount);
                }
                dto.has_rally = b.HasRallyPoint;
                dto.rally = b.RallyPoint;
                dto.queue_count = b.QueueCount;
                dto.queue_seconds = b.TrainSecondsLeft;
                dto.queue_head = b.TrainingUnit.HasValue ? (int)b.TrainingUnit.Value : -1;
                dto.queue_units = Array.ConvertAll(b.QueuedUnits, u => u.ToString());
                if (b is Academy a)
                {
                    dto.research_queue_count = a.ResearchQueueCount;
                    dto.research = a.CurrentResearch?.key ?? "";
                    dto.research_progress = a.ResearchProgress;
                }
            }
            else if (!VisibilityService.IsBuildingVisible(team, b)) continue;
            list.Add(dto);
            sent.Add(b.buildingId);
        }

        // Out of sight: the fog's last-seen record (kept every fog tick, not only while the AI asks), as it was at seen_at.
        var fog = FogOfWarManager.Instance;
        if (fog == null) return list;
        foreach (var kv in fog.LastSeenBuildings(team))
        {
            var s = kv.Value;
            if (sent.Contains(kv.Key) || string.IsNullOrEmpty(s.teamId)) continue;
            var ghost = new LiveBuildingDto
            {
                building_id = kv.Key,
                building_name = s.type.ToString(),
                building_type = s.type.ToString(),
                team_id = s.teamId,
                hp = s.hp,
                max_hp = s.maxHp,
                is_under_construction = s.underConstruction,
                pos_x = s.position.x,
                pos_y = s.position.y,
                pos_z = s.position.z,
                visible = false,
                seen_at = s.seenAt
            };
            SetTile(s.position, out ghost.grid_x, out ghost.grid_y);
            list.Add(ghost);
        }
        return list;
    }

    private static void SetTile(Vector3 pos, out int x, out int y)
    {
        Node n = GridManager.Instance != null ? GridManager.Instance.NodeFromWorldPoint(pos) : null;
        x = n != null ? n.gridX : -1;
        y = n != null ? n.gridY : -1;
    }

    // Every node is sent (client replicas sync depletion from it); `explored` marks what `team` may be told about.
    // Stock is what `team` last saw (live only while `visible`), so a hidden harvest or depletion is not leaked.
    private List<LiveResourceNodeDto> BuildLiveResourceNodeDtos(string team)
    {
        List<LiveResourceNodeDto> list = new List<LiveResourceNodeDto>();
        var fog = FogOfWarManager.Instance;
        foreach (var n in FogOfWarManager.RegisteredResources) AddResourceNodeDto(list, n, team, fog);
        if (fog != null)
            foreach (var n in fog.LastSeenStock(team).Keys)
                if (n != null && !FogOfWarManager.RegisteredResources.Contains(n)) AddResourceNodeDto(list, n, team, fog);
        return list;
    }

    private static void AddResourceNodeDto(List<LiveResourceNodeDto> list, ResourceNode n, string team, FogOfWarManager fog)
    {
        if (n == null) return;
        int stock = fog != null ? fog.KnownStock(team, n) : n.amountRemaining;
        var dto = new LiveResourceNodeDto
        {
            node_name = n.name,
            resource_type = n.resourceType.ToString(),
            amount_remaining = stock,
            max_amount = n.maxAmount,
            is_depleted = stock <= 0,
            visible = VisibilityService.IsEnemyVisible(team, n.transform.position),
            explored = VisibilityService.IsPositionExplored(team, n.transform.position),
            pos_x = n.transform.position.x,
            pos_y = n.transform.position.y,
            pos_z = n.transform.position.z
        };
        SetTile(n.transform.position, out dto.grid_x, out dto.grid_y);
        list.Add(dto);
    }

    // /army adds own unit ids so an AI plan can name a friendly CAST_OPERATION target by Unit.unitId.
    private static LiveArmyDto ArmyWithUnits(LiveStateResponse resp)
    {
        var c = resp.army_counts;
        return new LiveArmyDto
        {
            worker = c.worker, spearman = c.spearman, archer = c.archer, cavalry = c.cavalry,
            siege = c.siege, numeric_adept = c.numeric_adept, scout = c.scout, units_lost = c.units_lost, units = resp.own_army
        };
    }

    // Own buildings destroyed this match (sites included), per type: "lost" is not "never built".
    private static List<TypeCountDto> BuildingLosses(string playerId)
    {
        var list = new List<TypeCountDto>();
        foreach (BuildingType t in Enum.GetValues(typeof(BuildingType)))
            if (MatchStats.BuildingsLost(playerId, t) is int n && n > 0) list.Add(new TypeCountDto { type = t.ToString(), count = n });
        return list;
    }

    private LiveArmyCountsDto CalculateArmyCounts(string playerId)
    {
        var counts = new LiveArmyCountsDto();
        foreach (var u in FogOfWarManager.RegisteredUnits)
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
                case UnitType.Scout:        counts.scout++; break;
            }
        }
        // Lost earlier this match: a type the player has none of now may still have been trained.
        counts.units_lost = new List<TypeCountDto>();
        foreach (UnitType t in Enum.GetValues(typeof(UnitType)))
            if (MatchStats.UnitsLost(playerId, t) is int n && n > 0) counts.units_lost.Add(new TypeCountDto { type = t.ToString(), count = n });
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
        public double simulation_time;
        public string match_id;
        public string player_id;
        public int snapshot_version;
        public string outcome_match_id;
        public List<AiActionOutcome> action_outcomes;
        public List<AiPlanDecision> plan_decisions;
        public LiveResourcesDto resources;
        public LiveArmyCountsDto army_counts;
        public List<TypeCountDto> buildings_lost;
        public List<LiveUnitDto> own_army;
        public List<LiveVisibleEnemyDto> visible_enemies;
        public List<LiveUnitDto> all_units;
        public List<LiveBuildingDto> buildings;
        public List<LiveResourceNodeDto> resource_nodes;
        public LiveTechDto technologies;
        public LiveWeatherDto weather;
        public string match_winner;
        public bool match_surrender;
        public bool match_proof;
        public string match_stats;
        public string[] hypotheses; // ids of the active match modifiers, both players
        public List<SeenEnemyDto> seen_enemies;
        public List<ZoneExploredDto> zones_explored;
        public ProactiveAlertService.AdvisorSignals advisor;
        public List<string> selected_unit_ids;
        public GameActionValidator.LegalActionsDto legal_actions;
        public bool proof_active;
        public int proof_target;
        public float proof_remaining;
        public int proofs_p1;
        public int proofs_p2;
        public int proof_ring_total;   // own non-worker Value inside the Obelisk zone
        public LiveVisionDto vision;
    }

    [Serializable]
    public class LiveVisionDto
    {
        public int width;
        public int height;
        public string map_hash;
        public string cells;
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
        public float construction_progress;   // 0..1 while under construction
        public int queue_count;               // own buildings only
        public float queue_seconds;           // head unit's remaining train time, -1 if none
        public int queue_head = -1;           // head unit's UnitType
        public string[] queue_units;          // own buildings only: queued unit types, head first
        public string research;               // own Academy: current tech key, else empty
        public float research_progress;
        public int research_queue_count;
        public bool has_rally;                // own buildings only
        public Vector3 rally;
        public int grid_x = -1, grid_y = -1;
        public float pos_x;
        public float pos_y;
        public float pos_z;
        public int field_food = -1;           // own finished farm food; -1 means unavailable
        public float field_sowing_seconds = -1f; // own finished farm; -1 means unavailable
        public int field_slots_free = -1;      // own finished farm; -1 means unavailable
        public bool visible;                  // false: enemy building as last seen at `seen_at` (simulation_time clock)
        public double seen_at;
    }

    [Serializable]
    public class LiveResourceNodeDto
    {
        public string node_name;
        public string resource_type;
        public int amount_remaining;
        public int max_amount;
        public bool is_depleted;
        public bool visible;
        public bool explored;
        public int grid_x = -1, grid_y = -1;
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
        public int scout;
        public List<TypeCountDto> units_lost;   // types with at least one loss this match
    }

    [Serializable]
    public class TypeCountDto
    {
        public string type;
        public int count;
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
        public int attack_damage;
        public int armor;
        public float attack_range;
        public float attack_cooldown;
        public float move_speed;
        public float formation_speed;
        public int vision_range;
        public int value;
        public bool value_revealed;
        public int grid_x;
        public int grid_y;
        public float pos_x;
        public float pos_y;
        public float pos_z;
        public float rot_y;
        public string state;
        public bool hold_ground;             // own units only
        public int carry_amount;
        public int carry_bonus;
        public string carry_type;
        public int work_kind = -1; // workers only: 0 chop, 1 mine, 2 gather, 3 build
        public string garrisoned_in; // buildingId of the Town Center sheltering this unit
        public string op_cd; // Numeric Adepts only: operation cooldowns, see OperationService.CooldownSnapshot
    }

    [Serializable]
    public class SeenEnemyDto
    {
        public string unit_type;
        public string zone;
        public int count;
        public float seen_at; // newest sighting, Time.time (simulation_time clock)
    }

    [Serializable]
    public class ZoneExploredDto
    {
        public string zone;
        public int explored_pct;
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
        public int grid_x;
        public int grid_y;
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
        public string after_next_weather;
        public bool forecast_available;
    }

    private static string[] ActiveHypothesisIds()
    {
        var ids = new List<string>();
        foreach (var d in MatchModifiers.ActiveDefs()) ids.Add(d.id);
        return ids.ToArray();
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
        public string near;   // Gathering Camp only: the resource type this tile sits beside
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
