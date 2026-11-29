using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Fusion;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Every AI question goes through here (A4, plan §3.1–3.3). The host forwards it to its own AI service with a
/// one-question ticket for the asking team; a client sends it over Fusion (no Python, key or port on the client) and
/// gets only its own reply back. The team always comes from the connection, never from the message.
/// </summary>
public class AiRequestRouter : MonoBehaviour
{
    public const string GatewayUrl = "http://127.0.0.1:8766/query";
    public const int MaxQueryChars = 500; // gateway MAX_QUERY_CHARS rejects longer queries
    // Situation brief + up to 8 LLM steps + validator retries: the gateway's own limit from /health (B6), 60 before it.
    private static int GatewayTimeoutSeconds => AiServiceHost.Instance != null ? AiServiceHost.Instance.RequestTimeoutSeconds : 60;
    private const float TicketSeconds = 60f;
    private const float MinGapSeconds = 2f;
    private const int MaxPerMinute = 20;
    // A client cannot read the host's /health: wait out the slowest provider (free tier 300 s + 5 s) plus transport.
    private const float ClientWaitSeconds = 305f + 15f;
    private const float PeerPartialSeconds = 0.3f; // reply-text progress to a client; the final reply carries it all

    [Serializable]
    public class Query
    {
        public string req_id;
        public string query;
        public string conversation_id;
        public bool cancel;
        public bool fast; // LLM-LAYA-TOGGLE: the advisor's Laya switch allows the knowledge-only reply
        public string[] selected; // a client's selection; the host keeps only that team's own live units
        public bool hint; // Laya posture hint, answered by the host's gateway
    }

    // `error` empty → `body` is the gateway's JSON reply. A non-final message is the host's "accepted", or the reply
    // text so far when `partial` is set (AI04).
    [Serializable]
    public class Reply
    {
        public string req_id;
        public string body;
        public string error;
        public string partial;
        public bool reset_conversation;
    }

    [Serializable]
    public class PlanDecision
    {
        public string plan_id;
        public bool approve;
    }

    // Transport budget for an ID + decision, not a second ActionPlan schema.
    public const int MaxDecisionBytes = 256;
    public enum TrainingState { Queued, Completed, Cancelled, ProducerLost }

    public sealed class TrainingReceipt
    {
        public readonly string id = Guid.NewGuid().ToString("N");
        public readonly string matchId, team, planId, producerId;
        public readonly int actionIndex;
        public readonly UnitType unitType;
        public TrainingState State { get; private set; }
        public string UnitId { get; private set; }

        internal TrainingReceipt(string match, string owner, string plan, int action, string producer, UnitType type)
        {
            matchId = match; team = owner; planId = plan; actionIndex = action; producerId = producer; unitType = type;
        }

        internal void Finish(TrainingState state, string unitId = null)
        {
            if (!CombatSystem.IsAuthority || State != TrainingState.Queued || state == TrainingState.Queued) return;
            State = state;
            UnitId = unitId;
        }
    }

    private readonly string outcomeMatchId = Guid.NewGuid().ToString("N");
    public static string HostOutcomeMatchId => CombatSystem.IsAuthority && instance != null ? instance.outcomeMatchId : null;
    public enum ConstructionState { Started, Completed, Cancelled, Destroyed }

    public sealed class ConstructionReceipt
    {
        public readonly string id = Guid.NewGuid().ToString("N");
        public readonly string matchId, team, planId, siteId;
        public readonly int actionIndex;
        public readonly BuildingType buildingType;
        public ConstructionState State { get; private set; }
        public string BuildingId { get; private set; }

        internal ConstructionReceipt(string match, string owner, string plan, int action, Building site)
        {
            matchId = match; team = owner; planId = plan; actionIndex = action; siteId = site.buildingId; buildingType = site.buildingType;
        }

        internal void Finish(ConstructionState state, string buildingId = null)
        {
            if (!CombatSystem.IsAuthority || State != ConstructionState.Started || state == ConstructionState.Started) return;
            State = state;
            BuildingId = buildingId;
        }
    }

    private readonly Dictionary<string, List<ConstructionReceipt>> constructionReceipts = new();

