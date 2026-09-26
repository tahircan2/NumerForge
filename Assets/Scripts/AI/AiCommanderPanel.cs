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
    [SerializeField] private Text legacySummaryText;
    [SerializeField] private Text legacyConfidenceText;
    [SerializeField] private Text legacyThreatText;

    [Header("Actions List")]
    [SerializeField] private Transform actionsContainer;
    [SerializeField] private GameObject actionItemPrefab;

    [Header("Buttons")]
    [SerializeField] private Button approveButton;
    [SerializeField] private Button rejectButton;
    [SerializeField] private Button askWhyButton;  // Optional (Section 65)

    [Header("Evidence")]
    [SerializeField] private TMP_Text evidenceText;
    [SerializeField] private Text legacyEvidenceText;

    [Header("Interactive Query (Adım 4.3)")]
    [SerializeField] private InputField queryInputField;
    [SerializeField] private Button askButton;
    [SerializeField] private Text queryStatusText;
    public string gatewayUrl = "http://127.0.0.1:8766/query";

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

        HidePanel();
    }

    /// <summary>
    /// Programmatic initialization for scenes where UI is built dynamically.
    /// </summary>
    public void Initialize(
        GameObject root,
        Text summary,
        Text confidence,
        Text threat,
        Transform container,
        Button approve,
        Button reject,
        Text evidence = null,
        InputField inputField = null,
        Button ask = null,
        Text status = null)
    {
        panelRoot = root;
        legacySummaryText = summary;
        legacyConfidenceText = confidence;
        legacyThreatText = threat;
        actionsContainer = container;
        approveButton = approve;
        rejectButton = reject;
        legacyEvidenceText = evidence;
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

        SetText(summaryText, legacySummaryText, $"Query: \"{query}\"\nThinking...");

        if (panelRoot != null)
            panelRoot.SetActive(true);

        string jsonPayload = $"{{\"query\":\"{EscapeJson(query)}\",\"session_id\":\"{_currentPlayerId}\"}}";
        byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(jsonPayload);

        using (UnityEngine.Networking.UnityWebRequest req = new UnityEngine.Networking.UnityWebRequest(gatewayUrl, "POST"))
        {
            req.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 10; // 10 seconds max for LLM response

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
                foreach (var a in plan.actions)
                    a.Normalize();

                if (!string.IsNullOrEmpty(resp.response))
                    plan.summary = resp.response;

                ShowPlan(plan, _currentPlayerId);
                return;
            }
            else if (!string.IsNullOrEmpty(resp.response))
            {
                SetText(summaryText, legacySummaryText, resp.response);
                SetText(confidenceText, legacyConfidenceText, $"Confidence: {resp.confidence:F2}");
                SetText(threatText, legacyThreatText, "Threat Level: Informational Advice");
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

        foreach (var a in plan.actions)
            a.Normalize();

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

        SetText(summaryText, legacySummaryText, plan.summary);

        // Section 64.3: confidence is model self-assessment, not legality
        SetText(confidenceText, legacyConfidenceText, $"Confidence: {plan.confidence:F2}");

        // Threat text calculation based on tactical posture
        bool hasCombat = plan.actions != null && plan.actions.Exists(a => a.actionType == "CAST_OPERATION" || a.actionType == "MOVE_GROUP");
        string threatLevel = hasCombat ? "HIGH (Combat / Operations active)" : "LOW (Economic Expansion / Research)";
        SetText(threatText, legacyThreatText, $"Threat Level: {threatLevel}");

        SetText(evidenceText, legacyEvidenceText, $"Snapshot v{plan.snapshotVersion} | Actions: {plan.actions?.Count ?? 0}");

        // Populate action items
        if (actionsContainer != null)
        {
            foreach (Transform child in actionsContainer)
                Destroy(child.gameObject);

            if (plan.actions != null)
            {
                foreach (var action in plan.actions)
                {
                    GameObject item;
                    if (actionItemPrefab != null)
                    {
                        item = Instantiate(actionItemPrefab, actionsContainer);
                    }
                    else
                    {
                        item = new GameObject("ActionItem");
                        item.transform.SetParent(actionsContainer, false);
                        var rt = item.AddComponent<RectTransform>();
                        rt.sizeDelta = new Vector2(0, 56);

                        var le = item.AddComponent<LayoutElement>();
                        le.minHeight = 52;
                        le.preferredHeight = 56;
                        le.flexibleWidth = 1f;

                        var itemBg = item.AddComponent<Image>();
                        itemBg.color = new Color(0.10f, 0.14f, 0.22f, 0.95f); // Sleek slate navy card

                        var itemOut = item.AddComponent<Outline>();
                        itemOut.effectColor = new Color(0.3f, 0.75f, 0.95f, 0.65f);
                        itemOut.effectDistance = new Vector2(1f, -1f);

                        GameObject textObj = new GameObject("ActionText");
                        textObj.transform.SetParent(item.transform, false);
                        var trt = textObj.AddComponent<RectTransform>();
                        trt.anchorMin = Vector2.zero;
                        trt.anchorMax = Vector2.one;
                        trt.offsetMin = new Vector2(8, 4);
                        trt.offsetMax = new Vector2(-8, -4);

                        var txt = textObj.AddComponent<Text>();
                        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                        if (txt.font == null) txt.font = Font.CreateDynamicFontFromOSFont("Arial", 12);
                        txt.fontSize = 12;
                        txt.fontStyle = FontStyle.Normal;
                        txt.color = new Color(0.95f, 0.95f, 1f);
                        txt.alignment = TextAnchor.MiddleLeft;
                        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                        txt.verticalOverflow = VerticalWrapMode.Truncate;
                        txt.resizeTextForBestFit = true;
                        txt.resizeTextMinSize = 10;
                        txt.resizeTextMaxSize = 12;
                        txt.lineSpacing = 1.15f;
                    }

                    // Section 64.3: cost is calculated from UNITY authoritative data, not from LLM
                    string costStr = CalculateActionCostDisplay(action);
                    string fullDesc = $"<b>{action.actionType}</b>: {action.description}\n<color=#80D0FF>{costStr}</color>";

                    var tmpLabel = item.GetComponentInChildren<TMP_Text>();
                    if (tmpLabel != null) tmpLabel.text = fullDesc;

                    var legacyLabel = item.GetComponentInChildren<Text>();
                    if (legacyLabel != null) legacyLabel.text = fullDesc;
                }
            }
        }
    }

    private void SetText(TMP_Text tmp, Text legacy, string text)
    {
        if (tmp != null) tmp.text = text;
        if (legacy != null) legacy.text = text;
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
                if (!string.IsNullOrEmpty(action.unitType) && GameActionValidator.UnitDefinitions.TryGetValue(action.unitType, out var uDef))
                {
                    int cnt = Math.Max(1, action.count);
                    return $"Authoritative Cost: {uDef.food * cnt}F {uDef.wood * cnt}W {uDef.gold * cnt}G | Pop: {uDef.pop * cnt} | Building: {uDef.building}";
                }
                return "Cost: Unknown unit definition";

            case "BUILD":
                if (!string.IsNullOrEmpty(action.buildingType) && GameActionValidator.BuildingDefinitions.TryGetValue(action.buildingType, out var bDef))
                {
                    return $"Authoritative Cost: {bDef.wood}W {bDef.gold}G | Req Age: {bDef.requiredAge}";
                }
                return "Cost: Unknown building definition";

            case "MOVE_GROUP":
                int unitCount = action.unitIds != null ? action.unitIds.Count : 0;
                return $"Tactical Action: Move {unitCount} units to {action.targetTile} | Cost: 0";

            case "RESEARCH":
                string tId = action.technologyId ?? "Tech";
                if (GameActionValidator.TechnologyDefinitions.TryGetValue(tId, out var tDef))
                {
                    return $"Authoritative Cost: {tDef.food}F {tDef.wood}W {tDef.gold}G | Req Age: {tDef.requiredAge} | Tech: {tId}";
                }
                return $"Authoritative Cost: Unknown | Tech: {tId}";

            case "CAST_OPERATION":
                int eCost = 20;
                if (!string.IsNullOrEmpty(action.operationType) && GameActionValidator.OperationEssenceCosts.TryGetValue(action.operationType, out int ec))
                    eCost = ec;
                return $"Authoritative Cost: {eCost} Essence | Op: {action.operationType}({action.operationValue})";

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

        // Section 64.2: Atomic validation — all-or-nothing
        AuthoritativePlayerState state = GameActionValidator.GetCurrentAuthoritativeState(_currentPlayerId);
        var (allValid, results) = GameActionValidator.ValidatePlan(planToExecute.actions, state, _currentPlayerId);

        if (!allValid)
        {
            string failures = "";
            foreach (var r in results)
            {
                if (!r.IsValid)
                {
                    failures += $"[{r.RejectionCode}: {r.Message}] ";
                    Debug.LogWarning($"[AiCommander] Plan Validation Failed: {r.RejectionCode} - {r.Message}");
                }
            }
            Debug.LogError($"[AiCommander FAIL] Plan rejected atomically! Details: {failures}");
            LogDecision("REJECT_VALIDATION_FAILED", planToExecute, executed: false);
            HidePanel();
            return;
        }

        // All passed -> Execute atomically via authoritative network layer
        Debug.Log($"[AiCommander PASS] APPROVE — plan validated & executing atomically: {planToExecute.summary}");
        ExecutePlanActionsAuthoritative(planToExecute);
        LogDecision("APPROVE", planToExecute, executed: true);

        OnPlanApproved?.Invoke(planToExecute);
        HidePanel();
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

        OnPlanRejected?.Invoke(planToReject);
        HidePanel();
    }

    public void OnAskWhyClicked()
    {
        if (_pendingPlan == null) return;
        Debug.Log($"[AiCommander] ASK WHY — Plan reasoning: {_pendingPlan.summary} (Confidence: {_pendingPlan.confidence:F2})");
    }

    private void ExecutePlanActionsAuthoritative(ActionPlanData plan)
    {
        if (plan?.actions == null) return;
        Unit[] allUnits = FindObjectsByType<Unit>();

        foreach (var action in plan.actions)
        {
            switch (action.actionType)
            {
                case "TRAIN_UNIT":
                    BuildingType bType = BuildingType.TownCenter;
                    if (action.unitType == "Spearman") bType = BuildingType.Barracks;
                    else if (action.unitType == "Archer") bType = BuildingType.ArcheryRange;
                    else if (action.unitType == "Cavalry") bType = BuildingType.Stable;
                    else if (action.unitType == "Siege") bType = BuildingType.SiegeWorkshop;
                    else if (action.unitType == "NumericAdept") bType = BuildingType.Observatory;
                    else if (action.unitType == "Worker") bType = BuildingType.TownCenter;

                    int trainCount = Mathf.Max(1, action.count);
                    for (int i = 0; i < trainCount; i++)
                    {
                        if (NetworkedActionRequest.Instance != null)
                        {
                            NetworkedActionRequest.Instance.RequestTrainUnitAuthoritative(_currentPlayerId, bType);
                        }
                    }
                    Debug.Log($"[AiCommander Execute] 🛡️ TRAIN_UNIT: {trainCount}x {action.unitType} queued at {bType}.");
                    break;

                case "MOVE_GROUP":
                    if (NetworkedActionRequest.Instance != null)
                    {
                        // Fallback: If unitIds is empty or null, gather player's military units
                        if (action.unitIds == null || action.unitIds.Count == 0)
                        {
                            action.unitIds = new List<string>();
                            foreach (var u in allUnits)
                            {
                                if (u != null && u.teamId == _currentPlayerId && !u.IsDead && !(u is WorkerUnit))
                                {
                                    action.unitIds.Add(u.unitId);
                                }
                            }
                        }

                        if (action.unitIds == null || action.unitIds.Count == 0)
                        {
                            Debug.LogWarning($"[AiCommander Execute FAIL] No available military units found for {_currentPlayerId} to move!");
                            break;
                        }

                        Vector3 targetPos = new Vector3(action.targetTile.x, 0, action.targetTile.y);
                        // Resolve zone to world coordinates if targetTile is not set or (0,0)
                        if (action.targetTile == Vector2Int.zero && !string.IsNullOrEmpty(action.targetZone))
                        {
                            string z = action.targetZone.ToLower();
                            if (z.Contains("north")) targetPos = new Vector3(0, 0, 10);
                            else if (z.Contains("south")) targetPos = new Vector3(0, 0, -10);
                            else if (z.Contains("west")) targetPos = new Vector3(-10, 0, 0);
                            else if (z.Contains("east")) targetPos = new Vector3(10, 0, 0);
                            else if (z.Contains("center") || z.Contains("contested")) targetPos = Vector3.zero;
                        }

                        int count = action.unitIds.Count;
                        FormationType formation = (SelectionManager.Instance != null)
                            ? SelectionManager.Instance.currentFormation
                            : FormationType.Line;

                        // Calculate average position of moving units and slowest moveSpeed to synchronize formation
                        Vector3 avgPos = Vector3.zero;
                        int validCount = 0;
                        float groupSpeed = float.MaxValue;
                        allUnits = FindObjectsByType<Unit>();
                        foreach (var uid in action.unitIds)
                        {
                            foreach (var u in allUnits)
                            {
                                if (u != null && (u.unitId == uid || u.name == uid))
                                {
                                    avgPos += u.transform.position;
                                    validCount++;
                                    if (u.moveSpeed < groupSpeed) groupSpeed = u.moveSpeed;
                                    break;
                                }
                            }
                        }
                        if (validCount > 0) avgPos /= validCount;
                        Vector3 moveDir = targetPos - avgPos;
                        moveDir.y = 0;
                        if (moveDir.sqrMagnitude > 0.001f) moveDir.Normalize();
                        else moveDir = Vector3.forward;

                        for (int i = 0; i < count; i++)
                        {
                            string uid = action.unitIds[i];
                            // Set synchronized formation speed
                            foreach (var u in allUnits)
                            {
                                if (u != null && (u.unitId == uid || u.name == uid))
                                {
                                    u.formationMoveSpeed = groupSpeed;
                                    break;
                                }
                            }

                            Vector3 offset = SelectionManager.GetFormationOffset(i, count, formation, moveDir);
                            Vector3 unitTarget = SelectionManager.AdjustTargetForObstacles(targetPos + offset);
                            NetworkedActionRequest.Instance.RequestMoveAuthoritative(_currentPlayerId, uid, unitTarget);
                        }

                        if (WorldClickFeedback.Instance != null)
                        {
                            WorldClickFeedback.Instance.PlayMovePing(targetPos);
                        }

                        Debug.Log($"[AiCommander Execute] 🚩 MOVE_GROUP: {action.unitIds.Count} units dispatched to {targetPos} in {formation} formation.");
                    }
                    break;

                case "BUILD":
                    if (!string.IsNullOrEmpty(action.buildingType) && Enum.TryParse<BuildingType>(action.buildingType, out var buildType))
                    {
                        Vector3 buildPos;
                        if (action.targetTile == Vector2Int.zero)
                        {
                            TownCenter tc = null;
                            foreach (var t in FindObjectsByType<TownCenter>())
                            {
                                if (t != null && t.teamId == _currentPlayerId) { tc = t; break; }
                            }
                            buildPos = tc != null ? tc.transform.position + new Vector3(4f, 0, 2f) : new Vector3(-4f, 0, -5f);
                        }
                        else
                        {
                            buildPos = new Vector3(action.targetTile.x, 0, action.targetTile.y);
                        }

                        WorkerUnit[] workers = FindObjectsByType<WorkerUnit>();
                        WorkerUnit assignedWorker = null;
                        float shortestDist = float.MaxValue;
                        foreach (var w in workers)
                        {
                            if (w != null && w.teamId == _currentPlayerId && !w.IsDead)
                            {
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
                        }

                        if (assignedWorker != null)
                        {
                            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                NetworkedActionRequest.Instance.RequestBuildAuthoritative(_currentPlayerId, assignedWorker.unitId, buildType, buildPos);
                                if (WorldClickFeedback.Instance != null)
                                {
                                    WorldClickFeedback.Instance.PlayObeliskPing(buildPos);
                                }
                                Debug.Log($"[AiCommander Execute] 🏗️ BUILD (Client -> Host): Dispatched Worker {assignedWorker.unitId} to construct {buildType} at {buildPos}.");
                            }
                            else
                            {
                                bool dispatched = assignedWorker.CommandBuildBuilding(buildType, buildPos);
                                if (dispatched)
                                {
                                    if (WorldClickFeedback.Instance != null)
                                    {
                                        WorldClickFeedback.Instance.PlayObeliskPing(buildPos);
                                    }
                                    Debug.Log($"[AiCommander Execute] 🏗️ BUILD: Dispatched Worker {assignedWorker.unitId} to construct {buildType} at {buildPos}.");
                                }
                                else
                                {
                                    Debug.LogWarning($"[AiCommander Execute FAIL] Could not dispatch worker to build {buildType} at {buildPos}.");
                                }
                            }
                        }
                        else
                        {
                            Debug.LogWarning($"[AiCommander Execute FAIL] No available Worker found for player {_currentPlayerId} to build {buildType}!");
                        }
                    }
                    break;

                case "CAST_OPERATION":
                    string op = action.operationType ?? "";
                    int essenceCost = 10;
                    if (GameActionValidator.OperationEssenceCosts.TryGetValue(op, out int ec))
                        essenceCost = ec;

                    Unit targetUnit = null;
                    allUnits = FindObjectsByType<Unit>();
                    foreach (var u in allUnits)
                    {
                        if (u != null && (u.unitId == action.targetUnitId || u.name == action.targetUnitId))
                        {
                            targetUnit = u;
                            break;
                        }
                    }

                    // Robust Fallback: If specific ID not found, resolve first valid target according to operation alignment
                    if (targetUnit == null && allUnits != null)
                    {
                        bool isOffensive = (op == "DERIVATIVE" || op == "SUBTRACT" || op == "DIVIDE" || op == "MEASURE");
                        foreach (var u in allUnits)
                        {
                            if (u != null && !u.IsDead && !(u is WorkerUnit))
                            {
                                bool isEnemy = (u.teamId != _currentPlayerId);
                                if ((isOffensive && isEnemy) || (!isOffensive && !isEnemy))
                                {
                                    targetUnit = u;
                                    break;
                                }
                            }
                        }
                    }

                    if (targetUnit != null && !targetUnit.IsDead)
                    {
                        if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                        {
                            NetworkedActionRequest.Instance.RequestOperationAuthoritative(_currentPlayerId, op, targetUnit.unitId, action.operationValue);
                            SpawnSpellEffect(targetUnit.transform.position, op);
                            if (WorldClickFeedback.Instance != null)
                            {
                                WorldClickFeedback.Instance.PlayObeliskPing(targetUnit.transform.position);
                            }
                            Debug.Log($"[AiCommander Execute] 🔮 CAST_OPERATION (Client -> Host): {op} on {targetUnit.unitType} ({targetUnit.unitId}).");
                        }
                        else if (PlayerEconomy.Instance != null && PlayerEconomy.Instance.DeductEssence(essenceCost, _currentPlayerId))
                        {
                            int prevVal = targetUnit.unitValue;
                            float prevMult = CombatSystem.GetValueMultiplier(prevVal);
                            int opVal = action.operationValue;

                            switch (op)
                            {
                                case "ADD":
                                    targetUnit.ModifyValue(opVal);
                                    break;
                                case "SUBTRACT":
                                    targetUnit.ModifyValue(-opVal);
                                    targetUnit.isValueRevealed = true;
                                    break;
                                case "MULTIPLY":
                                    targetUnit.SetValue(targetUnit.unitValue * opVal);
                                    break;
                                case "DIVIDE":
                                    targetUnit.SetValue(targetUnit.unitValue / Mathf.Max(1, opVal));
                                    targetUnit.isValueRevealed = true;
                                    break;
                                case "POWER":
                                    targetUnit.SetValue(targetUnit.unitValue * targetUnit.unitValue);
                                    break;
                                case "DERIVATIVE":
                                    targetUnit.SetValue(0);
                                    targetUnit.isValueRevealed = true;
                                    break;
                                case "MEASURE":
                                    targetUnit.isValueRevealed = true;
                                    break;
                            }

                            float newMult = CombatSystem.GetValueMultiplier(targetUnit.unitValue);

                            // Visual & Tactile Feedback
                            SpawnSpellEffect(targetUnit.transform.position, op);
                            if (WorldClickFeedback.Instance != null)
                            {
                                WorldClickFeedback.Instance.PlayObeliskPing(targetUnit.transform.position);
                            }

                            Debug.Log($"[AiCommander Execute] 🔮 CAST_OPERATION: {op} on {targetUnit.unitType} ({targetUnit.name}, {targetUnit.teamId}). Value changed from {prevVal} ({prevMult:F2}x Dmg) -> {targetUnit.unitValue} ({newMult:F2}x Dmg). Deducted {essenceCost} Essence.");
                        }
                        else
                        {
                            Debug.LogWarning($"[AiCommander Execute FAIL] Insufficient Number Essence for {op} (Requires {essenceCost})!");
                        }
                    }
                    else
                    {
                        Debug.LogWarning($"[AiCommander Execute FAIL] Target unit '{action.targetUnitId}' not found or already dead!");
                    }
                    break;

                case "RESEARCH":
                    string tech = action.technologyId ?? "";
                    if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance.RequestResearchAuthoritative(_currentPlayerId, tech);
                        if (WorldClickFeedback.Instance != null)
                        {
                            WorldClickFeedback.Instance.PlayObeliskPing(Vector3.zero);
                        }
                        Debug.Log($"[AiCommander Execute] 🔬 RESEARCH (Client -> Host): Tech '{tech}'.");
                    }
                    else
                    {
                        bool techSuccess = false;
                        if (PlayerEconomy.Instance != null)
                        {
                            if (tech == "Age_II" || tech == "tech_age_2" || tech == "Age2")
                                techSuccess = PlayerEconomy.Instance.UpgradeToAge2(_currentPlayerId);
                            else if (tech == "Age_III" || tech == "tech_age_3" || tech == "Age3")
                                techSuccess = PlayerEconomy.Instance.UpgradeToAge3(_currentPlayerId);
                            else if (tech == "tech_forging" || tech == "Forging")
                                techSuccess = PlayerEconomy.Instance.ResearchForging(_currentPlayerId);
                            else if (tech == "tech_scale_armor" || tech == "ScaleArmor")
                                techSuccess = PlayerEconomy.Instance.ResearchScaleArmor(_currentPlayerId);
                            else if (tech == "tech_ballistics" || tech == "Ballistics")
                                techSuccess = PlayerEconomy.Instance.ResearchBallistics(_currentPlayerId);
                            else if (tech == "tech_wheelbarrow" || tech == "Wheelbarrow")
                                techSuccess = PlayerEconomy.Instance.ResearchWheelbarrow(_currentPlayerId);

                            if (techSuccess)
                            {
                                if (WorldClickFeedback.Instance != null)
                                {
                                    WorldClickFeedback.Instance.PlayObeliskPing(Vector3.zero);
                                }
                                PlayerEconomy.Instance.NotifyResourcesChanged();
                            }
                        }
                        Debug.Log($"[AiCommander Execute] 🔬 RESEARCH: Tech '{tech}' result: {(techSuccess ? "SUCCESS" : "FAILED")}");
                    }
                    break;
            }
        }
    }

    private void SpawnSpellEffect(Vector3 pos, string op)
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
    public List<ActionData> actions = new List<ActionData>();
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
    public Vector2Int targetTile;
    public List<string> unitIds;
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
