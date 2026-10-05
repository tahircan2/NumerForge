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
    private const int GatewayTimeoutSeconds = 60; // situation brief + up to 8 LLM steps + validator retries
    private const float TicketSeconds = 60f;
    private const float MinGapSeconds = 2f;
    private const int MaxPerMinute = 20;
    private const float ClientWaitSeconds = GatewayTimeoutSeconds + 15f;

    [Serializable]
    public class Query
    {
        public string req_id;
        public string query;
        public string conversation_id;
    }

    // `error` empty → `body` is the gateway's JSON reply. A body-less, error-less message is the host's "accepted".
    [Serializable]
    public class Reply
    {
        public string req_id;
        public string body;
        public string error;
    }

    [Serializable]
    public class PlanDecision
    {
        public string plan_id;
        public bool approve;
    }

    // Transport budget for an ID + decision, not a second ActionPlan schema.
    public const int MaxDecisionBytes = 256;
    private readonly Dictionary<string, ActionPlanData> plans = new Dictionary<string, ActionPlanData>();
    private readonly Dictionary<string, string> currentRequests = new Dictionary<string, string>();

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
    private void RememberGatewayPlan(string team, string body)
    {
        plans.Remove(team);
        if (string.IsNullOrEmpty(body)) return;
        AgentGatewayResponse response;
        try { response = JsonUtility.FromJson<AgentGatewayResponse>(body); }
        catch (ArgumentException) { return; }
        var plan = response?.action_plan;
        if (response?.validation_status != "valid" || plan?.actions == null || plan.actions.Count == 0
            || !IsPlanId(plan.plan_id)) return;
        foreach (var action in plan.actions) if (action == null) return;
        plan.Normalize();
        plans[team] = plan;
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
        Get().RememberGatewayPlan(team, JsonUtility.ToJson(new AgentGatewayResponse { action_plan = plan, validation_status = "valid" }));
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
        if (instance == null || !instance.TakePlan(team, id, out var plan)) return false;
        if (!approve) { reason = "Plan reddedildi."; return true; }
        return AiCommanderPanel.ExecutePlanOnHost(plan, team, out reason, out report);
    }

    public static void ForgetTeam(string team)
    {
        if (instance == null) return;
        instance.plans.Remove(team);
        instance.currentRequests.Remove(team); // A reply arriving after disconnect cannot revive the old plan.
    }

    private void OnDestroy()
    {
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
    }

    private static AiRequestRouter instance;

    // Host: per team.
    private readonly HashSet<string> pending = new HashSet<string>();
    private readonly Dictionary<string, List<float>> starts = new Dictionary<string, List<float>>();
    // Client: questions sent to the host, by req_id.
    private readonly Dictionary<string, (Action<Reply> done, Action accepted)> waiting = new Dictionary<string, (Action<Reply>, Action)>();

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

    /// <summary>Ask the AI as this peer's own team. `accepted` fires when the host starts working on it.</summary>
    public static void Ask(string query, string conversationId, Action<Reply> done, Action accepted)
    {
        var router = Get();
        var q = new Query { req_id = Guid.NewGuid().ToString("N"), query = query, conversation_id = conversationId };
        if (!ViaHost)
        {
            router.Handle(LocalTeam, q, done, accepted);
            return;
        }
        if (FusionSession.Instance == null || !FusionSession.Instance.SendAiQuery(JsonUtility.ToJson(q)))
        {
            done(Error(q.req_id, "Host bağlantısı yok; soru gönderilemedi."));
            return;
        }
        router.waiting[q.req_id] = (done, accepted);
        router.StartCoroutine(router.ExpireClientWait(q.req_id));
    }

    // Host: a client's question. `team` is FusionSession.TeamOf(sender); the reply goes to `sender` only.
    public static void OnPeerQuery(PlayerRef sender, string team, string json)
    {
        Query q;
        try { q = JsonUtility.FromJson<Query>(json); }
        catch (ArgumentException) { return; }
        if (q == null || string.IsNullOrEmpty(q.req_id) || q.req_id.Length > 64) return;
        if (RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
        {
            ToPeer(sender, true, Error(q.req_id, "AI yalnızca maç sırasında soru alır."));
            return;
        }
        Get().Handle(team, q, r => ToPeer(sender, true, r), () => ToPeer(sender, false, new Reply { req_id = q.req_id }));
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
        if (!final)
        {
            w.accepted?.Invoke();
            return;
        }
        instance.waiting.Remove(r.req_id);
        w.done(r);
    }

    private IEnumerator ExpireClientWait(string reqId)
    {
        yield return new WaitForSecondsRealtime(ClientWaitSeconds);
        if (!waiting.TryGetValue(reqId, out var w)) yield break;
        waiting.Remove(reqId);
        w.done(Error(reqId, $"The host did not answer within {ClientWaitSeconds:0} s."));
    }

    private void Handle(string team, Query q, Action<Reply> deliver, Action accepted)
    {
        plans.Remove(team); // A new question replaces the old proposal, even when the question is refused.
        string refusal = Refusal(team, q.query);
        if (refusal != null)
        {
            Debug.Log($"[AiRequestRouter] {team} question refused: {refusal}");
            deliver(Error(q.req_id, refusal));
            return;
        }
        pending.Add(team);
        currentRequests[team] = q.req_id;
        StartCoroutine(Forward(team, q, deliver, accepted));
    }

    // Plan §7: one pending question per team, at least 2 s apart, at most 20 a minute, at most 500 characters.
    private string Refusal(string team, string query)
    {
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
    private IEnumerator Forward(string team, Query q, Action<Reply> deliver, Action accepted)
    {
        string ticket = UnityLiveStateBridge.IssueTicket(team, TicketSeconds);
        accepted?.Invoke();
        var reply = new Reply { req_id = q.req_id };
        float sentAt = Time.realtimeSinceStartup;
        string body = JsonUtility.ToJson(new GatewayRequest
        {
            query = q.query.Trim(), session_id = team, conversation_id = q.conversation_id, ticket = ticket
        });
        using (var req = new UnityWebRequest(GatewayUrl, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = GatewayTimeoutSeconds;
            yield return req.SendWebRequest();
            float elapsed = Time.realtimeSinceStartup - sentAt;
            if (req.result == UnityWebRequest.Result.Success) reply.body = req.downloadHandler.text;
            else reply.error = ErrorText(req, elapsed);
            Debug.Log($"[AiRequestRouter] {team} question: {(reply.body != null ? "OK" : $"FAIL {req.result} {req.responseCode}")} in {elapsed * 1000f:0} ms");
        }
        UnityLiveStateBridge.RevokeTicket(ticket);
        pending.Remove(team);
        if (!currentRequests.TryGetValue(team, out string current) || current != q.req_id) yield break;
        currentRequests.Remove(team);
        RememberGatewayPlan(team, reply.body);
        deliver(reply);
    }

    private static string ErrorText(UnityWebRequest req, float elapsed)
    {
        switch (req.result)
        {
            case UnityWebRequest.Result.ProtocolError:
                string message = GatewayErrorMessage(req.downloadHandler.text);
                return $"AI server error ({req.responseCode}): {(string.IsNullOrEmpty(message) ? req.error : message)}";
            case UnityWebRequest.Result.ConnectionError:
                return elapsed >= req.timeout - 1f
                    ? $"The AI did not answer within {req.timeout} s."
                    : $"AI server unreachable on the host ({req.error}). Is the agent server running?";
            default:
                return $"The AI reply could not be read ({req.error}).";
        }
    }

    private static string GatewayErrorMessage(string body)
    {
        if (string.IsNullOrEmpty(body)) return null;
        try { return JsonUtility.FromJson<AgentGatewayResponse>(body)?.error; }
        catch (Exception) { return null; }
    }
}
