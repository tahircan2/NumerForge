using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// AiCommanderPanel — Human-in-the-Loop Approval UI
/// Section 64–65: Player approves or rejects AI-proposed ActionPlan.
///
/// Flow:
///   AiRequestRouter (host AI service) → ActionPlan JSON → Schema Validation → THIS PANEL
///   → Player APPROVE/REJECT → Current-State Validation → Photon Execute
///
/// UI Cost Display Rule (Section 64.3):
///   Costs shown in UI come from UNITY authoritative data (Section 8.1 tables),
///   NOT from the LLM ActionPlan output.
///
/// Atomic Execution (Section 64.2):
///   APPROVE triggers ValidatePlan (all-or-nothing) then Photon execute.
///
/// Pending Plan Rule (Section 64.1):
///   Only one pending plan per player. New plan overwrites previous.
/// </summary>
public class AiCommanderPanel : MonoBehaviour
{
    public static AiCommanderPanel Instance { get; private set; }

    // ── UI References (wire in Inspector or via code) ────────────────────
    [Header("Panel")]
    [SerializeField] private GameObject panelRoot;

    [Header("Summary")]
    [SerializeField] private TMP_Text summaryText;
    [SerializeField] private TMP_Text confidenceText;
    [SerializeField] private TMP_Text threatText;

    [Header("Actions List")]
    [SerializeField] private Transform actionsContainer;
    [SerializeField] private GameObject actionItemPrefab;

    [Header("Buttons")]
    [SerializeField] private Button approveButton;
    [SerializeField] private Button rejectButton;
    [SerializeField] private Button askWhyButton;  // Optional (Section 65)

    [Header("Evidence")]
    [SerializeField] private TMP_Text evidenceText;

    [Header("Chat (A3)")]
    [SerializeField] private RectTransform chatContent;
    [SerializeField] private ScrollRect chatScroll;
    [SerializeField] private Button fixButton;
    private const int MaxChatLines = 40;
    private AiStatusBadge _badge;

    [Header("Interactive Query (Adım 4.3)")]
    [SerializeField] private TMP_InputField queryInputField;
    [SerializeField] private Button askButton;
    [SerializeField] private TMP_Text queryStatusText;
    [SerializeField] private Button retryButton;

    // ── Runtime state ─────────────────────────────────────────────────────
    [NonSerialized] private ActionPlanData _pendingPlan;  // Section 64.1: single pending plan
    private int _layoutState = -1;  // RefreshLayout: what is on screen now (plan shown, approvable, retry)
    private float _planShownAt, _nextAgeTick;  // game time, as the host's STALE_PLAN limit counts it; the host still revalidates on approval
    [NonSerialized] private ActionPlanData _shownPlan;    // last plan on screen, approvable or not (Why / Fix read it)
    private readonly List<(TMP_Text label, ActionData action, string prefix, string suffix)> costRows = new();
    private readonly HashSet<(Unit, string)> previewCasts = new();
    private float nextCostRefresh;
    private AiPlanPreview mapPreview;
    private readonly AiPlanPreview.Projection projection = new();
    private string _currentPlayerId = "Player1";
    [NonSerialized] private Button layaButton;
    [NonSerialized] private TMP_Text hintText;

    // LLM-LAYA-TOGGLE A14 (ai/experiments/laya_spike/results/margin_gate.json, 83 luna gold rows): 1.10 is the widest
    // point where showing Laya loses nothing against the rule table (Laya-ML CV 52/83 = rule). "Laya is wrong" = the
    // rule picks another posture by at least 10 % score.
    public const float LayaOverrideMargin = 1.10f;
    private const string LayaPref = "set.ai.laya";
    public static bool LayaOn { get => PlayerPrefs.GetInt(LayaPref, 0) == 1; set => PlayerPrefs.SetInt(LayaPref, value ? 1 : 0); }
    private string _lastQuery;
    private bool queryBusy;
    private string activeRequestId;
    private bool cancellationRequested;
    private Button cancelButton;
    private bool unread;
    private bool responseArrived;
    private Button latestButton;
    private int uiLanguage = -1;
    public bool HasUnread => unread;
    private readonly Dictionary<string, (ActionPlanData Plan, bool Reported)> sentPlans = new();
    private readonly HashSet<(string plan, int action)> watchedOutcomes = new();
    // A new panel per match scene, so the gateway's conversation memory starts fresh each match.
    private string _conversationId = Guid.NewGuid().ToString("N");

    public ActionPlanData PendingPlan => _pendingPlan;
    public string CurrentPlayerId => _currentPlayerId;
    public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

    // The panel object is hidden with the panel, which would stop its coroutines; the badge stays active.
    private MonoBehaviour Runner => _badge != null && _badge.isActiveAndEnabled ? _badge : this;

    // ── Events ────────────────────────────────────────────────────────────
    public event Action<ActionPlanData> OnPlanApproved;
    public event Action<ActionPlanData> OnPlanRejected;

    // ── Unity lifecycle ───────────────────────────────────────────────────
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if(summaryText != null) UiTheme.PreserveContent(summaryText);

        if (approveButton != null)
            approveButton.onClick.AddListener(OnApproveClicked);
        if (rejectButton != null)
            rejectButton.onClick.AddListener(OnRejectClicked);
        if (askWhyButton != null)
            askWhyButton.onClick.AddListener(OnAskWhyClicked);
        if (askButton != null)
            askButton.onClick.AddListener(OnAskClicked);
        if (retryButton != null)
        {
            retryButton.onClick.AddListener(OnRetryClicked);
            retryButton.gameObject.SetActive(false);
        }