    internal static ConstructionReceipt RecordConstruction(string team, string planId, int actionIndex, Building site)
    {
        if (!CombatSystem.IsAuthority || !IsPlanId(planId) || actionIndex < 0 || (team != "Player1" && team != "Player2")
            || site == null || site.teamId != team || !site.IsUnderConstruction) return null;
        var router = Get();
        if (router.matchEnded || (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded)) return null;
        if (!router.constructionReceipts.TryGetValue(team, out var rows)) router.constructionReceipts[team] = rows = new();
        if (rows.Count == TrainingReceiptLimit)
        {
            int terminal = rows.FindIndex(r => r.State != ConstructionState.Started);
            // shortcut: same bounded history as TRAIN; missing receipts need unknown-result UI in 06D.
            rows.RemoveAt(terminal >= 0 ? terminal : 0);
        }
        var receipt = new ConstructionReceipt(router.outcomeMatchId, team, planId, actionIndex, site);
        rows.Add(receipt);
        return receipt;
    }

    public static ConstructionReceipt[] HostConstructionReceipts(string team) =>
        CombatSystem.IsAuthority && instance != null && !instance.matchEnded && team != null
            && instance.constructionReceipts.TryGetValue(team, out var rows) ? rows.ToArray() : Array.Empty<ConstructionReceipt>();

    private readonly Dictionary<string, List<TrainingReceipt>> trainingReceipts = new();
    public const int TrainingReceiptLimit = 128;

    internal static TrainingReceipt RecordTraining(string team, string planId, int actionIndex, string producerId, UnitType type)
    {
        if (!CombatSystem.IsAuthority || !IsPlanId(planId) || actionIndex < 0 || (team != "Player1" && team != "Player2")) return null;
        var router = Get();
        if (router.matchEnded || (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded)) return null;
        if (!router.trainingReceipts.TryGetValue(team, out var rows)) router.trainingReceipts[team] = rows = new();
        if (rows.Count == TrainingReceiptLimit)
        {
            int terminal = rows.FindIndex(r => r.State != TrainingState.Queued);
            // shortcut: bounded match history; evicted pending receipts require unknown-result UI in 06D.
            rows.RemoveAt(terminal >= 0 ? terminal : 0);
        }
        var receipt = new TrainingReceipt(router.outcomeMatchId, team, planId, actionIndex, producerId, type);
        rows.Add(receipt);
        return receipt;
    }

    // Host inspection only; 06D will expose own-team data through the visibility-filtered snapshot.
    public static TrainingReceipt[] HostTrainingReceipts(string team) =>
        CombatSystem.IsAuthority && instance != null && !instance.matchEnded && team != null
            && instance.trainingReceipts.TryGetValue(team, out var rows) ? rows.ToArray() : Array.Empty<TrainingReceipt>();

    private readonly Dictionary<string, ActionPlanData> plans = new Dictionary<string, ActionPlanData>();
    private readonly Dictionary<string, string> currentRequests = new Dictionary<string, string>();
    private readonly Dictionary<string, UnityWebRequest> activeRequests = new Dictionary<string, UnityWebRequest>();
    private readonly Dictionary<string, Action<Reply>> deliveries = new();
    private readonly HashSet<string> cancelledRequests = new HashSet<string>();
    private readonly Dictionary<string, (string id, string ticket, ActionPlanData previous, ActionPlanData suggested)> completedRequests = new();
    [Serializable] private class CancelAck { public bool ok; }

    private static bool CancellationConfirmed(UnityWebRequest request)
    {
        if (request.result != UnityWebRequest.Result.Success) return false;
        try { return JsonUtility.FromJson<CancelAck>(request.downloadHandler.text)?.ok == true; }
        catch (ArgumentException) { return false; }
    }
    private bool matchEnded;

    private void Update()
    {
        var net = RTSNetworkManager.Instance;
        bool ended = GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded;
        bool disconnected = net != null && net.lobbyState != NetworkLobbyState.InGame;
        if (matchEnded || (!ended && !disconnected)) return;
        matchEnded = true;
        decisionHistory.Clear();
        trainingReceipts.Clear();
        constructionReceipts.Clear();
        plans.Clear();
        completedRequests.Clear();
        peerSelection.Clear();
        foreach (var pair in new List<KeyValuePair<string, string>>(currentRequests)) CancelHost(pair.Key, pair.Value);
        foreach (var pair in new List<KeyValuePair<string, Action<Reply>>>(deliveries))
            if (currentRequests.TryGetValue(pair.Key, out string id)) pair.Value(Error(id, "Maç bitti veya bağlantı kesildi."));
        deliveries.Clear();
        currentRequests.Clear();
        foreach (var pair in new List<KeyValuePair<string, (Action<Reply> done, Action accepted, Action<string> partial)>>(waiting))
            pair.Value.done(Error(pair.Key, "Maç bitti."));
        waiting.Clear();
    }

