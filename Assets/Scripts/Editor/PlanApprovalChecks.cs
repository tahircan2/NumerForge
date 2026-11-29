using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Boundary checks need no world, key, gateway or gameplay mutations.
public static class PlanApprovalChecks
{
    [MenuItem("Tools/CSE377/Checks/Plan Approval Boundary")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run outside Play Mode.");
        var go = new GameObject("PlanApprovalChecks");
        var router = go.AddComponent<AiRequestRouter>();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var remember = typeof(AiRequestRouter).GetMethod("RememberGatewayPlan", flags);
        var take = typeof(AiRequestRouter).GetMethod("TakePlan", flags);
        var plans = (Dictionary<string, ActionPlanData>)typeof(AiRequestRouter).GetField("plans", flags).GetValue(router);
        var instance = typeof(AiRequestRouter).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        var previous = instance.GetValue(null);
        instance.SetValue(null, router);
        string a = Guid.NewGuid().ToString("N"), b = Guid.NewGuid().ToString("N");
        string Body(string id, string status = "valid") => JsonUtility.ToJson(new AgentGatewayResponse
        {
            kind = "plan",
            validation_status = status,
            action_plan = new ActionPlanData { plan_id = id, actions = new List<ActionData>
            { new ActionData { action_type = "MOVE_GROUP", unit_ids = new List<string> { "own-unit" }, target_zone = "CentralCenter", reason = "Move" } } }
        });
        bool Take(string team, string id, out ActionPlanData plan)
        {
            object[] args = { team, id, null };
            bool ok = (bool)take.Invoke(router, args);
            plan = (ActionPlanData)args[2];
            return ok;
        }
        try
        {
            Check(!AiRequestRouter.TryReadDecision(null, out _), "Null payload.");
            Check(!AiRequestRouter.TryReadDecision(Encoding.UTF8.GetBytes("{broken"), out _), "Malformed JSON.");
            Check(!AiRequestRouter.TryReadDecision(new byte[AiRequestRouter.MaxDecisionBytes + 1], out _), "Oversized payload.");
            Check(!AiRequestRouter.TryReadDecision(Encoding.UTF8.GetBytes("{\"actions\":[null]}"), out _), "Raw plan cannot approve.");
            Check(!AiRequestRouter.TryReadDecision(Encoding.UTF8.GetBytes("{\"plan_id\":\"forged\",\"approve\":true}"), out _), "Invalid ID.");
            Check(AiRequestRouter.TryReadDecision(Encoding.UTF8.GetBytes(JsonUtility.ToJson(new AiRequestRouter.PlanDecision { plan_id = a, approve = true })), out var decision)
                && decision.plan_id == a && decision.approve, "Approve round trip.");
            Check(AiRequestRouter.TryReadDecision(Encoding.UTF8.GetBytes(JsonUtility.ToJson(new AiRequestRouter.PlanDecision { plan_id = a, approve = false })), out decision)
                && !decision.approve, "Reject round trip.");

            // Owner rule 2026-11-10: a unit that took up other work after the plan makes the approval fail.
            Check(!AiRequestRouter.Reassigned("IDLE", "IDLE") && !AiRequestRouter.Reassigned("GATHERING_WOOD", "CARRYING_WOOD")
                && !AiRequestRouter.Reassigned("MOVING", "IDLE") && !AiRequestRouter.Reassigned("IDLE", "ATTACKING")
                && !AiRequestRouter.Reassigned("MOVING", "HOLDING"), "Same job, a freed unit or self-defence is not a new order.");
            Check(AiRequestRouter.Reassigned("IDLE", "GATHERING_GOLD") && AiRequestRouter.Reassigned("GATHERING_WOOD", "CARRYING_GOLD")
                && AiRequestRouter.Reassigned("IDLE", "MOVING") && AiRequestRouter.Reassigned("GATHERING_FOOD", "BUILDING"),
                "New work since the plan is a new order.");
            // AI-PANEL-B: nothing to act on shows no plan block and no decision buttons; the chat takes the room.
            Check(AiCommanderPanel.Layout(false, false, false) == (false, false, AiCommanderPanel.ChatBottomAlone), "Empty panel: chat only.");
            Check(AiCommanderPanel.Layout(false, false, true) == (false, false, AiCommanderPanel.ChatBottomWithRetry), "Error: chat and Retry.");
            Check(AiCommanderPanel.Layout(true, true, false) == (true, true, AiCommanderPanel.ChatBottomWithPlan), "Approvable plan: everything.");
            Check(AiCommanderPanel.Layout(true, false, false) == (true, false, AiCommanderPanel.ChatBottomWithPlan), "Rejected plan: no Approve / Reject.");
            Check(AiCommanderPanel.Layout(false, true, false) == (false, false, AiCommanderPanel.ChatBottomAlone), "No plan on screen: never a decision button.");
            Check(UiText.Format("ai.plan.reassigned").Length > 0 && UiText.Format("ai.plan.age", 5, 90).Contains("5/90"), "Catalog has the plan texts.");

            remember.Invoke(router, new object[] { "Player1", Body(a), a });
            Check(plans["Player1"].hostUnitJobs != null && plans["Player1"].hostUnitJobs.Count == 0, "No such unit: nothing recorded, nothing blocks.");
            Check(!Take("Player2", a, out _) && plans.Count == 1, "Cross-team consume must fail without dropping owner plan.");
            Check(!Take("Player1", b, out _) && plans.Count == 1, "Unknown ID must not replace canonical plan.");
            Check(Take("Player1", a, out var canonical) && canonical.actions[0].actionType == "MOVE_GROUP", "Host canonical plan must normalize.");
            Check(!Take("Player1", a, out _), "Replay must fail.");

            remember.Invoke(router, new object[] { "Player1", Body(a), a });
            remember.Invoke(router, new object[] { "Player2", Body(a), a });
            remember.Invoke(router, new object[] { "Player1", Body(b), a });
            Check(!Take("Player1", a, out _) && Take("Player1", b, out _) && Take("Player2", a, out _), "Replacement and team isolation.");
            remember.Invoke(router, new object[] { "Player1", Body(a), a });
            remember.Invoke(router, new object[] { "Player1", Body(b, "invalid"), a });
            Check(plans["Player1"].plan_id == a && !Take("Player1", b, out _), "Invalid candidate preserves older proposal.");
            remember.Invoke(router, new object[] { "Player1", Body(a, "unchecked"), a });
            Check(plans["Player1"].plan_id == a, "Unchecked reply cannot replace older proposal.");
            remember.Invoke(router, new object[] { "Player1", "{broken", a });
            Check(plans["Player1"].plan_id == a, "Malformed reply preserves the canonical plan.");
            remember.Invoke(router, new object[] { "Player1", "{\"response\":\"Explanation\",\"kind\":\"answer\"}", a });
            Check(plans["Player1"].plan_id == a, "Explanation preserves the canonical plan.");
            remember.Invoke(router, new object[] { "Player1", Body(b).Replace("\"kind\":\"plan\"", "\"kind\":\"answer\""), a });
            Check(plans["Player1"].plan_id == a, "An answer carrying stray actions cannot replace the proposal.");
            var pending = (HashSet<string>)typeof(AiRequestRouter).GetField("pending", flags).GetValue(router);
            pending.Add("Player1");
            AiRequestRouter.Reply refusal = null;
            typeof(AiRequestRouter).GetMethod("Handle", flags).Invoke(router, new object[]
            {
                "Player1", new AiRequestRouter.Query { req_id = "busy", query = "Another question" },
                new Action<AiRequestRouter.Reply>(r => refusal = r), null, null
            });
            Check(refusal != null && !string.IsNullOrEmpty(refusal.error) && plans["Player1"].plan_id == a,
                "Refused concurrent question preserves the old plan.");
            Check(!AiRequestRouter.DecidePlan("Player1", a, true, out _, out _) && plans["Player1"].plan_id == a,
                "Approval while a question is pending must not consume the plan.");
            pending.Clear();
            var current = (Dictionary<string, string>)typeof(AiRequestRouter).GetField("currentRequests", flags).GetValue(router);
            var cancelled = (HashSet<string>)typeof(AiRequestRouter).GetField("cancelledRequests", flags).GetValue(router);
            current["Player1"] = a;
            typeof(AiRequestRouter).GetMethod("CancelHost", flags).Invoke(router, new object[] { "Player2", a });
            Check(!cancelled.Contains(a), "Other player cannot cancel this request.");
            typeof(AiRequestRouter).GetMethod("CancelHost", flags).Invoke(router, new object[] { "Player1", a });
            Check(cancelled.Contains(a) && plans["Player1"].plan_id == a, "Cancellation preserves the prior proposal.");
            current.Clear();
            cancelled.Clear();
            var completed = (Dictionary<string, (string id, string ticket, ActionPlanData previous, ActionPlanData suggested)>)
                typeof(AiRequestRouter).GetField("completedRequests", flags).GetValue(router);
            var previousPlan = plans["Player1"];
            var latePlan = JsonUtility.FromJson<AgentGatewayResponse>(Body(b)).action_plan;
            plans["Player1"] = latePlan;
            completed["Player1"] = (b, "ticket", previousPlan, latePlan);
            object[] restoreArgs = { "Player1", b, null };
            Check((bool)typeof(AiRequestRouter).GetMethod("RestoreCompletedProposal", flags).Invoke(router, restoreArgs)
                && plans["Player1"] == previousPlan && (string)restoreArgs[2] == "ticket", "Cancel while reply is in transit restores the old proposal.");
            Check(!(bool)typeof(AiRequestRouter).GetMethod("RestoreCompletedProposal", flags).Invoke(router, restoreArgs),
                "Late cancellation cannot restore a proposal twice.");
            Check(Take("Player1", a, out _), "Old proposal remains consumable after the question.");
            remember.Invoke(router, new object[] { "Player1", Body(a), a });
            Check(AiRequestRouter.DecidePlan("Player1", a, false, out _, out _) && plans.Count == 0, "Explicit reject consumes without executing.");
            Check(!AiRequestRouter.DecidePlan("Player1", a, true, out _, out _), "Rejected plan cannot be approved later.");
            var decisions = VisibilityService.FilterFor("Player1").planDecisions;
            Check(decisions.Count == 1 && decisions[0].planId == a && decisions[0].conversation == a
                && decisions[0].status == "declined" && VisibilityService.FilterFor("Player2").planDecisions.Count == 0,
                "Consumed rejection is recorded once for its owning team and conversation.");

            remember.Invoke(router, new object[] { "Player1", Body(a), a });
            AiRequestRouter.ForgetTeam("Player1");
            Check(plans.Count == 0 && !Take("Player1", a, out _), "Disconnect clears pending plan.");
            CheckPeerSelectionAndHint(router);
            remember.Invoke(router, new object[] { "Player1", Body(a), a });
            // Edit Mode does not invoke runtime-only MonoBehaviour lifecycle callbacks automatically.
            typeof(AiRequestRouter).GetMethod("OnDestroy", flags).Invoke(router, null);
            Check(plans.Count == 0, "Cleanup clears pending plans.");
            CheckPanelReplies(Body(a), Body(b, "invalid"), Body(b));
            Debug.Log("[PlanApprovalChecks] PASS: bounded decisions, canonical storage, isolation, replacement, consume/replay, rejection, disconnect, cleanup, invalid/unchecked replies.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            instance.SetValue(null, previous);
        }
    }

    private static void CheckPanelReplies(string first, string invalid, string replacement)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var go = new GameObject("PlanPanelChecks");
        var panel = go.AddComponent<AiCommanderPanel>();
        var inputObject = new GameObject("Draft", typeof(RectTransform), typeof(TMPro.TMP_InputField));
        inputObject.transform.SetParent(go.transform);
        var input = inputObject.GetComponent<TMPro.TMP_InputField>();
        typeof(AiCommanderPanel).GetField("queryInputField", flags).SetValue(panel, input);
        var buttonObject = new GameObject("Approve", typeof(RectTransform), typeof(UnityEngine.UI.Button));
        buttonObject.transform.SetParent(go.transform);
        var approve = buttonObject.GetComponent<UnityEngine.UI.Button>();
        typeof(AiCommanderPanel).GetField("approveButton", flags).SetValue(panel, approve);
        var process = typeof(AiCommanderPanel).GetMethod("ProcessGatewayResponse", flags);
        void Reply(string body) => Check((bool)process.Invoke(panel, new object[] { body, "fixture", 0f }), "Panel reply is readable.");
        try
        {
            Reply(first);
            var old = panel.PendingPlan;
            Reply("{\"response\":\"Explanation\",\"kind\":\"answer\"}");
            Check(panel.PendingPlan == old, "Panel explanation preserves approval card.");
            var answer = JsonUtility.FromJson<AgentGatewayResponse>(replacement);
            answer.kind = "answer";
            answer.response = "Explanation";
            Reply(JsonUtility.ToJson(answer));
            Check(panel.PendingPlan == old, "Answer payload cannot replace approval card.");
            Reply(invalid);
            Check(panel.PendingPlan == old, "Panel invalid candidate preserves approval card.");
            typeof(AiCommanderPanel).GetMethod("ShowMessage", flags).Invoke(panel, new object[] { "Network failure", "", true });
            Check(panel.PendingPlan == old, "Panel error preserves approval card.");
            typeof(AiCommanderPanel).GetMethod("SetQueryBusy", flags).Invoke(panel, new object[] { true });
            input.text = "Keep this newer draft";
            panel.OnAskClicked();
            panel.AskCommander("Ignored concurrent question");
            panel.OnApproveClicked();
            Check(panel.PendingPlan == old && typeof(AiCommanderPanel).GetField("_lastQuery", flags).GetValue(panel) == null,
                "Busy panel cannot start another request or consume approval.");
            Check(input.text == "Keep this newer draft" && !approve.interactable, "Busy Enter preserves draft and disables approval.");
            typeof(AiCommanderPanel).GetMethod("SetQueryBusy", flags).Invoke(panel, new object[] { false });
            Check(approve.interactable, "Existing plan becomes approvable again after the question.");
            Reply(replacement);
            Check(panel.PendingPlan != null && panel.PendingPlan.plan_id != old.plan_id, "Valid replacement changes approval card.");
            var root = new GameObject("HiddenPanel");
            root.transform.SetParent(go.transform);
            typeof(AiCommanderPanel).GetField("panelRoot", flags).SetValue(panel, root);
            var proposal = panel.PendingPlan;
            panel.HidePanel();
            Check(!root.activeSelf && panel.PendingPlan == proposal, "Hiding does not reject the plan.");
            Reply(first);
            Check(!root.activeSelf, "A late reply must not reopen a hidden panel.");
            typeof(AiCommanderPanel).GetMethod("SetQueryBusy", flags).Invoke(panel, new object[] { true });
            panel.CancelQuery();
            Check(panel.PendingPlan != null && input.text == "Keep this newer draft", "Cancel does not erase plan or draft.");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    // A client's selected ids reach its brief only when they are its own live units; its hint comes back by req_id.
    private static void CheckPeerSelectionAndHint(AiRequestRouter router)
    {
        var made = new List<GameObject>();
        Unit Make(string id, string team)
        {
            var g = new GameObject(id);
            made.Add(g);
            var u = g.AddComponent<Unit>();
            u.unitId = id; u.teamId = team; u.currentHealth = 1;
            return u;
        }
        try
        {
            var units = new[] { Make("p2-own", "Player2"), Make("p1-enemy", "Player1") };
            var kept = AiRequestRouter.OwnedSelection("Player2", new[] { "p2-own", "p1-enemy", "ghost", "p2-own" }, units);
            Check(kept.Count == 1 && kept[0] == "p2-own", "Client selection keeps only its own live unit ids.");
            Check(AiRequestRouter.OwnedSelection("Player2", null, units).Count == 0, "No client selection, empty brief selection.");

            string id = Guid.NewGuid().ToString("N"), got = null;
            router.WaitHint(id, json => got = json);
            AiRequestRouter.OnHostMessage(true, JsonUtility.ToJson(new AiRequestRouter.Reply { req_id = id, body = "{\"laya\":\"Rush\",\"reason\":\"\"}" }));
            Check(got == "{\"laya\":\"Rush\",\"reason\":\"\"}", "Client hint path returns the host's hint.");
            var parsed = JsonUtility.FromJson<AiRequestRouter.Query>(JsonUtility.ToJson(new AiRequestRouter.Query { req_id = id, query = "q", hint = true, selected = new[] { "p2-own" } }));
            Check(parsed.hint && parsed.selected.Length == 1, "Hint flag and selection survive the AiQuery JSON.");

            bool called = false;
            var fetch = AiCommanderPanel.FetchHint("Player2", "q", json => called = json == null);
            while (fetch.MoveNext()) { }
            Check(called, "Host without a ready gateway still answers the hint (null).");
        }
        finally { foreach (var g in made) UnityEngine.Object.DestroyImmediate(g); }
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