        if (panelRoot != null && panelRoot.GetComponent<PanelTween>() == null) panelRoot.AddComponent<PanelTween>();
        HidePanel();
    }

    /// <summary>
    /// Programmatic initialization for scenes where UI is built dynamically.
    /// </summary>
    public void Initialize(
        GameObject root,
        TMP_Text summary,
        TMP_Text confidence,
        TMP_Text threat,
        Transform container,
        Button approve,
        Button reject,
        TMP_Text evidence = null,
        TMP_InputField inputField = null,
        Button ask = null,
        TMP_Text status = null,
        Button retry = null,
        RectTransform chat = null,
        ScrollRect scroll = null,
        Button why = null,
        Button fix = null,
        AiStatusBadge badge = null,
        Button cancel = null,
        Button latest = null,
        Button laya = null,
        TMP_Text hint = null)
    {
        layaButton = laya;
        hintText = hint;
        if (hintText != null) hintText.gameObject.SetActive(false);
        if (layaButton != null)
        {
            layaButton.onClick.AddListener(() => { LayaOn = !LayaOn; RefreshLayaButton(); });
            RefreshLayaButton();
        }
        _badge = badge;
        cancelButton = cancel;
        latestButton = latest;
        if (latestButton != null)
        {
            latestButton.onClick.AddListener(() => { StartCoroutine(ScrollChatToEnd()); latestButton.gameObject.SetActive(false); });
            latestButton.gameObject.SetActive(false);
        }
        if (cancelButton != null)
        {
            cancelButton.onClick.AddListener(CancelQuery);
            cancelButton.gameObject.SetActive(false);
        }
        panelRoot = root;
        if (mapPreview == null && root != null)
        {
            var previewObject = new GameObject("PendingPlanPreview");
            previewObject.transform.SetParent(root.transform, false);
            mapPreview = previewObject.AddComponent<AiPlanPreview>();
            mapPreview.Initialize(this);
        }
        if (panelRoot != null && panelRoot.GetComponent<PanelTween>() == null) panelRoot.AddComponent<PanelTween>();
        summaryText = summary;
        if(summaryText != null) UiTheme.PreserveContent(summaryText);
        confidenceText = confidence;
        threatText = threat;
        actionsContainer = container;
        approveButton = approve;
        rejectButton = reject;
        evidenceText = evidence;
        queryInputField = inputField;
        askButton = ask;
        queryStatusText = status;
        retryButton = retry;
        chatContent = chat;
        chatScroll = scroll;
        askWhyButton = why;
        fixButton = fix;
        if (askWhyButton != null)
        {
            askWhyButton.onClick.RemoveAllListeners();
            askWhyButton.onClick.AddListener(OnAskWhyClicked);
        }
        if (fixButton != null)
        {
            fixButton.onClick.RemoveAllListeners();
            fixButton.onClick.AddListener(OnFixClicked);
        }

        if (approveButton != null)
        {
            approveButton.onClick.RemoveAllListeners();
            approveButton.onClick.AddListener(OnApproveClicked);
        }
        if (rejectButton != null)
        {
            rejectButton.onClick.RemoveAllListeners();
            rejectButton.onClick.AddListener(OnRejectClicked);
        }
        if (askButton != null)
        {
            askButton.onClick.RemoveAllListeners();
            askButton.onClick.AddListener(OnAskClicked);
        }
        if (retryButton != null)
        {
            retryButton.onClick.RemoveAllListeners();
            retryButton.onClick.AddListener(OnRetryClicked);
            retryButton.gameObject.SetActive(false);
        }
        if (queryInputField != null)
        {
            queryInputField.characterLimit = AiRequestRouter.MaxQueryChars;
            queryInputField.restoreOriginalTextOnEscape = false;
            queryInputField.onEndEdit.RemoveAllListeners();
            queryInputField.onEndEdit.AddListener(val => {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                    OnAskClicked();
            });
        }
    }

    // ── Interactive Query & Agent Gateway (Adım 4.3) ──────────────────────

    public void OnAskClicked()
    {
        if (queryInputField == null || string.IsNullOrWhiteSpace(queryInputField.text))
            return;

        string query = queryInputField.text.Trim();
        AskCommander(query);
    }

    public void OnRetryClicked()
    {
        if (!string.IsNullOrEmpty(_lastQuery)) AskCommander(_lastQuery);
    }

    public void AskCommander(string query)
    {
        if (queryBusy || string.IsNullOrWhiteSpace(query)
            || (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded)) return;
        SetQueryBusy(true);
        if (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam))
            _currentPlayerId = SelectionManager.Instance.playerTeam;
        else if (string.IsNullOrEmpty(_currentPlayerId))
            _currentPlayerId = "Player1";

        Runner.StartCoroutine(SendQueryCoroutine(query));
    }

    private void SetQueryBusy(bool busy)
    {
        queryBusy = busy;
        bool live = GameVictoryManager.Instance == null || !GameVictoryManager.Instance.IsGameEnded;
        if (cancelButton != null)
        {
            cancelButton.gameObject.SetActive(busy);
            cancelButton.interactable = busy && !cancellationRequested;
        }
        if (askButton != null) askButton.interactable = !busy && live;
        if (retryButton != null) retryButton.interactable = !busy;
        if (approveButton != null) approveButton.interactable = !busy && live && _pendingPlan != null;
    }

    public void CancelQuery()
    {
        if (!queryBusy || cancellationRequested || responseArrived) return;
        cancellationRequested = true;
        AiRequestRouter.Cancel(activeRequestId);
        if (cancelButton != null) cancelButton.interactable = false;
    }

    private System.Collections.IEnumerator SendQueryCoroutine(string query)
    {
        try
        {
            cancellationRequested = false;
            responseArrived = false;
            _lastQuery = query;
            string questionId = Guid.NewGuid().ToString("N");
            if (retryButton != null) retryButton.gameObject.SetActive(false);
            AddChat(UiText.Format("ai.chat.you",Plain(query)), UiTheme.GoldText);
            if (_pendingPlan == null) SetText(summaryText, UiText.Translate("Düşünüyor…"));

            if (panelRoot != null)
                panelRoot.SetActive(true);

            // The router asks the host's AI service: directly on the host, over Fusion on a client (A4).
            AiRequestRouter.Reply reply = null;
            bool accepted = false;
            float sentAt = Time.realtimeSinceStartup;
            TMP_Text live = null; // Progress text, replaced by the validated final reply.
            bool fast = LayaOn;
            if (hintText != null) hintText.gameObject.SetActive(false);
            if (fast) Runner.StartCoroutine(PostureHintCoroutine(query, _currentPlayerId));
            activeRequestId = AiRequestRouter.Ask(query, _conversationId, r => { responseArrived = true; reply = r; }, () =>
            {
                accepted = true;
                // Do not erase a newer draft typed while this request was in flight.
                if (queryInputField != null && queryInputField.text.Trim() == query) queryInputField.text = "";
            }, text =>
            {
                if (cancellationRequested) return;
                accepted = true;
                if (live == null) live = AddChat("", UiTheme.Ivory);
                if (live != null) live.text = $"<b>AI:</b> {Plain(text)}";
                if (chatScroll != null && chatScroll.verticalNormalizedPosition <= 0.02f && isActiveAndEnabled)
                    StartCoroutine(ScrollChatToEnd());
            }, fast);
            while (reply == null)
            {
                SetState(cancellationRequested ? (GameSettings.Language == 0 ? "İptal tamamlanıyor…" : "Cancelling…")
                    : accepted ? UiText.Format("ai.thinking.time",Time.realtimeSinceStartup-sentAt) : UiText.Translate("Hosta gönderildi…"));
                yield return null;
            }
            if (live != null) Destroy(live.gameObject);
            if (reply.reset_conversation)
            {
                _conversationId = Guid.NewGuid().ToString("N");
                AddChat(GameSettings.Language == 0 ? "AI bağlantısı kesildi; önceki isteğini yeniden belirtmen gerekebilir."
                    : "AI connection was interrupted; you may need to restate your previous request.", UiTheme.Muted);
            }

            if (cancellationRequested)
            {
                AddChat(GameSettings.Language == 0 ? "AI isteği iptal edildi." : "AI request cancelled.", UiTheme.Muted);
                SetState(GameSettings.Language == 0 ? "İptal edildi" : "Cancelled");
                NotifyReply();
                yield break;
            }

            string error = !string.IsNullOrEmpty(reply.error) ? reply.error
                : ProcessGatewayResponse(reply.body, questionId, (Time.realtimeSinceStartup - sentAt) * 1000f) ? null : "The AI reply could not be read.";
            if (error != null)
            {
                ShowError(error);
                if (_badge != null) _badge.Refresh();
            }
            NotifyReply();
        }
        finally { activeRequestId = null; cancellationRequested = false; SetQueryBusy(false); }
    }

    // False when the body is not JSON or carries neither a plan nor an answer.
    // waitedMs: from sending the question to this reply, in real time (what the player waited; the service's own
    // latency_ms leaves out the host hop, the queue and a paused game).
    private bool ProcessGatewayResponse(string jsonResponse, string questionId, float waitedMs = 0f)
    {
        AgentGatewayResponse resp;
        try { resp = JsonUtility.FromJson<AgentGatewayResponse>(jsonResponse); }
        catch (Exception) { return false; }
        if (resp == null) return false;

        string reply = StripCodeBlocks(resp.response);
        if (resp.route == "fast" && !string.IsNullOrEmpty(reply)) reply += " (oyun verisi, yapay zekâ çağrılmadı)";
        ActionPlanData plan = resp.action_plan ?? resp.actionPlan;
        bool hasPlan = resp.kind == "plan" && plan != null && plan.actions != null && plan.actions.Count > 0;
        if (!hasPlan && string.IsNullOrEmpty(reply)) return false;

        AddChat($"<b>AI:</b> {Plain(reply)}", resp.kind == "refuse" ? new Color(1f, 0.6f, 0.55f) : UiTheme.Ivory);
        AddFeedbackRow(new AiFeedbackLog
        {
            question_id = questionId,
            kind = hasPlan ? "plan" : resp.kind,
            plan_id = hasPlan ? plan.plan_id : "",
            latency_ms = resp.latency_ms,
            waited_ms = waitedMs,
            model = resp.model,
        });
        Debug.Log($"[AiCommander] reply {resp.kind}: waited {waitedMs / 1000f:0.00}s, service {resp.latency_ms / 1000f:0.00}s");
        if (_badge != null) _badge.ReportReply(resp.model, waitedMs > 0f ? waitedMs : resp.latency_ms);
        // AI-UNC-01: what the player themself has not seen, from their own fog only (no model, no hidden state).
        string coverage = KnowledgeCoverage.Line(_currentPlayerId);
        if (coverage.Length > 0) AddChat(Plain(coverage), UiTheme.Muted);
        string basis = BasisLine(resp);
        if (basis != "") AddChat(basis, UiTheme.Muted);
        if (hasPlan)
        {
            plan.Normalize();
            if (!string.IsNullOrEmpty(reply))
                plan.summary = reply;
            if (resp.validation_status != "valid" && _pendingPlan != null)
                ShowMessage(reply, "", retry: true);
            else
                ShowPlan(plan, _currentPlayerId, resp);
        }
        else
        {
            ShowMessage(reply, "", retry: false);
        }
        string state = UiText.Translate(hasPlan ? (resp.validation_status == "invalid" ? "Plan (Unity reddetti)" : "Plan") : KindLabel(resp.kind));
        SetText(queryStatusText, waitedMs > 0f ? UiText.Format("ai.state.time", state, waitedMs / 1000f) : state);
        return true;
    }

    private void RefreshLayaButton()
    {
        var label = layaButton != null ? layaButton.GetComponentInChildren<TMP_Text>() : null;
        string text = !LayaOn ? "Laya kapalı" : AiServiceHost.Instance != null && AiServiceHost.Instance.LayaPreparing ? "Laya hazırlanıyor (~5 dk)" : "Laya açık";
        if (label != null && label.text != text) label.text = text;
        if (layaButton != null) layaButton.image.color = LayaOn ? UiTheme.Arcane : UiTheme.ButtonWood;
    }

    [Serializable] private class HintPosture { public string name, label; }
    [Serializable] private class HintRequest { public string session_id, query; public SoloBotController.Situation situation; public HintPosture[] postures; }
    [Serializable] private class HintReply { public string laya, reason; public int labels; }

    /// <summary>A3.4 decision + A5 source label. <paramref name="laya"/> empty = no Laya choice (see <paramref name="reason"/>).</summary>
    public static string HintLine(string rule, float margin, string laya, string reason, int labels)
    {
        static string L(string p) => UiText.Translate(GameData.GetBotPosture(p)?.label ?? p);
        bool hasLaya = !string.IsNullOrEmpty(laya);
        if (hasLaya && (laya == rule || margin < LayaOverrideMargin)) return $"Hızlı öneri — Laya: {L(laya)}";
        string why = hasLaya ? $"Laya düzeltildi: Laya {L(laya)} dedi" : reason == "turkish" ? "Laya yalnız İngilizce soruda çalışır"
            : reason == "not_fitted" ? $"Laya henüz öğrenmedi: {labels}/200 etiket" : "Laya yok";
        return $"Hızlı öneri — kural tablosu: {L(rule)} ({why})";
    }

    /// <summary>Rule posture and margin for the player's own fog-limited situation, over every posture the game has.</summary>
    public static string RulePosture(SoloBotController.Situation sit, int threats, int enemyArmy, out float margin)
    {
        var names = new List<string>();
        foreach (var p in GameData.BotProfiles.postures) names.Add(p.name);
        float minutes = RTSNetworkManager.MatchElapsed / 60f;
        int bank = sit.food + sit.wood + sit.gold;
        return SoloBotController.PostureMargin(names, n => SoloBotController.PostureScore(n, threats, sit.workers, sit.workerTarget,
            sit.army, enemyArmy, sit.age, minutes, bank, sit.waveSize), out margin);
    }

    /// <summary>Host only: the gateway's /posture_hint JSON for <paramref name="team"/>'s own fog-limited situation, or
    /// null. Always calls <paramref name="done"/>.</summary>
    public static System.Collections.IEnumerator FetchHint(string team, string query, Action<string> done)
    {
        var sit = AiServiceHost.Instance != null && AiServiceHost.Instance.IsReady
            ? SoloBotController.PlayerSituation(team, out _, out _) : null;
        if (sit == null) { done(null); yield break; }
        var postures = new List<HintPosture>();
        foreach (var p in GameData.BotProfiles.postures) postures.Add(new HintPosture { name = p.name, label = p.label });
        string body = JsonUtility.ToJson(new HintRequest { session_id = team, query = query, situation = sit, postures = postures.ToArray() });
        using var req = new UnityEngine.Networking.UnityWebRequest(new Uri(new Uri(AiRequestRouter.GatewayUrl), "/posture_hint"), "POST");
        req.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(body));
        req.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        req.timeout = 3;
        yield return req.SendWebRequest();
        done(req.result == UnityEngine.Networking.UnityWebRequest.Result.Success ? req.downloadHandler.text : null);
    }

    private System.Collections.IEnumerator PostureHintCoroutine(string query, string team)
    {
        var sit = SoloBotController.PlayerSituation(team, out int threats, out int enemyArmy);
        if (sit == null || hintText == null) yield break;
        string rule = RulePosture(sit, threats, enemyArmy, out float margin);
        var reply = new HintReply { reason = "unavailable" };
        string json = null;
        bool got = false;
        AiRequestRouter.PostureHint(team, query, j => { json = j; got = true; });
        float until = Time.realtimeSinceStartup + 10f;
        while (!got && Time.realtimeSinceStartup < until) yield return null;
        if (!string.IsNullOrEmpty(json))
            try { reply = JsonUtility.FromJson<HintReply>(json) ?? reply; } catch (ArgumentException) { }
        if (hintText == null) yield break;
        hintText.text = HintLine(rule, margin, reply.laya, reply.reason, reply.labels);
        hintText.gameObject.SetActive(true);
    }

    private static string KindLabel(string kind) =>
        kind == "clarify" ? "Soru: ayrıntı gerekli" : kind == "refuse" ? "Reddedildi" : "Cevap";

    /// <summary>What the answer rests on, in the player's words: the cited facts and assumptions. Tool names stay in the
    /// QA log; model and latency are on the status badge (owner playtest 2026-11-10: "Kanıt: get_player_resources…").</summary>
    public static string BasisLine(AgentGatewayResponse r)
    {
        var parts = new List<string>();
        if (r.evidence != null)
            foreach (var e in r.evidence)
                if (!string.IsNullOrWhiteSpace(e.fact)) parts.Add(Plain(e.fact));
        string line = parts.Count > 0 ? UiText.Translate("Bilgi kaynağı: ") + string.Join(" · ", parts) : "";
        if (r.assumptions != null && r.assumptions.Count > 0)
            line += (line != "" ? " · " : "") + UiText.Format("ai.assumptions", Plain(string.Join("; ", r.assumptions))).TrimEnd(' ', '·');
        return line;
    }

    // Model and player text is shown as text, never as TMP rich-text markup.
    private static string Plain(string text) =>
        string.IsNullOrEmpty(text) ? "" : text.Replace("<", "‹").Replace(">", "›");

    private void SetState(string state) => SetText(queryStatusText, UiText.Translate(state));

    /// <summary>Empties the chat and starts a fresh conversation; a pending plan stays on its own card.</summary>
    public void ClearChat()
    {
        if (chatContent == null) return;
        for (int i = chatContent.childCount - 1; i >= 0; i--) Destroy(chatContent.GetChild(i).gameObject);
        _conversationId = Guid.NewGuid().ToString("N");
        if (latestButton != null) latestButton.gameObject.SetActive(false);
    }

    private TMP_Text AddChat(string richText, Color color)
    {
        if (chatContent == null) return null;
        bool follow = chatScroll == null || chatScroll.verticalNormalizedPosition <= 0.02f;
        var line = UiTheme.Text(chatContent.gameObject, "ChatLine", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
            UiTheme.SizeSmall, color, richText);
        line.enableAutoSizing = false;
        UiTheme.PreserveContent(line);
        line.overflowMode = TextOverflowModes.Overflow;
        line.textWrappingMode = TextWrappingModes.Normal;
        while (chatContent.childCount > MaxChatLines)
        {
            var oldest = chatContent.GetChild(0);
            oldest.SetParent(null);
            Destroy(oldest.gameObject);
        }
        if (chatScroll != null && follow && isActiveAndEnabled) StartCoroutine(ScrollChatToEnd());
        else if (latestButton != null) latestButton.gameObject.SetActive(true);
        return line;
    }

    private void OnEnable()
    {
        unread = false;
    }

    private System.Collections.IEnumerator ScrollChatToEnd()
    {
        yield return null; // after the layout pass sized the new line
        if (chatScroll != null) chatScroll.verticalNormalizedPosition = 0f;
    }

    // One rating per reply; the log carries ids, kind, model and latency, never player or model text.
    private void AddFeedbackRow(AiFeedbackLog entry)
    {
        if (chatContent == null) return;
        var row = UiTheme.Rect(chatContent.gameObject, "Feedback", Vector2.zero, Vector2.one);
        // A quiet question with two small marks, right-aligned and muted: it rates the answer and must not read as the
        // plan's Approve / Reject (owner playtest 2026-11-11: two large framed buttons under every reply).
        row.gameObject.AddComponent<LayoutElement>().minHeight = 20f;
        var ask = UiTheme.Text(row.gameObject, "Ask", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-54f, 0f), 11f,
            UiTheme.Muted, UiText.Format("ai.feedback.ask"), TextAlignmentOptions.MidlineRight);
        ask.overflowMode = TextOverflowModes.Overflow;  // the row is lower than the default ellipsis needs
        ask.enableAutoSizing = false;
        Button up = null, down = null;
        void Rate(string rating, Button chosen)
        {
            up.interactable = down.interactable = false;
            (chosen == up ? down : up).gameObject.SetActive(false);
            foreach (var bar in chosen.GetComponentsInChildren<Image>()) if (bar.name == "Bar") bar.color = UiTheme.GoldText;
            ask.text = UiText.Format("ai.feedback.thanks");
            entry.rating = rating;
            WriteFeedback(entry);
        }
        up = UiTheme.GlyphButton(row.gameObject, "Up", "check", UiTheme.Muted, 20f, onClick: () => Rate("up", up));
        down = UiTheme.GlyphButton(row.gameObject, "Down", "cross", UiTheme.Muted, 20f, onClick: () => Rate("down", down));
        foreach (var (button, x) in new[] { (up, -28f), (down, -4f) })
        {
            var rt = (RectTransform)button.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(x, 0f);
        }
    }

    private static void WriteFeedback(AiFeedbackLog entry)
    {
        entry.timestamp = DateTime.UtcNow.ToString("o");
        string path = System.IO.Path.Combine(Application.persistentDataPath, "ai_feedback.jsonl");
        try { System.IO.File.AppendAllText(path, JsonUtility.ToJson(entry) + "\n"); }
        catch (Exception e) { Debug.LogWarning($"[AiCommanderPanel] Feedback not saved ({path}): {e.Message}"); }
    }

    // The model often repeats its ActionPlan as a fenced JSON block; an unclosed fence runs to the end.
    private static string StripCodeBlocks(string text) =>
        string.IsNullOrEmpty(text) ? text : System.Text.RegularExpressions.Regex.Replace(text, "```[\\s\\S]*?(```|$)", "").Trim();

    private void ShowError(string reason)
    {
        Debug.LogWarning($"[AiCommanderPanel] AI query failed: {reason}");
        AddChat(UiText.Format("ai.chat.error",Plain(reason)), new Color(1f, 0.55f, 0.5f));
        ShowMessage(reason, "", retry: !string.IsNullOrEmpty(_lastQuery));
        SetState("Hata");
    }

    // A failed or explanatory reply does not revoke the host's existing proposal.
    private void ShowMessage(string text, string threat, bool retry)
    {
        if (_pendingPlan != null)
        {
            PopulateUI(_pendingPlan, shownVerdict);
            if (retryButton != null) retryButton.gameObject.SetActive(retry);
            return;
        }
        _pendingPlan = null;
        _shownPlan = null;
        SetText(summaryText, text);
        SetText(confidenceText, "");
        SetText(threatText, threat);
        SetText(evidenceText, "");
        ClearActions();
        if (approveButton != null) approveButton.interactable = false;
        if (retryButton != null) retryButton.gameObject.SetActive(retry);
    }

    private void ClearActions()
    {
        if (mapPreview != null && mapPreview.SelectedPlanId != _pendingPlan?.plan_id) mapPreview.Clear();
        costRows.Clear();
        if (actionsContainer == null) return;
        foreach (Transform child in actionsContainer)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    public const float ChatBottomWithPlan = 0.57f, ChatBottomWithRetry = 0.15f, ChatBottomAlone = 0.03f;

    /// <summary>What the panel shows in a state: the plan block only while a plan is on screen, Approve / Reject only
    /// while it can be approved. Without a plan the chat takes the room (owner playtest 2026-11-10: four buttons and an
    /// empty box with nothing to act on).</summary>
    public static (bool planBlock, bool decide, float chatBottom) Layout(bool planShown, bool approvable, bool retry) =>
        (planShown, planShown && approvable, planShown ? ChatBottomWithPlan : retry ? ChatBottomWithRetry : ChatBottomAlone);

    private void RefreshLayout()
    {
        bool shown = _shownPlan != null, approvable = _pendingPlan != null;
        bool retry = retryButton != null && retryButton.gameObject.activeSelf;
        int state = (shown ? 1 : 0) | (approvable ? 2 : 0) | (retry ? 4 : 0);
        if (state == _layoutState) return;
        _layoutState = state;
        var (planBlock, decide, chatBottom) = Layout(shown, approvable, retry);
        foreach (var graphic in new Component[] { threatText, confidenceText, evidenceText, askWhyButton, fixButton,
                                                  actionsContainer != null ? actionsContainer.parent : null })
            if (graphic != null) graphic.gameObject.SetActive(planBlock);
        if (approveButton != null) approveButton.gameObject.SetActive(decide);
        if (rejectButton != null) rejectButton.gameObject.SetActive(decide);
        if (chatScroll != null)
        {
            var chat = (RectTransform)chatScroll.transform;
            chat.anchorMin = new Vector2(chat.anchorMin.x, chatBottom);
        }
        if (retryButton != null)
        {
            // With a plan on screen it sits over the action list (as before); alone it takes the bottom row.
            var rt = (RectTransform)retryButton.transform;
            rt.anchorMin = new Vector2(0.28f, shown ? 0.31f : 0.03f);
            rt.anchorMax = new Vector2(0.72f, shown ? 0.41f : 0.13f);
        }
    }

    private void Update()
    {
        RefreshLayout();
        if (layaButton != null) RefreshLayaButton(); // The sidecar fit ends on its own.
        if (uiLanguage != GameSettings.Language)
        {
            uiLanguage = GameSettings.Language;
            var cancelLabel = cancelButton != null ? cancelButton.GetComponentInChildren<TMP_Text>(true) : null;
            if (cancelLabel != null) cancelLabel.text = uiLanguage == 0 ? "İptal" : "Cancel";
        }
        // The status label has the room for it; next to the model estimate it was cut off (live frame 2026-11-11).
        if (_pendingPlan != null && !queryBusy && Time.unscaledTime >= _nextAgeTick)
        {
            _nextAgeTick = Time.unscaledTime + 1f;
            SetText(queryStatusText, UiText.Format("ai.plan.age", Mathf.FloorToInt(Time.time - _planShownAt),
                Mathf.FloorToInt(GameData.Constants.advisor.planStaleSeconds)));
        }
        if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded)
        {
            if (_pendingPlan != null) SetState("Hazır"); // not "Plan waiting" for a plan that is gone
            _pendingPlan = null;
            FinishPendingApprovals();
            if (_shownPlan != null) ShowMessage(UiText.Translate("Maç bitti."), "", retry: false); // the card of an ended match goes
            if (retryButton != null) retryButton.gameObject.SetActive(false);
            if (approveButton != null) approveButton.interactable = false;
            if (askButton != null) askButton.interactable = false;
        }
        if (IsOpen && _shownPlan != null && shownLanguage != GameSettings.Language)
        {
            var scroll=actionsContainer!=null?actionsContainer.GetComponentInParent<ScrollRect>():null;
            float position=scroll!=null?scroll.verticalNormalizedPosition:1f;
            PopulateUI(_shownPlan,shownVerdict);
            if(scroll!=null)
            {
                Canvas.ForceUpdateCanvases(); // New labels need their laid-out width before calculating wrapped height.
                RefreshCostRows();
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition=position;
            }
        }
        if (!IsOpen || costRows.Count == 0 || Time.unscaledTime < nextCostRefresh) return;
        nextCostRefresh = Time.unscaledTime + 0.25f;
        RefreshCostRows();
    }

    private void RefreshCostRows()
    {
        // ponytail: scans current casters per operation at 4 Hz; cache only if profiling shows this as a hotspot.
        previewCasts.Clear();
        projection.Reset();
        if (costRows.Count == 0) return;
        var previewState = GameActionValidator.GetCurrentAuthoritativeState(_currentPlayerId);
        foreach (var row in costRows)
        {
            if (row.label == null) continue;
            projection.Note(row.action);
            string text = row.prefix + CalculateActionCostDisplay(row.action, previewCasts, previewState) + row.suffix;
            if (row.label.text != text) row.label.text = text;
            // The live estimate must remain readable rather than disappear behind the fixed two-line card height.
            var layout = row.label.GetComponentInParent<LayoutElement>();
            float width = row.label.rectTransform.rect.width;
            if (layout != null && width > 0) layout.preferredHeight = Mathf.Max(56, row.label.GetPreferredValues(text, width, Mathf.Infinity).y + 8);
        }
    }

    // ── Public API ────────────────────────────────────────────────────────

    /// <summary>
    /// Show a new ActionPlan for approval.
    /// Section 64.1: overwrites any previous pending plan.
    /// </summary>
    public void ShowPlan(ActionPlanData plan, string playerId)
    {
        ShowPlan(plan, playerId, null);
        AiRequestRouter.RememberDebugPlan(playerId, plan);
        HudOverlay.Instance?.Notifications?.Close();
        if (panelRoot != null) panelRoot.SetActive(true);
    }

    // `verdict`: the gateway reply carrying the host validator's per-action results (null for local plans).
    private void ShowPlan(ActionPlanData plan, string playerId, AgentGatewayResponse verdict)
    {
        // Gateway plans arrive stamped; locally built ones (cheat menu) get their id here.
        if (string.IsNullOrEmpty(plan.plan_id)) plan.plan_id = Guid.NewGuid().ToString("N");
        bool rejected = verdict != null && verdict.validation_status != "valid";
        _shownPlan = plan;
        _pendingPlan = rejected ? null : plan;   // Overwrites previous (Section 64.1); a rejected plan is never approvable
        _planShownAt = Time.time;
        _nextAgeTick = 0f;
        _currentPlayerId = playerId;
        PopulateUI(plan, verdict);
        if (approveButton != null) approveButton.interactable = !queryBusy && !rejected;
        if (retryButton != null) retryButton.gameObject.SetActive(false);
    }

    public void HidePanel()
    {
        if (panelRoot != null)
            panelRoot.SetActive(false);
        if (mapPreview != null) mapPreview.Refresh();
    }

    private void NotifyReply()
    {
        if (IsOpen) return;
        unread = true;
        HudOverlay.Toast(GameSettings.Language == 0 ? "AI: yeni mesaj" : "AI: new message");
    }

    public void TogglePanel()
    {
        if (panelRoot != null)
        {
            bool showLatest = unread;
            HudOverlay.Instance?.Notifications?.Close();
            panelRoot.SetActive(!panelRoot.activeSelf);
            if (panelRoot.activeSelf)
            {
                unread = false;
                if (showLatest && chatScroll != null)
                {
                    StartCoroutine(ScrollChatToEnd());
                    if (latestButton != null) latestButton.gameObject.SetActive(false);
                }
            }
        }
        else
        {
            gameObject.SetActive(!gameObject.activeSelf);
        }
    }

    // ── UI population ─────────────────────────────────────────────────────

    private void PopulateUI(ActionPlanData plan, AgentGatewayResponse verdict = null)
    {
        if (plan == null) return;
        shownLanguage=GameSettings.Language;
        shownVerdict=verdict;

        SetText(summaryText, plan.summary);

        // Section 64.3 / D-AI-6: the model's confidence is a small label; applicability (host validator) is the measure.
        SetText(confidenceText, UiText.Format("ai.confidence",plan.confidence));
        var checks = verdict != null && (verdict.validation_status == "valid" || verdict.validation_status == "invalid")
            ? verdict.validation_results : null;
        int total = plan.actions?.Count ?? 0;
        int ok = checks == null ? 0 : checks.FindAll(c => c.valid).Count;
        SetText(threatText, checks == null ? UiText.Translate("Uygulanabilirlik: kontrol edilmedi") : UiText.Format("ai.applicability",ok,total));

        SetText(evidenceText, "");  // the basis is a chat line now; the snapshot version was internal

        // Populate action items
        ClearActions();
        if (actionsContainer != null)
        {
            if (plan.actions != null)
            {
                int row = 0;
                foreach (var action in plan.actions)
                {
                    PlanCheckResult check = checks != null && row < checks.Count ? checks[row] : null;
                    GameObject item;
                    if (actionItemPrefab != null)
                    {
                        item = Instantiate(actionItemPrefab, actionsContainer);
                    }
                    else
                    {
                        item = UiTheme.Panel(actionsContainer.gameObject, "ActionItem", Vector2.zero, Vector2.zero,
                            UiTheme.WoodDark, card: true, raycast: false).gameObject;
                        var le = item.AddComponent<LayoutElement>();
                        le.minHeight = 52;
                        le.preferredHeight = 56;
                        le.flexibleWidth = 1f;
                        UiTheme.Text(item, "ActionText", Vector2.zero, Vector2.one, new Vector2(10, 4), new Vector2(-10, -4),
                            13f, UiTheme.Ivory, "");
                    }

                    // Section 64.3: cost is calculated from UNITY authoritative data, not from LLM
                    string mark = check == null ? "" : check.valid ? "<color=#7CD67C>[OK]</color> " : "<color=#FF7A6E>[X]</color> ";
                    string prefix = $"{mark}<b>{Plain(action?.description)}</b>"
                        + (string.IsNullOrEmpty(action?.reason) ? "" : $" <color=#C9D3DD><i>— {Plain(action.reason)}</i></color>") + "\n<color=#E8C77A>";
                    string suffix = "</color>";
                    if (check != null && !check.valid)
                        suffix += $"\n<color=#FF9A8E>{Plain(UiText.Reason($"[{check.code}: {check.message}]"))}</color>";

                    var tmpLabel = item.GetComponentInChildren<TMP_Text>();
                    var image = item.GetComponent<Image>();
                    if (image != null && mapPreview != null)
                    {
                        image.raycastTarget = true;
                        var select = item.GetComponent<Button>();
                        if (select == null) select = item.AddComponent<NfButton>();
                        select.targetGraphic = image;
                        select.onClick.AddListener(() => { mapPreview.Select(plan, action); });
                        suffix += "\n<color=#A8B7C7>" + UiText.Format("plan.preview.hint") + "</color>";
                    }
                    if (tmpLabel != null)
                    {
                        tmpLabel.textWrappingMode = TextWrappingModes.Normal;
                        tmpLabel.overflowMode = TextOverflowModes.Overflow;
                        costRows.Add((tmpLabel, action, prefix, suffix));
                    }
                    var fade = item.AddComponent<PanelTween>();
                    fade.Play(row++ * 0.06f);
                }
            }
        }
        RefreshCostRows();
    }

    private int shownLanguage=-1;
    [NonSerialized] private AgentGatewayResponse shownVerdict;

    private static void SetText(TMP_Text tmp, string text)
    {
        if (tmp != null) tmp.text = text;
    }

    /// <summary>
    /// Calculate display cost from authoritative Unity data (Section 8.1–8.2 tables).
    /// NEVER use cost from LLM output.
    /// </summary>
    public string CalculateActionCostDisplay(ActionData action)
    {
        projection.Reset();
        return CalculateActionCostDisplay(action, null, null);
    }

    private string CalculateActionCostDisplay(ActionData action, HashSet<(Unit, string)> plannedCasts, AuthoritativePlayerState previewState)
    {
        if (action == null || string.IsNullOrEmpty(action.actionType))
            return UiText.Translate("Cost: unknown (invalid action)");

        switch (action.actionType)
        {
            case "TRAIN_UNIT":
                if (Enum.TryParse(action.unitType, out UnitType ut))
                {
                    var uDef = GameData.GetUnit(ut);
                    int cnt = Math.Max(1, action.count);
                    string sendTo = TargetText(action);
                    return UiText.Format("ai.cost.train",CostText(uDef.cost,cnt),uDef.populationCost*cnt,UiText.Translate(uDef.trainedAt))
                           + (sendTo != "" ? $" → {sendTo}" : " · " + UiText.Format("plan.preview.noLocation"));
                }
                return UiText.Translate("Cost: Unknown unit definition");

            case "BUILD":
                if (Enum.TryParse(action.buildingType, out BuildingType bt))
                {
                    var bDef = GameData.GetBuilding(bt);
                    return UiText.Format("ai.cost.build",CostText(bDef.cost),bDef.minAge);
                }
                return UiText.Translate("Cost: Unknown building definition");

            case "MOVE_GROUP":
                int unitCount = action.unitIds != null ? action.unitIds.Count : 0;
                return UiText.Format("ai.cost.move",unitCount,TargetText(action));

            case "RESEARCH":
                string tId = action.technologyId ?? "Tech";
                var tDef = GameData.FindTechnology(tId);
                if (tDef != null)
                {
                    return UiText.Format("ai.cost.research",CostText(tDef.cost),tDef.age,UiText.Translate(tDef.name)) + " · " + UiText.Format("plan.preview.noLocation");
                }
                return UiText.Format("ai.cost.tech.unknown",tId);

            case "CAST_OPERATION":
                var opDef = GameData.GetOperation(action.operationType);
                if (opDef == null) return UiText.Format("ai.cost.op.unknown",action.operationType);
                Unit target = AiPlanPreview.VisibleTarget(action.targetUnitId, _currentPlayerId);
                if (target == null) return UiText.Translate("Current cost: unknown • target unavailable • host rechecks");
                var caster = OperationService.NearestAdept(_currentPlayerId, target.transform.position, opDef.name, plannedCasts, previewState?.numberEssence);
                if (caster == null) return UiText.Translate("Current cost: unknown • no available Adept • host rechecks");
                string block = OperationService.TargetBlock(caster, opDef, target, action.operationValue) ?? OperationService.CasterBlock(caster, opDef, previewState?.numberEssence);
                if (plannedCasts?.Contains((caster, opDef.name)) ?? false) block = "caster already used earlier in plan";
                if (block == null)
                {
                    if (opDef.cooldown > 0) plannedCasts?.Add((caster, opDef.name));
                    if (previewState != null) previewState.numberEssence -= OperationService.EffectiveCost(caster, opDef);
                }
                return UiText.Format("ai.cost.cast",OperationService.EffectiveCost(caster,opDef),caster.unitId,UiText.Reason(block??"ready"))
                    + "\n" + projection.Describe(_currentPlayerId,opDef,caster,target,action.operationValue,block);

            default:
                return UiText.Translate("(Cost: Free or Non-authoritative)");
        }
    }

    /// <summary>"120 Yiyecek, 40 Altın": resource names instead of the F/W/G letters.</summary>
    public static string CostText(ResourceCost cost, int times = 1)
    {
        var parts = new List<string>(3);
        if (cost.food > 0) parts.Add($"{cost.food * times} {UiText.Translate("Food")}");
        if (cost.wood > 0) parts.Add($"{cost.wood * times} {UiText.Translate("Wood")}");
        if (cost.gold > 0) parts.Add($"{cost.gold * times} {UiText.Translate("Gold")}");
        return parts.Count > 0 ? string.Join(", ", parts) : UiText.Translate("Free");
    }

    // ── Button handlers ───────────────────────────────────────────────────

    public void OnApproveClicked()
    {
        if (queryBusy) return;
        Debug.Log("[AiCommander] APPROVE button clicked by player!");
        if (_pendingPlan == null)
        {
            Debug.LogWarning("[AiCommander] No pending plan to approve (Duplicate / Already processed).");
            return;
        }

        ActionPlanData planToExecute = _pendingPlan;
        _pendingPlan = null; // Clear immediately to block duplicate approvals!

        // The panel stays open: the chat shows each action's result (A3-02).
        ShowMessage("", "", retry: false);
        SetState("Onaylandı");

        // A client's plan is validated and executed by the host only; the host answers with FusionCommands.Rpc_Result.
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            bool sent = FusionSession.Instance != null && FusionSession.Instance.SendPlanDecision(planToExecute.plan_id, true);
            LogDecision(sent ? "APPROVE_SENT_TO_HOST" : "REJECT_NO_HOST", planToExecute, executed: false);
            if (sent)
            {
                sentPlans[planToExecute.plan_id] = (planToExecute, false);
                Runner.StartCoroutine(WaitForPlanResult(planToExecute.plan_id));
                AddChat(UiText.Translate("<b>Sonuç:</b> plan hosta gönderildi…"), UiTheme.Muted);
                OnPlanApproved?.Invoke(planToExecute);
            }
            else AddChat(UiText.Translate("<b>Sonuç:</b> host bağlantısı yok; plan gönderilmedi."), new Color(1f, 0.55f, 0.5f));
            return;
        }

        bool executed = AiRequestRouter.DecidePlan(_currentPlayerId, planToExecute.plan_id, true, out string failReason, out string report);
        // A rollback's full English reason goes to the chat below; the toast only says it happened.
        HudOverlay.Toast(executed ? UiText.Translate("Plan approved") : failReason != null && failReason.Contains("plan rolled back")
            ? UiText.Format("ai.rolledback") : UiText.Format("ai.rejected",Plain(UiText.Reason(failReason))));
        if (!executed) SetState("Hazır"); // a plan the host rejected on approval was not approved
        LogDecision(executed ? "APPROVE" : "REJECT_VALIDATION_FAILED", planToExecute, executed);
        ShowPlanResult(planToExecute, executed, string.IsNullOrEmpty(report) ? failReason : report);
        if (executed) OnPlanApproved?.Invoke(planToExecute);
    }

    // Client: the host's answer to the plan this player sent (FusionCommands.Rpc_ResultTo).
    public void OnHostPlanResult(string planId, bool ok, string message)
    {
        if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded) return;
        if (!sentPlans.TryGetValue(planId, out var sent)) return;
        sentPlans.Remove(planId);
        ShowPlanResult(sent.Plan, ok, message);
        NotifyReply();
    }

    private System.Collections.IEnumerator WaitForPlanResult(string planId)
    {
        float deadline = Time.realtimeSinceStartup + 15f;
        string match = ClientNetworkSync.Instance?.OutcomeMatchId;
        var poll = new WaitForSecondsRealtime(0.25f);
        while (this != null && sentPlans.TryGetValue(planId, out var sent))
        {
            if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded)
            {
                _pendingPlan = null;
                FinishPendingApprovals();
                yield break;
            }
            if (!sent.Reported && Time.realtimeSinceStartup >= deadline)
            {
                sentPlans[planId] = (sent.Plan, true);
                ReportUnconfirmedPlan();
            }
            if (Time.realtimeSinceStartup >= deadline && sent.Plan.actions != null)
            {
                var sync = ClientNetworkSync.Instance;
                if (sync != null && sync.isConnectedToHost && !string.IsNullOrEmpty(sync.OutcomeMatchId)
                    && Time.unscaledTime - sync.OutcomeReceivedAt <= 15f)
                {
                    match ??= sync.OutcomeMatchId;
                    if (sync.OutcomeMatchId == match)
                    {
                        foreach (var row in sync.ActionOutcomes)
                        {
                            if (row == null || row.planId != planId || string.IsNullOrEmpty(row.id)
                                || row.actionIndex < 0 || row.actionIndex >= sent.Plan.actions.Count) continue;
                            var action = sent.Plan.actions[row.actionIndex];
                            if (action != null && action.actionType == row.actionType)
                                WatchOutcome(planId, row.actionIndex, action);
                        }
                    }
                }
            }
            yield return poll;
        }
    }

    private void FinishPendingApprovals()
    {
        foreach (var sent in sentPlans.Values)
        {
            if (sent.Reported) continue;
            ReportUnconfirmedPlan();
            break;
        }
        sentPlans.Clear();
    }

    private void ReportUnconfirmedPlan()
    {
        AddChat(GameSettings.Language == 0 ? "Plan sonucu doğrulanamadı. Otomatik yeniden yürütülmeyecek."
            : "Plan result could not be confirmed. It will not run again automatically.", UiTheme.Muted);
        NotifyReply();
    }

    // `message`: a per-action report (FormatReport) or, for a plan refused as a whole, its reason.
    private void ShowPlanResult(ActionPlanData plan, bool ok, string message)
    {
        // The host reports the steps GoalMacros.Expand compiled; a GOAL it could not fill stays one entry.
        var rows = GoalMacros.ReportRows(plan.actions, true);
        string[] entries = ParseReport(message, rows.Count);
        if (entries == null) entries = ParseReport(message, (rows = GoalMacros.ReportRows(plan.actions, false)).Count);
        if (entries == null)
        {
            AddChat(ok ? (GameSettings.Language == 0 ? "Host yanıtı alındı; eylem ayrıntıları doğrulanamadı." : "Host reply received; action details could not be confirmed.") : UiText.Format("ai.result.rejected",Plain(UiText.Reason(message))),
                ok ? UiTheme.Ivory : new Color(1f, 0.55f, 0.5f));
            if (ok && plan.actions != null)
                for (int i = 0; i < plan.actions.Count; i++) WatchOutcome(plan.plan_id, i, plan.actions[i]);
            return;
        }
        var sb = new System.Text.StringBuilder(UiText.Translate("<b>Sonuç:</b>"));
        ActionData header = null;
        for (int i = 0; i < entries.Length; i++)
        {
            var (a, goal) = rows[i];
            if (goal != null && goal != header) sb.Append($"\n<b>{Plain(string.IsNullOrEmpty(goal.description) ? goal.goal : goal.description)}</b>");
            header = goal;
            char status = entries[i][0];
            string what = (goal != null ? "  " : "") + Plain(string.IsNullOrEmpty(a.description) ? a.actionType : a.description);
            if (status == 'Q' || status == 'S')
            {
                sb.Append($"\n<color=#7CD67C>[OK]</color> {what}: {UiText.Translate(status == 'Q' ? "kuyruğa alındı" : "başladı")}");
                WatchOutcome(plan.plan_id, i, a);
            }
            else if (status == 'X')
                sb.Append(UiText.Format("ai.result.row.rejected",what,Plain(entries[i].Length>2?entries[i].Substring(2):"?")));
            else
                sb.Append(UiText.Format("ai.result.row.skipped",what));
        }
        AddChat(sb.ToString(), UiTheme.Ivory);
    }

    // Report entries: Q queued, S started, X:reason rejected, - skipped because another action was rejected.
    // Rpc_Result carries at most 200 characters, so rejection reasons share what the status codes leave.
    private static string FormatReport(List<string> entries)
    {
        int rejected = entries.FindAll(x => x.StartsWith("X:")).Count;
        int budget = rejected == 0 ? 0 : Mathf.Max(8, (190 - 2 * entries.Count) / rejected);
        for (int i = 0; i < entries.Count; i++)
        {
            string e = entries[i].Replace('|', '/');
            entries[i] = e.Length > budget + 2 && e.StartsWith("X:") ? e.Substring(0, budget + 2) : e;
        }
        return string.Join("|", entries);
    }

    public static string[] ParseReport(string report, int actionCount)
    {
        if (string.IsNullOrEmpty(report) || actionCount == 0) return null;
        string[] entries = report.Split('|');
        if (entries.Length != actionCount) return null;
        foreach (string e in entries)
            if (e.Length == 0 || "QSX-".IndexOf(e[0]) < 0 || (e.Length > 1 && e[1] != ':')) return null;
        return entries;
    }

    private void WatchOutcome(string planId, int actionIndex, ActionData action)
    {
        if (action == null || (action.actionType != "TRAIN_UNIT" && action.actionType != "BUILD")
            || !watchedOutcomes.Add((planId, actionIndex))) return;
        Runner.StartCoroutine(WatchUntil(planId, actionIndex, action, _currentPlayerId, gameObject.scene));
    }

    // Null means pending or insufficient evidence, never failure inferred from missing objects.
    public static string OutcomeLine(ActionData action, ICollection<AiActionOutcome> rows)
    {
        if (action == null || (action.actionType != "TRAIN_UNIT" && action.actionType != "BUILD")) return null;
        int need = action.actionType == "TRAIN_UNIT" ? Mathf.Max(1, action.count) : 1;
        if (rows.Count != need) return null;
        int completed = 0, cancelled = 0, lost = 0;
        foreach (var r in rows)
        {
            if (r == null || r.actionType != action.actionType) return null;
            if (r.state == "Completed") completed++;
            else if (r.state == "Cancelled") cancelled++;
            else if (r.state == (action.actionType == "BUILD" ? "Destroyed" : "ProducerLost")) lost++;
            else return null;
        }
        bool tr = GameSettings.Language == 0;
        if (action.actionType == "BUILD")
            return UiText.Translate(action.buildingType) + (completed == 1 ? (tr ? " inşaatı tamamlandı." : " construction completed.")
                : cancelled == 1 ? (tr ? " inşaatı iptal edildi." : " construction cancelled.") : (tr ? " şantiyesi yıkıldı." : " construction site destroyed."));
        if (completed == need) return UiText.Format("ai.outcome.train", need, UiText.Translate(action.unitType));
        return tr ? $"{completed}/{need} {UiText.Translate(action.unitType)} eğitildi; {cancelled} iptal, {lost} üretici kaybı."
            : $"{completed}/{need} {UiText.Translate(action.unitType)} trained; {cancelled} cancelled, {lost} producer lost.";
    }

    private const float OutcomeTimeoutSeconds = 600f;

    private System.Collections.IEnumerator WatchUntil(string planId, int actionIndex, ActionData action, string team, UnityEngine.SceneManagement.Scene scene)
    {
        var wait = new WaitForSecondsRealtime(1f);
        float started = Time.unscaledTime;
        float until = Time.unscaledTime + OutcomeTimeoutSeconds;
        var known = new Dictionary<string, AiActionOutcome>();
        string match = null;
        while (Time.unscaledTime < until)
        {
            yield return wait;
            if (this == null || gameObject.scene != scene) yield break;
            var net = RTSNetworkManager.Instance;
            if ((GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded)
                || (net != null && net.lobbyState != NetworkLobbyState.InGame)) break;
            string epoch;
            List<AiActionOutcome> rows;
            if (CombatSystem.IsAuthority)
            {
                epoch = AiRequestRouter.HostOutcomeMatchId;
                rows = VisibilityService.FilterActionOutcomes(team);
            }
            else
            {
                var sync = ClientNetworkSync.Instance;
                if (sync == null || !sync.isConnectedToHost || Time.unscaledTime - sync.OutcomeReceivedAt > 15f)
                {
                    if (Time.unscaledTime - started > 15f) break;
                    continue;
                }
                epoch = sync.OutcomeMatchId;
                rows = sync.ActionOutcomes;
            }
            if (match != null && epoch != match) break;
            foreach (var r in rows)
                if (r != null && !string.IsNullOrEmpty(r.id) && r.planId == planId && r.actionIndex == actionIndex && r.actionType == action.actionType)
                {
                    match = epoch;
                    // Terminal evidence stays terminal even if an older sample reappears or history is trimmed.
                    if (!known.TryGetValue(r.id, out var old) || old.state == "Queued" || old.state == "Started") known[r.id] = r;
                }
            string line = OutcomeLine(action, known.Values);
            if (line == null) continue;
            AddChat(UiText.Format("ai.chat.result",Plain(line)), UiTheme.GoldText);
            NotifyReply();
            yield break;
        }
        if (this == null || gameObject.scene != scene) yield break;
        string what = Plain(string.IsNullOrEmpty(action.description) ? action.actionType : action.description);
        AddChat(GameSettings.Language == 0 ? $"{what}: tamamlanma doğrulanamadı. Otomatik tekrar yapılmayacak."
            : $"{what}: completion could not be confirmed. It will not run again automatically.", UiTheme.Muted);
        NotifyReply();
    }

    // Host/offline only. `team` comes from the session or the sending connection, never from the plan.
    // Section 64.2: validate every action against current host state, then execute all or nothing.
    public static bool ExecutePlanOnHost(ActionPlanData plan, string team, out string reason) =>
        ExecutePlanOnHost(plan, team, out reason, out _);

    // `report`: per-action results (FormatReport) for the asking player's chat; empty when the plan is refused as a whole.
    public static bool ExecutePlanOnHost(ActionPlanData plan, string team, out string reason, out string report)
    {
        reason = "invalid plan";
        report = "";
        if (plan == null) return false;
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        { reason = GameActionValidator.RejectionReason.NotAuthorized + ": host authority required"; return false; }
        if (NetworkedActionRequest.Instance == null) { reason = "no host executor"; return false; }
        var (allValid, results) = GameActionValidator.ValidatePlan(plan.actions, null, team);
        if (!allValid)
        {
            string failures = "";
            var entries = new List<string>();
            foreach (var r in results)
            {
                if (!r.IsValid) failures += $"[{r.RejectionCode}: {r.Message}] ";
                entries.Add(r.IsValid ? "-" : $"X:{r.Message}");
            }
            Debug.LogWarning($"[AiCommander FAIL] {team} plan '{plan.plan_id}' rejected atomically: {failures}");
            reason = failures;
            if (entries.Count == (plan.actions?.Count ?? 0)) report = FormatReport(entries);
            return false;
        }

        string matchId = RTSNetworkManager.Instance != null ? RTSNetworkManager.Instance.roomName : "NumerForge_Room_1";
        if (!GameActionValidator.TryRegisterPlanExecution(plan.plan_id, matchId, team))
        {
            Debug.LogWarning($"[AiCommander FAIL] {team} plan '{plan.plan_id}' rejected: missing or already executed plan_id.");
            reason = "missing or already executed plan_id";
            return false;
        }

        Debug.Log($"[AiCommander PASS] {team} plan '{plan.plan_id}' validated, executing: {plan.summary}");
        var executed = new List<string>();
        int failed = ExecutePlanActionsAuthoritative(plan, team, executed, out int residual);
        report = FormatReport(executed);
        if (failed > 0)
        {
            reason = residual == 0 ? $"{failed} action(s) failed after validation; plan rolled back, nothing executed"
                : $"{failed} action(s) failed after validation; plan rolled back except {residual} research/cast/move order(s) that cannot be undone";
            return false;
        }
        reason = plan.summary;
        return true;
    }

    public void OnRejectClicked()
    {
        Debug.Log("[AiCommander] REJECT button clicked by player!");
        if (_pendingPlan == null)
        {
            Debug.LogWarning("[AiCommander] No pending plan to reject.");
            return;
        }

        ActionPlanData planToReject = _pendingPlan;
        _pendingPlan = null; // Clear immediately!

        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            FusionSession.Instance?.SendPlanDecision(planToReject.plan_id, false);
        else AiRequestRouter.DecidePlan(_currentPlayerId, planToReject.plan_id, false, out _, out _);

        // Section 64: Reject -> NO state change
        Debug.Log($"[AiCommander] REJECT — plan rejected by player: {planToReject.summary}");
        LogDecision("REJECT", planToReject, executed: false);

        HudOverlay.Toast("Plan rejected");
        OnPlanRejected?.Invoke(planToReject);
        ShowMessage(UiText.Translate("Plan reddedildi."), "", retry: false);
        SetState("Hazır"); // the status label was showing the plan's age
        HidePanel();
    }

    public void OnAskWhyClicked()
    {
        if (_shownPlan == null) return;
        var reasons = new System.Text.StringBuilder(UiText.Translate("<b>Neden:</b>"));
        foreach (var a in _shownPlan.actions)
            if (!string.IsNullOrEmpty(a.reason)) reasons.Append($"\n• {Plain(string.IsNullOrEmpty(a.description) ? a.actionType : a.description)}: {Plain(a.reason)}");
        if (shownVerdict != null && shownVerdict.validation_status == "invalid")
            reasons.Append($"\n<color=#FF9A8E>Unity: {Plain(shownVerdict.validation_reasons)}</color>");
        AddChat(reasons.ToString(), UiTheme.Muted);
    }

    // Opens a follow-up in the same conversation; the gateway's memory knows which plan is meant.
    public void OnFixClicked()
    {
        if (queryInputField == null) return;
        queryInputField.text = UiText.Translate("Planı şöyle değiştir: ");
        queryInputField.ActivateInputField();
        queryInputField.caretPosition = queryInputField.text.Length;
    }

    // Player-facing: what is there, never a tile coordinate (owner playtest 2026-11-10).
    private string TargetText(ActionData a) =>
        a.targetTile != ActionData.NoTile ? NetworkedActionRequest.PlaceName(_currentPlayerId, TileToWorld(a.targetTile)) : UiText.Translate(a.targetZone) ?? "";

    /// <summary>Nearest idle worker, else any free one; never one already building, whose site a new order would cancel (AR-Q6a loop).</summary>
    public static WorkerUnit PickBuilder(IEnumerable<WorkerUnit> workers, string team, Vector3 buildPos, ICollection<WorkerUnit> taken,
        ISet<string> excluded = null)
    {
        WorkerUnit best = null;
        float shortestDist = float.MaxValue;
        foreach (var w in workers)
        {
            // A second build order would cancel this plan's earlier site; the validator reserved one worker per BUILD.
            if (!GameActionValidator.IsAvailableBuilder(w, team, excluded) || taken.Contains(w)) continue;
            float d = Vector3.Distance(w.transform.position, buildPos);
            if (w.state == UnitState.Idle && d < shortestDist) { best = w; shortestDist = d; }
            else if (best == null) best = w;
        }
        return best;
    }

    // GameActionValidator checks target_tile as a grid tile, so execution must use that same tile's world centre.
    private static Vector3 TileToWorld(Vector2Int tile)
    {
        var gm = GridManager.Instance;
        Vector3 pos = gm != null
            ? CoordinateUtility.GridToWorld(tile, gm.gridSizeX, gm.gridSizeY, gm.nodeRadius * 2f)
            : CoordinateUtility.GridToWorld(tile, 112, 112);
        pos.y = MapVisualBuilder.GetTerrainHeightAtWorld(pos);
        return pos;
    }

    // Runs only after ExecutePlanOnHost validated the plan, so every call below is a direct host call.
    // All or nothing (T3.1): TRAIN and BUILD can be undone with a refund, so they run first; RESEARCH, CAST and MOVE
    // cannot and run only after every undoable action succeeded. On the first failure the rest is skipped and the done
    // TRAIN/BUILD actions are undone. Returns how many actions failed (validation simulates the whole plan, so a failure
    // is a validator gap); `residual` = undo-less actions that had already run. `report`: one FormatReport entry per action.
    private static int ExecutePlanActionsAuthoritative(ActionPlanData plan, string team, List<string> report, out int residual)
    {
        residual = 0;
        if (plan?.actions == null) return 0;
        var net = NetworkedActionRequest.Instance;
        if (net == null)
        {
            Debug.LogError($"[AiCommander Execute FAIL] {team} plan '{plan.plan_id}': no NetworkedActionRequest on host.");
            foreach (var _ in plan.actions) report.Add("X:no host executor");
            return plan.actions.Count;
        }
        // A remote player's plan must not ping or flash its targets on the host's screen.
        bool local = SelectionManager.Instance == null || SelectionManager.Instance.playerTeam == team;
        WorldClickFeedback feedback = local ? WorldClickFeedback.Instance : null;
        var planBuilders = new HashSet<WorkerUnit>();
        var reservedMovers = GameActionValidator.MoveReservations(plan.actions.ConvertAll(GameActionValidator.ActionDataToDictionary));
        int failed = 0;
        var undo = new List<Action>();
        var entries = new string[plan.actions.Count];
        var order = new List<int>();
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < plan.actions.Count; i++)
                if (Undoable(plan.actions[i]) == (pass == 0)) order.Add(i);

        foreach (int actionIndex in order)
        {
            var action = plan.actions[actionIndex];
            if (failed > 0) { entries[actionIndex] = "-"; continue; }
            bool ok = false;
            NetworkedActionRequest.HostRejectReason = null;
            switch (action.actionType)
            {
                case "TRAIN_UNIT":
                    Enum.TryParse(action.unitType, out UnitType unitType);
                    Enum.TryParse(GameData.GetUnit(unitType).trainedAt, out BuildingType bType);
                    int trainCount = Mathf.Max(1, action.count);
                    // Preserve this action's destination without changing other queued units or the manual rally.
                    Vector2Int rallyTile = action.targetTile;
                    bool rally = rallyTile != ActionData.NoTile || GameActionValidator.TryResolveZoneTile(action.targetZone, out rallyTile);
                    ok = true;
                    for (int i = 0; i < trainCount; i++)
                    {
                        Building producer = net.FindBestProductionBuilding(team, bType, unitType);
                        bool queued = producer != null && net.ExecuteHostTrainValidation(team, bType, producer.buildingId, unitType,
                            rally ? TileToWorld(rallyTile) : (Vector3?)null, plan.plan_id, actionIndex);
                        if (queued) undo.Add(() => producer.CancelLastQueuedUnit());
                        ok &= queued;
                    }
                    Debug.Log($"[AiCommander Execute] TRAIN_UNIT: {trainCount}x {action.unitType} queued at {bType}.");
                    break;

                case "MOVE_GROUP":
                {
                    Vector2Int moveTile = action.targetTile;
                    if (moveTile == ActionData.NoTile && !GameActionValidator.TryResolveZoneTile(action.targetZone, out moveTile))
                        break;
                    Vector3 targetPos = TileToWorld(moveTile);

                    var movers = new List<Unit>();
                    foreach (var u in FindObjectsByType<Unit>())
                        if (u != null && !u.IsDead && u.teamId == team && action.unitIds.Contains(u.unitId)) movers.Add(u);
                    if (movers.Count == 0) break;

                    FormationType formation = local && SelectionManager.Instance != null ? SelectionManager.Instance.currentFormation : FormationType.Line;
                    // A plain move would arrive and stand idle: workers gather/help build, soldiers attack what is there.
                    var slots = SelectionManager.PlanGroupMove(movers, formation, targetPos, Vector3.zero, out float? speed);
                    foreach (var (u, slot) in slots) NetworkedActionRequest.OrderAt(u, slot, targetPos, speed);
                    FormationMarch.Begin(slots, speed); // only the plain movers march; gatherers/attackers stay out
                    ok = true;
                    if (feedback != null) feedback.PlayMovePing(targetPos, false);
                    Debug.Log($"[AiCommander Execute] MOVE_GROUP: {movers.Count} units to {targetPos} in {formation} formation.");
                    break;
                }

                case "BUILD":
                {
                    Enum.TryParse(action.buildingType, out BuildingType buildType);
                    Vector3 buildPos = TileToWorld(action.targetTile);

                    WorkerUnit assignedWorker = PickBuilder(FindObjectsByType<WorkerUnit>(), team, buildPos, planBuilders, reservedMovers);

                    ok = assignedWorker != null && net.ExecuteHostBuildValidation(team, assignedWorker.unitId, buildType, buildPos, plan.plan_id, actionIndex);
                    if (ok) { planBuilders.Add(assignedWorker); undo.Add(assignedWorker.CancelConstruction); }
                    if (ok && feedback != null) feedback.PlayObeliskPing(buildPos);
                    break;
                }

                case "CAST_OPERATION":
                {
                    string op = action.operationType ?? "";
                    Unit targetUnit = null;
                    foreach (var u in FindObjectsByType<Unit>())
                    {
                        if (u != null && u.unitId == action.targetUnitId)
                        {
                            targetUnit = u;
                            break;
                        }
                    }
                    ok = targetUnit != null && net.ExecuteHostOperationValidation(team, op, targetUnit.unitId, action.operationValue);
                    if (!ok) break;
                    SpawnSpellEffect(targetUnit.transform.position, op);
                    if (feedback != null) feedback.PlayObeliskPing(targetUnit.transform.position);
                    break;
                }

                case "RESEARCH":
                    ok = net.ExecuteHostResearchValidation(team, action.technologyId ?? "");
                    break;
            }

            entries[actionIndex] = ok ? (action.actionType == "TRAIN_UNIT" ? "Q" : "S")
                                      : $"X:{NetworkedActionRequest.HostRejectReason ?? "failed after validation"}";
            if (!ok)
            {
                failed++;
                Debug.LogError($"[AiCommander Execute FAIL] {team} plan '{plan.plan_id}': {action.actionType} failed after validation " +
                               $"({action.unitType}{action.buildingType}{action.technologyId}{action.operationType} {action.targetUnitId}).");
            }
            else if (!Undoable(action)) residual++;
        }
        if (failed > 0)
        {
            // shortcut: a RESEARCH/CAST/MOVE that already ran stays (no undo for orders and casts); they run last, so
            // only a failing undo-less action after another one leaves `residual` > 0. Add a research cancel if it shows up.
            for (int i = undo.Count - 1; i >= 0; i--) undo[i]();
            for (int i = 0; i < entries.Length; i++)
                if (entries[i][0] != 'X' && Undoable(plan.actions[i])) entries[i] = "-";
            Debug.LogWarning($"[AiCommander Execute] {team} plan '{plan.plan_id}': rolled back {undo.Count} undoable step(s); {residual} undo-less action(s) had run.");
        }
        report.AddRange(entries);
        return failed;
    }

    private static bool Undoable(ActionData a) => a.actionType == "TRAIN_UNIT" || a.actionType == "BUILD";

    private static void SpawnSpellEffect(Vector3 pos, string op)
    {
        GameObject fx = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        fx.name = $"SpellFX_{op}";
        fx.transform.position = pos + Vector3.up * 1.5f;
        fx.transform.localScale = Vector3.one * 0.8f;

        Collider c = fx.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = fx.GetComponent<Renderer>();
        if (r != null)
        {
            Shader shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            Material mat = new Material(shader);
            Color spellColor = (op == "ADD" || op == "MULTIPLY" || op == "POWER")
                ? new Color(0.1f, 0.9f, 0.95f, 0.8f) // Cyan for friendly buffs
                : new Color(0.85f, 0.2f, 0.85f, 0.8f); // Purple/magenta for debuffs/resets
            mat.color = spellColor;
            r.material = mat;
        }

        Destroy(fx, 0.6f);
    }

    // ── Logging ───────────────────────────────────────────────────────────

    private void LogDecision(string decision, ActionPlanData plan, bool executed)
    {
        var log = new CommanderDecisionLog
        {
            timestamp = DateTime.UtcNow.ToString("o"),
            player_id = _currentPlayerId,
            decision = decision,
            plan_summary = plan?.summary ?? "None",
            executed = executed,
        };
        Debug.Log($"[AiCommanderLog] {JsonUtility.ToJson(log)}");
    }
}

