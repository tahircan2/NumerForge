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

    [Header("Interactive Query (Adım 4.3)")]
    [SerializeField] private TMP_InputField queryInputField;
    [SerializeField] private Button askButton;
    [SerializeField] private TMP_Text queryStatusText;
    public string gatewayUrl = "http://127.0.0.1:8766/query";
    public const int MaxQueryChars = 500; // gateway MAX_QUERY_CHARS rejects longer queries

    // ── Runtime state ─────────────────────────────────────────────────────
    private ActionPlanData _pendingPlan;  // Section 64.1: single pending plan
    private string _currentPlayerId = "Player1";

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
        TMP_Text status = null)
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
        if (queryStatusText != null)
            queryStatusText.text = "Thinking... (Querying AI Commander)";

        SetText(summaryText, $"Query: \"{query}\"\nThinking...");

        if (panelRoot != null)
            panelRoot.SetActive(true);

        string jsonPayload = $"{{\"query\":\"{EscapeJson(query)}\",\"session_id\":\"{_currentPlayerId}\"}}";
        byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(jsonPayload);

        using (UnityEngine.Networking.UnityWebRequest req = new UnityEngine.Networking.UnityWebRequest(gatewayUrl, "POST"))
        {
            req.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 60; // agent spawns the MCP stdio server + up to 8 LLM steps; 10 s cut real plans off

            yield return req.SendWebRequest();

            if (req.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
            {
                try
                {
                    string jsonResponse = req.downloadHandler.text;
                    ProcessGatewayResponse(jsonResponse, query);
                    if (queryStatusText != null) queryStatusText.text = "Response received.";
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[AiCommanderPanel] Failed to parse gateway response: {ex.Message}. Falling back to rule engine.");
                    UseFallbackAdvisor(query);
                }
            }
            else
            {
                Debug.Log($"[AiCommanderPanel] AI Gateway not reachable ({req.error}). Using smart local advisor.");
                UseFallbackAdvisor(query);
            }
        }
    }

    private void ProcessGatewayResponse(string jsonResponse, string originalQuery)
    {
        var resp = JsonUtility.FromJson<AgentGatewayResponse>(jsonResponse);
        if (resp != null)
        {
            ActionPlanData plan = resp.action_plan ?? resp.actionPlan;
            if (plan != null && plan.actions != null && plan.actions.Count > 0)
            {
                plan.Normalize();

                if (!string.IsNullOrEmpty(resp.response))
                    plan.summary = resp.response;

                ShowPlan(plan, _currentPlayerId);
                return;
            }
            else if (!string.IsNullOrEmpty(resp.response))
            {
                SetText(summaryText, resp.response);
                SetText(confidenceText, $"Confidence: {resp.confidence:F2}");
                SetText(threatText, "Threat Level: Informational Advice");
                if (actionsContainer != null)
                {
                    foreach (Transform child in actionsContainer)
                        Destroy(child.gameObject);
                }
                return;
            }
        }
        UseFallbackAdvisor(originalQuery);
    }

    private void UseFallbackAdvisor(string query)
    {
        string q = query.ToLower();
        ActionPlanData plan = new ActionPlanData();
        plan.snapshotVersion = 1;

        if (q.Contains("cavalry") && (q.Contains("counter") || q.Contains("kill") || q.Contains("beat") || q.Contains("stop")))
        {
            plan.summary = "Train Spearmen to counter hostile Cavalry. Spearmen deal 1.5x counter damage against mounted units (Section 10).";
            plan.confidence = 0.92f;
            plan.actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "TRAIN_UNIT",
                    unitType = "Spearman",
                    count = 2,
                    description = "Train 2 Spearmen (60F, 20G each) — Anti-Cavalry bonus"
                }
            };
        }
        else if (q.Contains("defend") || q.Contains("gate") || q.Contains("north") || q.Contains("attack"))
        {
            plan.summary = "Deploy defensive units in Box Formation at North Gate to hold the choke point.";
            plan.confidence = 0.88f;
            plan.actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "MOVE_GROUP",
                    targetZone = "NorthGate",
                    description = "Move group to North Gate in defensive formation"
                }
            };
        }
        else if (q.Contains("worker") || q.Contains("economy") || q.Contains("wood") || q.Contains("food"))
        {
            plan.summary = "Train 1 Worker to accelerate resource collection and economy growth.";
            plan.confidence = 0.90f;
            plan.actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "TRAIN_UNIT",
                    unitType = "Worker",
                    count = 1,
                    description = "Train 1 Worker (50 Food, 1 Pop)"
                }
            };
        }
        else if (q.Contains("archer") || q.Contains("range"))
        {
            plan.summary = "Train 2 Archers for ranged support against infantry.";
            plan.confidence = 0.85f;
            plan.actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "TRAIN_UNIT",
                    unitType = "Archer",
                    count = 2,
                    description = "Train 2 Archers (40F, 40G each)"
                }
            };
        }
        else
        {
            plan.summary = $"Strategic advice for \"{query}\": Maintain continuous unit production and scout contested zones.";
            plan.confidence = 0.80f;
            plan.actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "TRAIN_UNIT",
                    unitType = "Spearman",
                    count = 1,
                    description = "Train 1 Spearman to reinforce defense"
                }
            };
        }

        plan.Normalize();

        ShowPlan(plan, _currentPlayerId);
        if (queryStatusText != null)
            queryStatusText.text = "Plan proposed! Click [✔ APPROVE] below to execute in-game.";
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
    public void ShowPlan(ActionPlanData plan, string playerId)
    {
        // Gateway plans arrive stamped; locally built ones (fallback advisor, cheat menu) get their id here.
        if (string.IsNullOrEmpty(plan.plan_id)) plan.plan_id = Guid.NewGuid().ToString("N");
        _pendingPlan = plan;   // Overwrites previous (Section 64.1)
        _currentPlayerId = playerId;
        PopulateUI(plan);
        if (panelRoot != null)
            panelRoot.SetActive(true);
    }

    public void HidePanel()
    {
        if (panelRoot != null)
            panelRoot.SetActive(false);
        _pendingPlan = null;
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

    private void PopulateUI(ActionPlanData plan)
    {
        if (plan == null) return;

        SetText(summaryText, plan.summary);

        // Section 64.3: confidence is model self-assessment, not legality
        SetText(confidenceText, $"Confidence: {plan.confidence:F2}");

        // Threat text calculation based on tactical posture
        bool hasCombat = plan.actions != null && plan.actions.Exists(a => a.actionType == "CAST_OPERATION" || a.actionType == "MOVE_GROUP");
        string threatLevel = hasCombat ? "HIGH (Combat / Operations active)" : "LOW (Economic Expansion / Research)";
        SetText(threatText, $"Threat Level: {threatLevel}");

        SetText(evidenceText, $"Snapshot v{plan.snapshotVersion} | Actions: {plan.actions?.Count ?? 0}");

        // Populate action items
        if (actionsContainer != null)
        {
            foreach (Transform child in actionsContainer)
                Destroy(child.gameObject);

            if (plan.actions != null)
            {
                int row = 0;
                foreach (var action in plan.actions)
                {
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
                    string fullDesc = $"<b>{action.actionType}</b>: {action.description}\n<color=#E8C77A>{costStr}</color>";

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
        if (_pendingPlan == null) return;
        var reasons = new System.Text.StringBuilder($"Why (confidence {_pendingPlan.confidence:F2}):");
        foreach (var a in _pendingPlan.actions)
            if (!string.IsNullOrEmpty(a.reason)) reasons.Append($"\n• {a.actionType}: {a.reason}");
        SetText(evidenceText, reasons.ToString());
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
                    for (int i = 0; i < movers.Count; i++)
                    {
                        movers[i].formationMoveSpeed = groupSpeed;
                        Vector3 offset = SelectionManager.GetFormationOffset(i, movers.Count, formation, moveDir);
                        ok &= net.ExecuteHostMoveValidation(team, movers[i].unitId, SelectionManager.AdjustTargetForObstacles(targetPos + offset, region));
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
}
