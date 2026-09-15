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
    // ── UI References (wire in Inspector) ────────────────────────────────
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

    // ── Runtime state ─────────────────────────────────────────────────────
    private ActionPlanData _pendingPlan;  // Section 64.1: single pending plan
    private string _currentPlayerId;

    // ── Events ────────────────────────────────────────────────────────────
    public event Action<ActionPlanData> OnPlanApproved;
    public event Action<ActionPlanData> OnPlanRejected;

    // ── Unity lifecycle ───────────────────────────────────────────────────
    private void Awake()
    {
        approveButton.onClick.AddListener(OnApproveClicked);
        rejectButton.onClick.AddListener(OnRejectClicked);
        if (askWhyButton != null)
            askWhyButton.onClick.AddListener(OnAskWhyClicked);

        HidePanel();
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
        panelRoot.SetActive(true);
    }

    public void HidePanel()
    {
        panelRoot?.SetActive(false);
        _pendingPlan = null;
    }

    // ── UI population ─────────────────────────────────────────────────────

    private void PopulateUI(ActionPlanData plan)
    {
        summaryText.text = plan.summary;

        // Section 64.3: confidence is model self-assessment, not legality
        confidenceText.text = $"Confidence: {plan.confidence:F2}";

        // Clear old action items
        foreach (Transform child in actionsContainer)
            Destroy(child.gameObject);

        // Populate action items
        foreach (var action in plan.actions)
        {
            var item = Instantiate(actionItemPrefab, actionsContainer);
            var label = item.GetComponentInChildren<TMP_Text>();
            if (label != null)
            {
                // Section 64.3: cost is calculated from UNITY data, not from LLM
                string costStr = CalculateActionCostDisplay(action);
                label.text = $"{action.actionType}: {action.description}\n{costStr}";
            }
        }
    }

    /// <summary>
    /// Calculate display cost from authoritative Unity data (Section 8.1–8.2 tables).
    /// NEVER use cost from LLM output.
    /// </summary>
    private string CalculateActionCostDisplay(ActionData action)
    {
        // TODO Phase 5: Read from GameDataManager (ScriptableObject) using Sections 8.1-8.2
        // Example:
        //   if (action.actionType == "TRAIN_UNIT")
        //       var unitDef = GameDataManager.GetUnit(action.unitType);
        //       return $"Cost: {unitDef.cost.food}F {unitDef.cost.gold}G";
        return "(cost: see game data)";
    }

    // ── Button handlers ───────────────────────────────────────────────────

    private void OnApproveClicked()
    {
        if (_pendingPlan == null) return;

        // Section 64.2: Atomic validation — all-or-nothing
        // Section 64: Current-State Validation after approval
        // TODO Phase 5: Call GameActionValidator.ValidatePlan(_pendingPlan.actions, currentState, _currentPlayerId)
        // If all valid → route to Photon authority for execution

        Debug.Log($"[AiCommander] APPROVE — plan: {_pendingPlan.summary}");
        LogDecision("APPROVE", _pendingPlan, executed: true);

        OnPlanApproved?.Invoke(_pendingPlan);
        HidePanel();
    }

    private void OnRejectClicked()
    {
        if (_pendingPlan == null) return;

        // Section 64: Reject → NO state change
        Debug.Log($"[AiCommander] REJECT — plan: {_pendingPlan.summary}");
        LogDecision("REJECT", _pendingPlan, executed: false);

        OnPlanRejected?.Invoke(_pendingPlan);
        HidePanel();
    }

    private void OnAskWhyClicked()
    {
        // Optional: ask agent for reasoning without executing
        Debug.Log("[AiCommander] ASK WHY clicked — optional feature");
    }

    // ── Logging ───────────────────────────────────────────────────────────

    private void LogDecision(string decision, ActionPlanData plan, bool executed)
    {
        var log = new CommanderDecisionLog
        {
            timestamp = DateTime.UtcNow.ToString("o"),
            player_id = _currentPlayerId,
            decision = decision,
            plan_summary = plan.summary,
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