    public static bool TryReadDecision(byte[] data, out PlanDecision decision)
    {
        decision = null;
        if (data == null || data.Length == 0 || data.Length > MaxDecisionBytes) return false;
        try { decision = JsonUtility.FromJson<PlanDecision>(Encoding.UTF8.GetString(data)); }
        catch (ArgumentException) { return false; }
        return decision != null && IsPlanId(decision.plan_id);
    }

    private static bool IsPlanId(string id) => id != null && id.Length == 32 && Guid.TryParseExact(id, "N", out _);

    // Only Forward's schema-gated local gateway response enters this store. Never a client's JSON.
    private readonly Dictionary<string, List<AiPlanDecision>> decisionHistory = new();

    internal static List<AiPlanDecision> HostPlanDecisions(string team)
    {
        if (!CombatSystem.IsAuthority || instance == null || instance.matchEnded || (team != "Player1" && team != "Player2")) return new();
        return instance.decisionHistory.TryGetValue(team, out var rows) ? new List<AiPlanDecision>(rows) : new();
    }

    private void RememberGatewayPlan(string team, string body, string conversation = null)
    {
        if (string.IsNullOrEmpty(body)) return;
        AgentGatewayResponse response;
        try { response = JsonUtility.FromJson<AgentGatewayResponse>(body); }
        catch (ArgumentException) { return; }
        var plan = response?.action_plan;
        if (response?.kind != "plan" || response.validation_status != "valid" || plan?.actions == null || plan.actions.Count == 0
            || !IsPlanId(plan.plan_id)) return;
        foreach (var action in plan.actions) if (action == null) return;
        plan.Normalize();
        plan.actions = GoalMacros.Expand(plan.actions, team);
        plan.hostConversation = IsPlanId(conversation) ? conversation : null;
        plan.hostUnitJobs = new Dictionary<string, string>();
        foreach (var unit in FindObjectsByType<Unit>())
            if (unit != null && !unit.IsDead && unit.teamId == team && plan.actions.Exists(a => a.actionType == "MOVE_GROUP"
                && a.unitIds != null && a.unitIds.Contains(unit.unitId)))
                plan.hostUnitJobs[unit.unitId] = VisibilityService.Activity(unit);
        plan.hostMadeAt = Time.time;
        plan.hostPhase = ProactiveAlertService.Instance != null ? ProactiveAlertService.Instance.SignalsFor(team).phase : null;
        plans[team] = plan;
    }

    /// <summary>Why a waiting plan may no longer be approved, null while it is fresh. Checked on the Approve path right
    /// before the validator's revalidation, in the validator's "[CODE: detail]" form.</summary>
    public static string StaleReason(ActionPlanData plan, string team, float now, string phaseNow)
    {
        string Stale(string detail) => $"[{GameActionValidator.RejectionReason.StalePlan}: {detail}]";
        float limit = GameData.Constants.advisor.planStaleSeconds;
        if (limit > 0f && now - plan.hostMadeAt > limit)
            return Stale($"the plan waited {Mathf.FloorToInt(now - plan.hostMadeAt)} s, longer than {Mathf.FloorToInt(limit)} s");
        if (plan.hostPhase != null && phaseNow != null && PhaseGroup(phaseNow) != PhaseGroup(plan.hostPhase))
            return Stale($"the situation changed from {plan.hostPhase} to {phaseNow}");
        foreach (var action in plan.actions)
        {
            if (string.IsNullOrEmpty(action.targetUnitId)) continue;
            Unit target = null;
            foreach (var u in FindObjectsByType<Unit>()) if (u != null && u.unitId == action.targetUnitId) { target = u; break; }
            if (target == null || target.IsDead) return Stale($"target {action.targetUnitId} is gone");
            if (target.teamId != team && !VisibilityService.IsEnemyVisible(team, target.transform.position))
                return Stale($"target {action.targetUnitId} is out of sight");
        }
        return null;
    }

    // The worker count alone moves EARLY_ECONOMY to EXPAND, often because of the plan itself: not a new situation.
    private static string PhaseGroup(string phase) => phase == "EARLY_ECONOMY" ? "EXPAND" : phase;

