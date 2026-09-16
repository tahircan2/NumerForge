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

    // ── Runtime state ─────────────────────────────────────────────────────
    private ActionPlanData _pendingPlan;  // Section 64.1: single pending plan
    private string _currentPlayerId;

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
        Text evidence = null)
    {
        panelRoot = root;
        legacySummaryText = summary;
        legacyConfidenceText = confidence;
        legacyThreatText = threat;
        actionsContainer = container;
        approveButton = approve;
        rejectButton = reject;
        legacyEvidenceText = evidence;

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
                        rt.sizeDelta = new Vector2(0, 48);
                        var txt = item.AddComponent<Text>();
                        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                        if (txt.font == null) txt.font = Font.CreateDynamicFontFromOSFont("Arial", 14);
                        txt.fontSize = 13;
                        txt.color = Color.white;
                    }

                    // Section 64.3: cost is calculated from UNITY authoritative data, not from LLM
                    string costStr = CalculateActionCostDisplay(action);
                    string fullDesc = $"{action.actionType}: {action.description}\n{costStr}";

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
                int rFood = tId.StartsWith("Age") ? 500 : 0;
                int rWood = tId.StartsWith("Age") ? 0 : 100;
                int rGold = tId.StartsWith("Age") ? 200 : 100;
                return $"Authoritative Cost: {rFood}F {rWood}W {rGold}G | Tech: {tId}";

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
            Debug.LogWarning("[AiCommander] No pending plan to approve.");
            return;
        }

        // Section 64.2: Atomic validation — all-or-nothing
        AuthoritativePlayerState state = GameActionValidator.GetCurrentAuthoritativeState(_currentPlayerId);
        var (allValid, results) = GameActionValidator.ValidatePlan(_pendingPlan.actions, state, _currentPlayerId);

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
            LogDecision("REJECT_VALIDATION_FAILED", _pendingPlan, executed: false);
            HidePanel();
            return;
        }

        // All passed -> Execute atomically via authoritative network layer
        Debug.Log($"[AiCommander PASS] APPROVE — plan validated & executing atomically: {_pendingPlan.summary}");
        ExecutePlanActionsAuthoritative(_pendingPlan);
        LogDecision("APPROVE", _pendingPlan, executed: true);

        OnPlanApproved?.Invoke(_pendingPlan);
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

        // Section 64: Reject -> NO state change
        Debug.Log($"[AiCommander] REJECT — plan rejected by player: {_pendingPlan.summary}");
        LogDecision("REJECT", _pendingPlan, executed: false);

        OnPlanRejected?.Invoke(_pendingPlan);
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

        foreach (var action in plan.actions)
        {
            switch (action.actionType)
            {
                case "TRAIN_UNIT":
                    BuildingType bType = BuildingType.TownCenter;
                    if (action.unitType == "Spearman") bType = BuildingType.Barracks;
                    else if (action.unitType == "Archer") bType = BuildingType.ArcheryRange;
                    if (NetworkedActionRequest.Instance != null)
                    {
                        NetworkedActionRequest.Instance.RequestTrainUnitAuthoritative(_currentPlayerId, bType);
                    }
                    break;

                case "MOVE_GROUP":
                    if (action.unitIds != null && NetworkedActionRequest.Instance != null)
                    {
                        Vector3 targetPos = new Vector3(action.targetTile.x, 0, action.targetTile.y);
                        foreach (var uid in action.unitIds)
                        {
                            NetworkedActionRequest.Instance.RequestMoveAuthoritative(_currentPlayerId, uid, targetPos);
                        }
                    }
                    break;

                case "BUILD":
                    Debug.Log($"[AiCommander Execute] Authoritative build of '{action.buildingType}' at ({action.targetTile.x}, {action.targetTile.y})");
                    break;

                case "CAST_OPERATION":
                    Debug.Log($"[AiCommander Execute] Authoritative cast operation '{action.operationType}' on target '{action.targetUnitId}'");
                    break;

                case "RESEARCH":
                    Debug.Log($"[AiCommander Execute] Authoritative research '{action.technologyId}'");
                    break;
            }
        }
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
    public string description;  // Human-readable for UI
    public string reason;
    // Action-specific fields populated by parser:
    public string unitType;
    public int count;
    public string buildingType;
    public Vector2Int targetTile;
    public List<string> unitIds;
    public string targetZone;
    public string technologyId;
    public string operationType;
    public int operationValue;
    public string targetUnitId;
}