// One line of ai_feedback.jsonl (A3-02); no question or reply text.
[Serializable]
public class AiFeedbackLog
{
    public string timestamp;
    public string question_id;
    public string kind;
    public string plan_id;
    public string rating;
    public float latency_ms;
    public float waited_ms;  // question sent -> reply shown, real time
    public string model;
}

[Serializable]
public class CommanderDecisionLog
{
    public string timestamp;
    public string player_id;
    public string decision;
    public string plan_summary;
    public bool executed;
}

// ── Data contracts ────────────────────────────────────────────────────────

[Serializable]
public class ActionPlanData
{
    [NonSerialized] public string hostConversation;
    // Host only: what each MOVE_GROUP unit was doing when the plan was made (VisibilityService.Activity).
    [NonSerialized] public Dictionary<string, string> hostUnitJobs;
    // Host only: game time and adviser phase when the plan was stored (AiRequestRouter.StaleReason).
    [NonSerialized] public float hostMadeAt;
    [NonSerialized] public string hostPhase;
    public string summary;
    public float confidence;
    public int snapshotVersion;
    public int snapshot_version;
    public string plan_id;
    public List<ActionData> actions = new List<ActionData>();

    public void Normalize()
    {
        if (snapshotVersion == 0) snapshotVersion = snapshot_version;
        if (actions != null)
            foreach (var a in actions) a.Normalize();
    }
}