    /// <summary>True when a unit took up other work between the plan and its approval. A gatherer carrying its load
    /// is still on the same job; a unit that is now idle or holding is free; ATTACKING may be self-defence.</summary>
    // ponytail: read from the activity, not from the player's clicks, so a builder that finished and went to gather
    // also counts. A per-unit order counter if that turns out too strict.
    public static bool Reassigned(string then, string now)
    {
        string Job(string a) => a != null && a.StartsWith("CARRYING_") ? "GATHERING_" + a.Substring(9) : a;
        return Job(then) != Job(now) && now != "IDLE" && now != "HOLDING" && now != "ATTACKING";
    }

    private static bool AnyReassigned(ActionPlanData plan, string team)
    {
        if (plan.hostUnitJobs == null || plan.hostUnitJobs.Count == 0) return false;
        foreach (var unit in FindObjectsByType<Unit>())
            if (unit != null && !unit.IsDead && unit.teamId == team && plan.hostUnitJobs.TryGetValue(unit.unitId, out string then)
                && Reassigned(then, VisibilityService.Activity(unit)))
                return true;
        return false;
    }

    private bool TakePlan(string team, string id, out ActionPlanData plan)
    {
        plan = null;
        if (!IsPlanId(id) || !plans.TryGetValue(team, out var stored) || stored.plan_id != id) return false;
        plans.Remove(team); // Consume before revalidation, including a failed/stale approval.
        plan = stored;
        return true;
    }

    // Existing development-only panel fixtures have no gateway. They still need host-owned approval state.
    public static void RememberDebugPlan(string team, ActionPlanData plan)
    {
        if (!DebugCheatManager.CheatsAvailable || !CombatSystem.IsAuthority || plan == null) return;
        Get().RememberGatewayPlan(team, JsonUtility.ToJson(new AgentGatewayResponse { kind = "plan", action_plan = plan, validation_status = "valid" }));
    }

