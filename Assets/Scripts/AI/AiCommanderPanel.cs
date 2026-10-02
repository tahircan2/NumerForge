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
///   AI Gateway → ActionPlan JSON → Schema Validation → THIS PANEL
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

    [Header("Interactive Query (Adım 4.3)")]
    [SerializeField] private TMP_InputField queryInputField;
    [SerializeField] private Button askButton;
    [SerializeField] private TMP_Text queryStatusText;
    [SerializeField] private Button retryButton;
    public string gatewayUrl = "http://127.0.0.1:8766/query";
    public const int MaxQueryChars = 500; // gateway MAX_QUERY_CHARS rejects longer queries

    // ── Runtime state ─────────────────────────────────────────────────────
    private ActionPlanData _pendingPlan;  // Section 64.1: single pending plan
    private ActionPlanData _shownPlan;    // last plan on screen, approvable or not (Why / Fix read it)
    private AgentGatewayResponse _lastReply;
    private string _currentPlayerId = "Player1";
    private string _lastQuery;
    // A new panel per match scene, so the gateway's conversation memory starts fresh each match.
    private readonly string _conversationId = Guid.NewGuid().ToString("N");

    public ActionPlanData PendingPlan => _pendingPlan;
    public string CurrentPlayerId => _currentPlayerId;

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
        Button fix = null)
    {
        panelRoot = root;
        if (panelRoot != null && panelRoot.GetComponent<PanelTween>() == null) panelRoot.AddComponent<PanelTween>();
        summaryText = summary;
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
            queryInputField.characterLimit = MaxQueryChars;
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
        queryInputField.text = "";
        AskCommander(query);
    }

    public void OnRetryClicked()
    {
        if (!string.IsNullOrEmpty(_lastQuery)) AskCommander(_lastQuery);
    }

    public void AskCommander(string query)
    {
        if (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam))
            _currentPlayerId = SelectionManager.Instance.playerTeam;
        else if (string.IsNullOrEmpty(_currentPlayerId))
            _currentPlayerId = "Player1";

        StartCoroutine(SendQueryCoroutine(query));
    }

    private System.Collections.IEnumerator SendQueryCoroutine(string query)
    {
        _lastQuery = query;
        if (retryButton != null) retryButton.gameObject.SetActive(false);
        AddChat($"<b>Sen:</b> {Plain(query)}", UiTheme.GoldText);
        SetText(summaryText, "Düşünüyor…");

        if (panelRoot != null)
            panelRoot.SetActive(true);

        string jsonPayload = $"{{\"query\":\"{EscapeJson(query)}\",\"session_id\":\"{_currentPlayerId}\",\"conversation_id\":\"{_conversationId}\"}}";
        byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(jsonPayload);

        using (UnityEngine.Networking.UnityWebRequest req = new UnityEngine.Networking.UnityWebRequest(gatewayUrl, "POST"))
        {
            req.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 60; // situation brief + up to 8 LLM steps + validator retries

            float sentAt = Time.realtimeSinceStartup;
            var op = req.SendWebRequest();
            while (!op.isDone)
            {
                SetState($"Düşünüyor… {Time.realtimeSinceStartup - sentAt:0} sn");
                yield return null;
            }

            string error;
            switch (req.result)
            {
                case UnityEngine.Networking.UnityWebRequest.Result.Success:
                    error = ProcessGatewayResponse(req.downloadHandler.text) ? null : "The AI reply could not be read.";
                    break;
                case UnityEngine.Networking.UnityWebRequest.Result.ProtocolError:
                    string message = GatewayErrorMessage(req.downloadHandler.text);
                    error = $"AI server error ({req.responseCode}): {(string.IsNullOrEmpty(message) ? req.error : message)}";
                    break;
                case UnityEngine.Networking.UnityWebRequest.Result.ConnectionError:
                    error = Time.realtimeSinceStartup - sentAt >= req.timeout - 1f
                        ? $"The AI did not answer within {req.timeout} s."
                        : $"AI server unreachable ({req.error}). Is the agent server running?";
                    break;
                default:
                    error = $"The AI reply could not be read ({req.error}).";
                    break;
            }

            if (error != null) ShowError(error);
        }
    }

    // False when the body is not JSON or carries neither a plan nor an answer.
    private bool ProcessGatewayResponse(string jsonResponse)
    {
        AgentGatewayResponse resp;
        try { resp = JsonUtility.FromJson<AgentGatewayResponse>(jsonResponse); }
        catch (Exception) { return false; }
        if (resp == null) return false;

        string reply = StripCodeBlocks(resp.response);
        ActionPlanData plan = resp.action_plan ?? resp.actionPlan;
        bool hasPlan = plan != null && plan.actions != null && plan.actions.Count > 0;
        if (!hasPlan && string.IsNullOrEmpty(reply)) return false;
        _lastReply = resp;

        AddChat($"<b>AI:</b> {Plain(reply)}", resp.kind == "refuse" ? new Color(1f, 0.6f, 0.55f) : UiTheme.Ivory);
        if (hasPlan)
        {
            plan.Normalize();
            if (!string.IsNullOrEmpty(reply))
                plan.summary = reply;
            ShowPlan(plan, _currentPlayerId, resp);
        }
        else
        {
            ShowMessage(reply, "", retry: false);
        }
        SetText(evidenceText, EvidenceLine(resp));
        SetState(hasPlan ? (resp.validation_status == "invalid" ? "Plan (Unity reddetti)" : "Plan") : KindLabel(resp.kind));
        return true;
    }

    private static string KindLabel(string kind) =>
        kind == "clarify" ? "Soru: ayrıntı gerekli" : kind == "refuse" ? "Reddedildi" : "Cevap";

    // Tools the reply relies on, the facts it cites, model and latency (plan §5 evidence line).
    private static string EvidenceLine(AgentGatewayResponse r)
    {
        var sb = new System.Text.StringBuilder("Kanıt: ");
        if (r.evidence != null && r.evidence.Count > 0)
            foreach (var e in r.evidence) sb.Append($"{e.tool}: {Plain(e.fact)} · ");
        else if (r.tools_called != null && r.tools_called.Count > 0)
            sb.Append(string.Join(", ", r.tools_called)).Append(" · ");
        else
            sb.Append("araç kullanılmadı · ");
        if (r.assumptions != null && r.assumptions.Count > 0)
            sb.Append($"Varsayım: {Plain(string.Join("; ", r.assumptions))} · ");
        sb.Append($"{r.model} · {r.latency_ms / 1000f:0.0} sn");
        return sb.ToString();
    }

    // Model and player text is shown as text, never as TMP rich-text markup.
    private static string Plain(string text) =>
        string.IsNullOrEmpty(text) ? "" : text.Replace("<", "‹").Replace(">", "›");

    private void SetState(string state) => SetText(queryStatusText, state);

    private void AddChat(string richText, Color color)
    {
        if (chatContent == null) return;
        var line = UiTheme.Text(chatContent.gameObject, "ChatLine", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
            UiTheme.SizeSmall, color, richText);
        line.enableAutoSizing = false;
        line.overflowMode = TextOverflowModes.Overflow;
        line.textWrappingMode = TextWrappingModes.Normal;
        while (chatContent.childCount > MaxChatLines)
        {
            var oldest = chatContent.GetChild(0);
            oldest.SetParent(null);
            Destroy(oldest.gameObject);
        }
        if (chatScroll != null && isActiveAndEnabled) StartCoroutine(ScrollChatToEnd());
    }

    private System.Collections.IEnumerator ScrollChatToEnd()
    {
        yield return null; // after the layout pass sized the new line
        if (chatScroll != null) chatScroll.verticalNormalizedPosition = 0f;
    }

    // The model often repeats its ActionPlan as a fenced JSON block; an unclosed fence runs to the end.
    private static string StripCodeBlocks(string text) =>
        string.IsNullOrEmpty(text) ? text : System.Text.RegularExpressions.Regex.Replace(text, "```[\\s\\S]*?(```|$)", "").Trim();

    private static string GatewayErrorMessage(string body)
    {
        if (string.IsNullOrEmpty(body)) return null;
        try { return JsonUtility.FromJson<AgentGatewayResponse>(body)?.error; }
        catch (Exception) { return null; }
    }

    private void ShowError(string reason)
    {
        Debug.LogWarning($"[AiCommanderPanel] AI query failed: {reason}");
        AddChat($"<b>Hata:</b> {Plain(reason)}", new Color(1f, 0.55f, 0.5f));
        ShowMessage(reason, "", retry: !string.IsNullOrEmpty(_lastQuery));
        SetState("Hata");
    }

    // Answers without a plan and failures leave nothing to approve, so an older pending plan is dropped with its cards.
    private void ShowMessage(string text, string threat, bool retry)
    {
        _pendingPlan = null;
        _shownPlan = null;
        SetText(summaryText, text);
        SetText(confidenceText, "");
        SetText(threatText, threat);
        SetText(evidenceText, "");
        ClearActions();
        if (approveButton != null) approveButton.interactable = false;
        if (retryButton != null) retryButton.gameObject.SetActive(retry);
        if (panelRoot != null) panelRoot.SetActive(true);
    }

    private void ClearActions()
    {
        if (actionsContainer == null) return;
        foreach (Transform child in actionsContainer)
            Destroy(child.gameObject);
    }

    private string EscapeJson(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
    }

    // ── Public API ────────────────────────────────────────────────────────

    /// <summary>
    /// Show a new ActionPlan for approval.
    /// Section 64.1: overwrites any previous pending plan.
    /// </summary>
    public void ShowPlan(ActionPlanData plan, string playerId) => ShowPlan(plan, playerId, null);

    // `verdict`: the gateway reply carrying the host validator's per-action results (null for local plans).
    private void ShowPlan(ActionPlanData plan, string playerId, AgentGatewayResponse verdict)
    {
        // Gateway plans arrive stamped; locally built ones (cheat menu) get their id here.
        if (string.IsNullOrEmpty(plan.plan_id)) plan.plan_id = Guid.NewGuid().ToString("N");
        bool rejected = verdict != null && verdict.validation_status == "invalid";
        _shownPlan = plan;
        _pendingPlan = rejected ? null : plan;   // Overwrites previous (Section 64.1); a rejected plan is never approvable
        _currentPlayerId = playerId;
        PopulateUI(plan, verdict);
        if (approveButton != null) approveButton.interactable = !rejected;
        if (retryButton != null) retryButton.gameObject.SetActive(false);
        if (panelRoot != null)
            panelRoot.SetActive(true);
    }

    public void HidePanel()
    {
        if (panelRoot != null)
            panelRoot.SetActive(false);
        _pendingPlan = null;
        _shownPlan = null;
    }

    public void TogglePanel()
    {
        if (panelRoot != null)
        {
            panelRoot.SetActive(!panelRoot.activeSelf);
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

        SetText(summaryText, plan.summary);

        // Section 64.3 / D-AI-6: the model's confidence is a small label; applicability (host validator) is the measure.
        SetText(confidenceText, $"Model tahmini {plan.confidence:F2}");
        var checks = verdict != null && (verdict.validation_status == "valid" || verdict.validation_status == "invalid")
            ? verdict.validation_results : null;
        int total = plan.actions?.Count ?? 0;
        int ok = checks == null ? 0 : checks.FindAll(c => c.valid).Count;
        SetText(threatText, checks == null ? "Uygulanabilirlik: kontrol edilmedi" : $"Uygulanabilirlik {ok}/{total}");

        SetText(evidenceText, $"Snapshot v{plan.snapshotVersion} | Actions: {total}");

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
                    string costStr = CalculateActionCostDisplay(action);
                    string mark = check == null ? "" : check.valid ? "<color=#7CD67C>[OK]</color> " : "<color=#FF7A6E>[X]</color> ";
                    string fullDesc = $"{mark}<b>{action.actionType}</b>: {Plain(action.description)}\n<color=#E8C77A>{costStr}</color>";
                    if (check != null && !check.valid)
                        fullDesc += $"\n<color=#FF9A8E>{Plain(check.code)}: {Plain(check.message)}</color>";

                    var tmpLabel = item.GetComponentInChildren<TMP_Text>();
                    if (tmpLabel != null) tmpLabel.text = fullDesc;
                    var fade = item.AddComponent<PanelTween>();
                    fade.Play(row++ * 0.06f);
                }
            }
        }
    }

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
        if (action == null || string.IsNullOrEmpty(action.actionType))
            return "(cost: none)";

        switch (action.actionType)
        {
            case "TRAIN_UNIT":
                if (Enum.TryParse(action.unitType, out UnitType ut))
                {
                    var uDef = GameData.GetUnit(ut);
                    int cnt = Math.Max(1, action.count);
                    return $"Authoritative Cost: {uDef.cost.food * cnt}F {uDef.cost.wood * cnt}W {uDef.cost.gold * cnt}G | Pop: {uDef.populationCost * cnt} | Building: {uDef.trainedAt}";
                }
                return "Cost: Unknown unit definition";

            case "BUILD":
                if (Enum.TryParse(action.buildingType, out BuildingType bt))
                {
                    var bDef = GameData.GetBuilding(bt);
                    return $"Authoritative Cost: {GameData.FormatCost(bDef.cost)} | Req Age: {bDef.minAge}";
                }
                return "Cost: Unknown building definition";

            case "MOVE_GROUP":
                int unitCount = action.unitIds != null ? action.unitIds.Count : 0;
                return $"Tactical Action: Move {unitCount} units to {action.targetTile} | Cost: 0";

            case "RESEARCH":
                string tId = action.technologyId ?? "Tech";
                var tDef = GameData.FindTechnology(tId);
                if (tDef != null)
                {
                    return $"Authoritative Cost: {GameData.FormatCost(tDef.cost)} | Age: {tDef.age} | Tech: {tDef.name}";
                }
                return $"Authoritative Cost: Unknown | Tech: {tId}";

            case "CAST_OPERATION":
                var opDef = GameData.GetOperation(action.operationType);
                return opDef != null
                    ? $"Authoritative Cost: {opDef.essenceCost} Essence | Op: {action.operationType}({action.operationValue})"
                    : $"Cost: Unknown operation '{action.operationType}'";

            default:
                return "(Cost: Free or Non-authoritative)";
        }
    }

    // ── Button handlers ───────────────────────────────────────────────────

    public void OnApproveClicked()
    {
        Debug.Log("[AiCommander] APPROVE button clicked by player!");
        if (_pendingPlan == null)
        {
            Debug.LogWarning("[AiCommander] No pending plan to approve (Duplicate / Already processed).");
            return;
        }

        ActionPlanData planToExecute = _pendingPlan;
        _pendingPlan = null; // Clear immediately to block duplicate approvals!

        // A client's plan is validated and executed by the host only; the host answers with FusionCommands.Rpc_Result.
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            bool sent = FusionSession.Instance != null && FusionSession.Instance.SendPlan(JsonUtility.ToJson(planToExecute));
            LogDecision(sent ? "APPROVE_SENT_TO_HOST" : "REJECT_NO_HOST", planToExecute, executed: false);
            if (sent) OnPlanApproved?.Invoke(planToExecute);
            HidePanel();
            return;
        }

        bool executed = ExecutePlanOnHost(planToExecute, _currentPlayerId, out string failReason);
        HudOverlay.Toast(executed ? "Plan approved" : $"Plan rejected: {failReason}");
        LogDecision(executed ? "APPROVE" : "REJECT_VALIDATION_FAILED", planToExecute, executed);
        if (executed) OnPlanApproved?.Invoke(planToExecute);
        HidePanel();
    }

    // Host/offline only. `team` comes from the session or the sending connection, never from the plan.
    // Section 64.2: validate every action against current host state, then execute all or nothing.
    public static bool ExecutePlanOnHost(ActionPlanData plan, string team, out string reason)
    {
        reason = "invalid plan";
        if (plan == null) return false;
        var (allValid, results) = GameActionValidator.ValidatePlan(plan.actions, null, team);
        if (!allValid)
        {
            string failures = "";
            foreach (var r in results)
                if (!r.IsValid) failures += $"[{r.RejectionCode}: {r.Message}] ";
            Debug.LogWarning($"[AiCommander FAIL] {team} plan '{plan.plan_id}' rejected atomically: {failures}");
            reason = failures;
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
        int failed = ExecutePlanActionsAuthoritative(plan, team);
        if (failed > 0)
        {
            reason = $"{failed} action(s) failed after validation; plan partially executed";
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

        // Section 64: Reject -> NO state change
        Debug.Log($"[AiCommander] REJECT — plan rejected by player: {planToReject.summary}");
        LogDecision("REJECT", planToReject, executed: false);

        HudOverlay.Toast("Plan rejected");
        OnPlanRejected?.Invoke(planToReject);
        HidePanel();
    }

    public void OnAskWhyClicked()
    {
        if (_shownPlan == null) return;
        var reasons = new System.Text.StringBuilder("<b>Neden:</b>");
        foreach (var a in _shownPlan.actions)
            if (!string.IsNullOrEmpty(a.reason)) reasons.Append($"\n• {a.actionType}: {Plain(a.reason)}");
        if (_lastReply != null && _lastReply.validation_status == "invalid")
            reasons.Append($"\n<color=#FF9A8E>Unity: {Plain(_lastReply.validation_reasons)}</color>");
        AddChat(reasons.ToString(), UiTheme.Muted);
    }

    // Opens a follow-up in the same conversation; the gateway's memory knows which plan is meant.
    public void OnFixClicked()
    {
        if (queryInputField == null) return;
        queryInputField.text = "Planı şöyle değiştir: ";
        queryInputField.ActivateInputField();
        queryInputField.caretPosition = queryInputField.text.Length;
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
    // Returns how many actions failed; validation simulates the whole plan, so any failure is a validator gap.
    private static int ExecutePlanActionsAuthoritative(ActionPlanData plan, string team)
    {
        if (plan?.actions == null) return 0;
        var net = NetworkedActionRequest.Instance;
        if (net == null)
        {
            Debug.LogError($"[AiCommander Execute FAIL] {team} plan '{plan.plan_id}': no NetworkedActionRequest on host.");
            return plan.actions.Count;
        }
        // A remote player's plan must not ping or flash its targets on the host's screen.
        bool local = SelectionManager.Instance == null || SelectionManager.Instance.playerTeam == team;
        WorldClickFeedback feedback = local ? WorldClickFeedback.Instance : null;
        var planBuilders = new HashSet<WorkerUnit>();
        int failed = 0;

        foreach (var action in plan.actions)
        {
            bool ok = false;
            switch (action.actionType)
            {
                case "TRAIN_UNIT":
                    Enum.TryParse(action.unitType, out UnitType unitType);
                    Enum.TryParse(GameData.GetUnit(unitType).trainedAt, out BuildingType bType);
                    int trainCount = Mathf.Max(1, action.count);
                    ok = true;
                    for (int i = 0; i < trainCount; i++)
                        ok &= net.ExecuteHostTrainValidation(team, bType);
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
                        if (u != null && u.teamId == team && action.unitIds.Contains(u.unitId)) movers.Add(u);
                    if (movers.Count == 0) break;

                    FormationType formation = local && SelectionManager.Instance != null ? SelectionManager.Instance.currentFormation : FormationType.Line;
                    Vector3 avgPos = Vector3.zero;
                    float groupSpeed = float.MaxValue;
                    foreach (var u in movers)
                    {
                        avgPos += u.transform.position;
                        groupSpeed = Mathf.Min(groupSpeed, u.moveSpeed);
                    }
                    avgPos /= movers.Count;
                    Vector3 moveDir = targetPos - avgPos;
                    moveDir.y = 0;
                    moveDir = moveDir.sqrMagnitude > 0.001f ? moveDir.normalized : Vector3.forward;

                    int region = SelectionManager.WalkableRegionAt(targetPos);
                    ok = true;
                    foreach (var (u, slot) in SelectionManager.PlanFormation(movers, formation, targetPos, moveDir))
                    {
                        u.formationMoveSpeed = groupSpeed;
                        ok &= net.ExecuteHostMoveValidation(team, u.unitId, SelectionManager.AdjustTargetForObstacles(slot, region));
                    }
                    if (feedback != null) feedback.PlayMovePing(targetPos);
                    Debug.Log($"[AiCommander Execute] MOVE_GROUP: {movers.Count} units to {targetPos} in {formation} formation.");
                    break;
                }

                case "BUILD":
                {
                    Enum.TryParse(action.buildingType, out BuildingType buildType);
                    Vector3 buildPos = TileToWorld(action.targetTile);

                    WorkerUnit assignedWorker = null;
                    float shortestDist = float.MaxValue;
                    foreach (var w in FindObjectsByType<WorkerUnit>())
                    {
                        // A second build order would cancel this plan's earlier site; the validator reserved one worker per BUILD.
                        if (w == null || w.teamId != team || w.IsDead || planBuilders.Contains(w)) continue;
                        float d = Vector3.Distance(w.transform.position, buildPos);
                        if (w.state == UnitState.Idle && !w.isConstructing && d < shortestDist)
                        {
                            assignedWorker = w;
                            shortestDist = d;
                        }
                        else if (assignedWorker == null)
                        {
                            assignedWorker = w;
                        }
                    }

                    ok = assignedWorker != null && net.ExecuteHostBuildValidation(team, assignedWorker.unitId, buildType, buildPos);
                    if (ok) planBuilders.Add(assignedWorker);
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

            if (!ok)
            {
                failed++;
                Debug.LogError($"[AiCommander Execute FAIL] {team} plan '{plan.plan_id}': {action.actionType} failed after validation " +
                               $"({action.unitType}{action.buildingType}{action.technologyId}{action.operationType} {action.targetUnitId}).");
            }
        }
        return failed;
    }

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
            if (actionType == "TRAIN_UNIT") description = $"Train {count} {unitType}";
            else if (actionType == "MOVE_GROUP") description = $"Move group to {targetZone}";
            else if (actionType == "BUILD") description = $"Build {buildingType}";
            else if (actionType == "RESEARCH") description = $"Research {technologyId}";
            else if (actionType == "CAST_OPERATION") description = $"Cast {operationType} on {targetUnitId}";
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