[Serializable]
public class ActionData
{
    public string actionType;
    public string action_type;  // For JSON snake_case compatibility
    public string description;  // Human-readable for UI
    public string reason;
    // Action-specific fields populated by parser:
    public string unitType;
    public string unit_type;
    public int count;
    public string buildingType;
    public string building_type;
    // JsonUtility can't mark a field absent; this sentinel keeps (0,0) a real tile.
    public static readonly Vector2Int NoTile = new Vector2Int(-1, -1);
    public Vector2Int targetTile = NoTile;
    public Vector2Int target_tile = NoTile;
    public List<string> unitIds;
    public List<string> unit_ids;
    public string targetZone;
    public string target_zone;
    public string technologyId;
    public string technology_id;
    public string operationType;
    public string operation_type;
    public int operationValue;
    public int operation_value;
    public string targetUnitId;
    public string target_unit_id;
    public string goal;         // GOAL only: an operations.json macro name (GoalMacros)

    public void Normalize()
    {
        if (string.IsNullOrEmpty(actionType)) actionType = action_type;
        if (string.IsNullOrEmpty(unitType)) unitType = unit_type;
        if (string.IsNullOrEmpty(buildingType)) buildingType = building_type;
        if (string.IsNullOrEmpty(targetZone)) targetZone = target_zone;
        if (targetTile == NoTile) targetTile = target_tile;
        if (unitIds == null || unitIds.Count == 0) unitIds = unit_ids;
        if (string.IsNullOrEmpty(technologyId)) technologyId = technology_id;
        if (string.IsNullOrEmpty(operationType)) operationType = operation_type;
        if (operationValue == 0 && operation_value != 0) operationValue = operation_value;
        if (string.IsNullOrEmpty(targetUnitId)) targetUnitId = target_unit_id;
        if (string.IsNullOrEmpty(description))
        {
            if (actionType == "TRAIN_UNIT") description = UiText.Format("plan.step.train", count, UiText.Translate(unitType));
            else if (actionType == "MOVE_GROUP") description = UiText.Format("plan.step.move", UiText.Translate(targetZone));
            else if (actionType == "BUILD") description = UiText.Format("plan.step.build", UiText.Translate(buildingType));
            else if (actionType == "RESEARCH") description = UiText.Format("plan.step.research", UiText.Translate(technologyId));
            else if (actionType == "CAST_OPERATION") description = UiText.Format("plan.step.cast", UiText.Translate(operationType), targetUnitId);
            else if (actionType == "GOAL") description = UiText.Format("plan.step.goal", goal);
        }
    }
}

[Serializable]
public class AgentGatewayResponse
{
    public string query;
    public string response;
    public ActionPlanData action_plan;
    public ActionPlanData actionPlan;
    public float confidence;
    public string status;
    public string error;
    public string validation_status; // valid | invalid | unchecked
    public string validation_reasons;
    public List<PlanCheckResult> validation_results = new List<PlanCheckResult>(); // per action, plan order
    public string kind;              // answer | plan | clarify | refuse
    public List<EvidenceItem> evidence = new List<EvidenceItem>();
    public List<string> assumptions = new List<string>();
    public List<string> tools_called = new List<string>();
    public string model;
    public float latency_ms;
    public string route;             // "fast": answered from the game data, no model call
}

[Serializable]
public class PlanCheckResult
{
    public string action_type;
    public bool valid;
    public string code;
    public string message;
}

[Serializable]
public class EvidenceItem
{
    public string tool;
    public string fact;
}