    public static bool DecidePlan(string team, string id, bool approve, out string reason, out string report)
    {
        reason = "Plan artık beklemiyor veya bu oyuncuya ait değil.";
        report = "";
        var net = RTSNetworkManager.Instance;
        if (net != null && (!net.IsHostAuthority || net.lobbyState != NetworkLobbyState.InGame)) return false;
        if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded)
        {
            ForgetTeam(team);
            return false;
        }
        if (approve && instance != null && instance.pending.Contains(team))
        {
            reason = "Önceki sorunun cevabı bekleniyor.";
            return false;
        }
        if (instance == null || !instance.TakePlan(team, id, out var plan)) return false;
        var alerts = ProactiveAlertService.Instance;
        string stale = approve ? StaleReason(plan, team, Time.time, alerts != null ? alerts.SignalsFor(team).phase : null) : null;
        bool reassigned = approve && stale == null && AnyReassigned(plan, team);
        bool executed = approve && stale == null && !reassigned && AiCommanderPanel.ExecutePlanOnHost(plan, team, out reason, out report);
        if (!approve) reason = "Plan reddedildi.";
        if (stale != null) reason = stale;
        if (reassigned) reason = UiText.Format("ai.plan.reassigned");
        if (plan.hostConversation != null)
        {
            if (!instance.decisionHistory.TryGetValue(team, out var rows)) instance.decisionHistory[team] = rows = new();
            if (rows.Count == 24) rows.RemoveAt(0);
            rows.Add(new AiPlanDecision
            {
                planId = id, conversation = plan.hostConversation,
                status = !approve ? "declined" : executed ? "accepted" : "execution_failed",
                report = report,
                reason = approve && !executed ? reason.Substring(0, Math.Min(reason.Length, 200)) : null,
                actions = plan.actions.ConvertAll(a => a.actionType == "TRAIN_UNIT" ? a.unitType : a.actionType == "BUILD" ? a.buildingType : a.actionType)
            });
        }
        return !approve || executed;
    }

    public static void ForgetTeam(string team)
    {
        if (instance == null) return;
        instance.decisionHistory.Remove(team);
        instance.trainingReceipts.Remove(team);
        instance.constructionReceipts.Remove(team);
        instance.plans.Remove(team);
        instance.completedRequests.Remove(team);
        instance.peerSelection.Remove(team);
        if (instance.currentRequests.TryGetValue(team, out string request)) instance.CancelHost(team, request);
        instance.currentRequests.Remove(team); // A reply arriving after disconnect cannot revive the old plan.
    }

    private void OnDestroy()
    {
        decisionHistory.Clear();
        trainingReceipts.Clear();
        constructionReceipts.Clear();
        foreach (var request in activeRequests.Values) request.Abort();
        activeRequests.Clear();
        completedRequests.Clear();
        cancelledRequests.Clear();
        deliveries.Clear();
        peerSelection.Clear();
        hintPending.Clear();
        pending.Clear();
        waiting.Clear();
        plans.Clear();
        currentRequests.Clear();
        if (instance == this) instance = null;
    }

    [Serializable]
    private class GatewayRequest
    {
        public string query;
        public string session_id;
        public string conversation_id;
        public string ticket;
        public bool stream = true;
        public bool fast;
    }

    private static AiRequestRouter instance;

    // Host: per team.
    private readonly HashSet<string> pending = new HashSet<string>();
    private readonly HashSet<string> hintPending = new HashSet<string>();
    private readonly Dictionary<string, string[]> peerSelection = new();
    private readonly Dictionary<string, List<float>> starts = new Dictionary<string, List<float>>();
    // Client: questions sent to the host, by req_id.
    private readonly Dictionary<string, (Action<Reply> done, Action accepted, Action<string> partial)> waiting =
        new Dictionary<string, (Action<Reply>, Action, Action<string>)>();

    // Scene-scoped: a new match starts with no pending questions or rate history.
    private static AiRequestRouter Get()
    {
        if (instance == null) instance = new GameObject("AiRequestRouter").AddComponent<AiRequestRouter>();
        return instance;
    }

    private static bool ViaHost => RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority;

    private static string LocalTeam => SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam)
        ? SelectionManager.Instance.playerTeam : "Player1";

    private static Reply Error(string reqId, string message) => new Reply { req_id = reqId, error = message };

    /// <summary>Ask the AI as this peer's own team. `accepted` fires when the host starts working on it, `partial`
    /// with the reply text so far.</summary>
    public static string Ask(string query, string conversationId, Action<Reply> done, Action accepted, Action<string> partial = null,
        bool fast = false)
    {
        var router = Get();
        var q = new Query { req_id = Guid.NewGuid().ToString("N"), query = query, conversation_id = conversationId, fast = fast };
        if (!ViaHost)
        {
            router.Handle(LocalTeam, q, done, accepted, partial);
            return q.req_id;
        }
        var own = new List<string>();
        if (SelectionManager.Instance != null)
            foreach (var u in SelectionManager.Instance.SelectedUnits)
                if (u != null && !u.IsDead && u.teamId == LocalTeam) own.Add(u.unitId);
        q.selected = own.ToArray();
        if (FusionSession.Instance == null || !FusionSession.Instance.SendAiQuery(JsonUtility.ToJson(q)))
        {
            done(Error(q.req_id, "Host bağlantısı yok; soru gönderilemedi."));
            return q.req_id;
        }
        router.waiting[q.req_id] = (done, accepted, partial);
        router.StartCoroutine(router.ExpireClientWait(q.req_id));
        return q.req_id;
    }

    /// <summary>Laya posture hint JSON for this peer's team, null when there is none. The host asks its own gateway;
    /// a client asks the host, which answers for the connection's team.</summary>
    public static void PostureHint(string team, string query, Action<string> done)
    {
        var router = Get();
        if (!ViaHost)
        {
            router.StartCoroutine(AiCommanderPanel.FetchHint(team, query, done));
            return;
        }
        var q = new Query { req_id = Guid.NewGuid().ToString("N"), query = query, hint = true };
        if (FusionSession.Instance == null || !FusionSession.Instance.SendAiQuery(JsonUtility.ToJson(q))) { done(null); return; }
        router.WaitHint(q.req_id, done);
    }

    // shortcut: no expiry; an unanswered hint waits until the match ends (one per question, so bounded).
    public void WaitHint(string reqId, Action<string> done) => waiting[reqId] = (r => done(r.body), null, null);

    /// <summary>Host: the client's selected ids that are that team's own live units. A player always sees their own
    /// units, so ownership is the visibility check; anything else from the client is dropped.</summary>
    public static List<string> OwnedSelection(string team, string[] ids, IEnumerable<Unit> units)
    {
        var list = new List<string>();
        if (ids == null) return list;
        var wanted = new HashSet<string>(ids);
        foreach (var u in units)
            if (u != null && !u.IsDead && u.teamId == team && wanted.Contains(u.unitId) && !list.Contains(u.unitId)) list.Add(u.unitId);
        return list;
    }

    /// <summary>Host: a client team's selection from its latest question, rechecked now.</summary>
    public static List<string> PeerSelection(string team) =>
        instance != null && instance.peerSelection.TryGetValue(team, out var ids)
            ? OwnedSelection(team, ids, FogOfWarManager.RegisteredUnits) : new List<string>();

    public static void Cancel(string requestId)
    {
        if (instance == null || string.IsNullOrEmpty(requestId)) return;
        if (ViaHost)
        {
            if (instance.waiting.ContainsKey(requestId)) instance.cancelledRequests.Add(requestId);
            FusionSession.Instance?.SendAiQuery(JsonUtility.ToJson(new Query { req_id = requestId, cancel = true }));
        }
        else instance.CancelHost(LocalTeam, requestId);
    }

    private void CancelHost(string team, string requestId)
    {
        if (!currentRequests.TryGetValue(team, out string current) || current != requestId) return;
        cancelledRequests.Add(requestId);
        if (activeRequests.TryGetValue(team, out var request)) request.Abort();
    }

    // Host: a client's question. `team` is FusionSession.TeamOf(sender); the reply goes to `sender` only.
    public static void OnPeerQuery(PlayerRef sender, string team, string json)
    {
        Query q;
        try { q = JsonUtility.FromJson<Query>(json); }
        catch (ArgumentException) { return; }
        if (q == null || string.IsNullOrEmpty(q.req_id) || q.req_id.Length > 64) return;
        if (q.cancel)
        {
            var router = Get();
            if (router.pending.Contains(team) && !router.currentRequests.ContainsKey(team)) return;
            if (router.currentRequests.TryGetValue(team, out string current) && current == q.req_id)
                router.CancelHost(team, q.req_id);
            else router.StartCoroutine(router.CancelCompleted(team, q.req_id, sender));
            return;
        }
        if (RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
        {
            ToPeer(sender, true, Error(q.req_id, "AI yalnızca maç sırasında soru alır."));
            return;
        }
        if (q.hint)
        {
            var router = Get();
            if (string.IsNullOrWhiteSpace(q.query) || q.query.Length > MaxQueryChars || !router.hintPending.Add(team))
            {
                ToPeer(sender, true, new Reply { req_id = q.req_id });
                return;
            }
            router.StartCoroutine(AiCommanderPanel.FetchHint(team, q.query, json =>
            {
                router.hintPending.Remove(team);
                ToPeer(sender, true, new Reply { req_id = q.req_id, body = json });
            }));
            return;
        }
        float lastPartial = float.NegativeInfinity;
        Get().Handle(team, q, r => ToPeer(sender, true, r), () => ToPeer(sender, false, new Reply { req_id = q.req_id }),
            text =>
            {
                if (Time.unscaledTime - lastPartial < PeerPartialSeconds) return;
                lastPartial = Time.unscaledTime;
                ToPeer(sender, false, new Reply { req_id = q.req_id, partial = text });
            });
    }

    private static void ToPeer(PlayerRef peer, bool final, Reply reply)
    {
        if (FusionSession.Instance != null) FusionSession.Instance.SendAiToPeer(peer, final, JsonUtility.ToJson(reply));
    }

    // Client: the host's progress or reply for one of this peer's questions.
    public static void OnHostMessage(bool final, string json)
    {
        Reply r;
        try { r = JsonUtility.FromJson<Reply>(json); }
        catch (ArgumentException) { return; }
        if (r == null || instance == null || !instance.waiting.TryGetValue(r.req_id ?? "", out var w)) return;
        if (instance.cancelledRequests.Contains(r.req_id) && r.error != "AI isteği iptal edildi.") return;
        if (!final)
        {
            if (string.IsNullOrEmpty(r.partial)) w.accepted?.Invoke();
            else w.partial?.Invoke(r.partial);
            return;
        }
        instance.waiting.Remove(r.req_id);
        instance.cancelledRequests.Remove(r.req_id);
        w.done(r);
    }

    private IEnumerator ExpireClientWait(string reqId)
    {
        yield return new WaitForSecondsRealtime(ClientWaitSeconds);
        if (!waiting.TryGetValue(reqId, out var w)) yield break;
        waiting.Remove(reqId);
        Cancel(reqId);
        w.done(Error(reqId, $"The host did not answer within {ClientWaitSeconds:0} s."));
    }

    private void Handle(string team, Query q, Action<Reply> deliver, Action accepted, Action<string> partial)
    {
        string refusal = Refusal(team, q.query);
        if (refusal != null)
        {
            Debug.Log($"[AiRequestRouter] {team} question refused: {refusal}");
            deliver(Error(q.req_id, refusal));
            return;
        }
        if (q.selected != null) peerSelection[team] = OwnedSelection(team, q.selected, FogOfWarManager.RegisteredUnits).ToArray();
        pending.Add(team);
        completedRequests.Remove(team);
        currentRequests[team] = q.req_id;
        deliveries[team] = deliver;
        StartCoroutine(Forward(team, q, deliver, accepted, partial));
    }

    // Plan §7: one pending question per team, at least 2 s apart, at most 20 a minute, at most 500 characters.
    private string Refusal(string team, string query)
    {
        if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded) return "Maç bitti.";
        if (string.IsNullOrWhiteSpace(query)) return "Boş soru.";
        if (query.Length > MaxQueryChars) return $"Soru en çok {MaxQueryChars} karakter olabilir.";
        if (pending.Contains(team)) return "Önceki sorunun cevabı bekleniyor.";
        if (!starts.TryGetValue(team, out var list)) starts[team] = list = new List<float>();
        float now = Time.unscaledTime;
        list.RemoveAll(t => now - t >= 60f);
        if (list.Count > 0 && now - list[list.Count - 1] < MinGapSeconds) return "Çok hızlı: iki soru arasında 2 sn bekle.";
        if (list.Count >= MaxPerMinute) return $"Dakikada en çok {MaxPerMinute} soru sorulabilir; biraz bekle.";
        list.Add(now);
        return null;
    }

    // The host log carries metadata only: the question and the reply may be the other player's (plan §7).
    private IEnumerator Forward(string team, Query q, Action<Reply> deliver, Action accepted, Action<string> partial)
    {
        plans.TryGetValue(team, out var previousPlan);
        string ticket = UnityLiveStateBridge.IssueTicket(team, TicketSeconds);
        accepted?.Invoke();
        var reply = new Reply { req_id = q.req_id };
        float sentAt = Time.realtimeSinceStartup;
        string body = JsonUtility.ToJson(new GatewayRequest
        {
            query = q.query.Trim(), session_id = team, conversation_id = q.conversation_id, ticket = ticket, fast = q.fast
        });
        using (var req = new UnityWebRequest(GatewayUrl, "POST"))
        {
            activeRequests[team] = req;
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            var lines = new LineDownloadHandler(partial);
            req.downloadHandler = lines;
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = GatewayTimeoutSeconds;
            yield return req.SendWebRequest();
            float elapsed = Time.realtimeSinceStartup - sentAt;
            string streamError = req.result == UnityWebRequest.Result.Success && lines.Streamed ? GatewayErrorMessage(lines.Last) : null;
            if (!string.IsNullOrEmpty(streamError)) reply.error = $"AI server error: {streamError}";
            else if (req.result == UnityWebRequest.Result.Success) reply.body = lines.Last;
            else reply.error = ErrorText(req, elapsed);
            Debug.Log($"[AiRequestRouter] {team} question: {(reply.body != null ? "OK" : $"FAIL {req.result} {req.responseCode}")} in {elapsed * 1000f:0} ms");
        }
        activeRequests.Remove(team);
        bool cancelled = cancelledRequests.Remove(q.req_id);
        if (cancelled || reply.body == null)
        {
            using var cancel = new UnityWebRequest(new Uri(new Uri(GatewayUrl), "/cancel"), "POST");
            cancel.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(
                new GatewayRequest { session_id = team, ticket = ticket })));
            cancel.downloadHandler = new DownloadHandlerBuffer();
            cancel.SetRequestHeader("Content-Type", "application/json");
            cancel.timeout = 5;
            float cancelAt = Time.realtimeSinceStartup;
            yield return cancel.SendWebRequest();
            // If the service cannot acknowledge cancellation, do not overlap its remaining request budget. A refused
            // connection means no service is running anything: the player sees the error now, not after 60 s.
            bool confirmed = CancellationConfirmed(cancel);
            bool gone = cancel.result == UnityWebRequest.Result.ConnectionError && Time.realtimeSinceStartup - cancelAt < cancel.timeout - 1f;
            reply.reset_conversation = !confirmed;
            if (!confirmed && !gone && Time.realtimeSinceStartup - sentAt < GatewayTimeoutSeconds)
                yield return new WaitForSecondsRealtime(GatewayTimeoutSeconds - (Time.realtimeSinceStartup - sentAt));
        }
        cancelled |= cancelledRequests.Remove(q.req_id);
        if (cancelled) { reply.body = null; reply.error = "AI isteği iptal edildi."; }
        UnityLiveStateBridge.RevokeTicket(ticket);
        pending.Remove(team);
        deliveries.Remove(team);
        if (!currentRequests.TryGetValue(team, out string current) || current != q.req_id) yield break;
        currentRequests.Remove(team);
        RememberGatewayPlan(team, reply.body, q.conversation_id);
        if (!cancelled)
        {
            plans.TryGetValue(team, out var suggested);
            completedRequests[team] = (q.req_id, ticket, previousPlan, suggested);
        }
        deliver(reply);
    }

    private bool RestoreCompletedProposal(string team, string id, out string ticket)
    {
        ticket = null;
        if (!completedRequests.TryGetValue(team, out var completed) || completed.id != id) return false;
        completedRequests.Remove(team);
        ticket = completed.ticket;
        if (plans.TryGetValue(team, out var current) && current == completed.suggested)
        {
            if (completed.previous == null) plans.Remove(team);
            else plans[team] = completed.previous;
        }
        return true;
    }

    private IEnumerator CancelCompleted(string team, string id, PlayerRef sender)
    {
        bool confirmed = true;
        if (RestoreCompletedProposal(team, id, out string ticket))
        {
            pending.Add(team);
            using var cancel = new UnityWebRequest(new Uri(new Uri(GatewayUrl), "/cancel"), "POST");
            cancel.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(
                new GatewayRequest { session_id = team, ticket = ticket })));
            cancel.downloadHandler = new DownloadHandlerBuffer();
            cancel.SetRequestHeader("Content-Type", "application/json");
            cancel.timeout = 5;
            yield return cancel.SendWebRequest();
            confirmed = CancellationConfirmed(cancel);
            pending.Remove(team);
        }
        var reply = Error(id, "AI isteği iptal edildi.");
        reply.reset_conversation = !confirmed;
        ToPeer(sender, true, reply);
    }

    private static string ErrorText(UnityWebRequest req, float elapsed)
    {
        switch (req.result)
        {
            case UnityWebRequest.Result.ProtocolError:
                string message = GatewayErrorMessage(req.downloadHandler.text);
                return $"AI server error ({req.responseCode}): {(string.IsNullOrEmpty(message) ? req.error : message)}";
            case UnityWebRequest.Result.ConnectionError:
                return elapsed >= req.timeout - 1f ? UiText.Format("ai.err.timeout", req.timeout) : UiText.Format("ai.err.unreachable");
            default:
                return UiText.Format("ai.err.unreadable", req.error);
        }
    }

    private static string GatewayErrorMessage(string body)
    {
        if (string.IsNullOrEmpty(body)) return null;
        try { return JsonUtility.FromJson<AgentGatewayResponse>(body)?.error; }
        catch (Exception) { return null; }
    }

    // AI04: the gateway streams NDJSON `{"partial": …}` lines, then the final JSON; a non-stream body is one line.
    // Called on the main thread. Lines split on the newline byte, which never occurs inside a UTF-8 sequence.
    private sealed class LineDownloadHandler : DownloadHandlerScript
    {
        [Serializable] private class Partial { public string partial; }

        private readonly Action<string> partial;
        private readonly List<byte> pending = new List<byte>();
        public string Last { get; private set; } = "";
        public bool Streamed { get; private set; }

        public LineDownloadHandler(Action<string> partial) : base(new byte[4096]) { this.partial = partial; }

        protected override bool ReceiveData(byte[] data, int dataLength)
        {
            for (int i = 0; i < dataLength; i++)
            {
                if (data[i] == (byte)'\n') Line();
                else pending.Add(data[i]);
            }
            return true;
        }

        protected override void CompleteContent() => Line();
        protected override string GetText() { Line(); return Last; }

        private void Line()
        {
            if (pending.Count == 0) return;
            string line = Encoding.UTF8.GetString(pending.ToArray());
            pending.Clear();
            if (line.StartsWith("{\"partial\"", StringComparison.Ordinal))
            {
                Streamed = true;
                try { partial?.Invoke(JsonUtility.FromJson<Partial>(line).partial); }
                catch (ArgumentException) { }
                return;
            }
            Last = line;
        }
    }
}
