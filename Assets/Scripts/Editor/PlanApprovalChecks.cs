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

            remember.Invoke(router, new object[] { "Player1", Body(a) });
            Check(!Take("Player2", a, out _) && plans.Count == 1, "Cross-team consume must fail without dropping owner plan.");
            Check(!Take("Player1", b, out _) && plans.Count == 1, "Unknown ID must not replace canonical plan.");
            Check(Take("Player1", a, out var canonical) && canonical.actions[0].actionType == "MOVE_GROUP", "Host canonical plan must normalize.");
            Check(!Take("Player1", a, out _), "Replay must fail.");

            remember.Invoke(router, new object[] { "Player1", Body(a) });
            remember.Invoke(router, new object[] { "Player2", Body(a) });
            remember.Invoke(router, new object[] { "Player1", Body(b) });
            Check(!Take("Player1", a, out _) && Take("Player1", b, out _) && Take("Player2", a, out _), "Replacement and team isolation.");
            remember.Invoke(router, new object[] { "Player1", Body(a) });
            remember.Invoke(router, new object[] { "Player1", Body(b, "invalid") });
            Check(!Take("Player1", a, out _) && !Take("Player1", b, out _), "Invalid reply clears older proposal.");
            remember.Invoke(router, new object[] { "Player1", Body(a, "unchecked") });
            Check(plans.Count == 0, "Unchecked reply is not approvable.");
            remember.Invoke(router, new object[] { "Player1", "{broken" });
            Check(plans.Count == 0, "Malformed gateway reply fails closed.");
            remember.Invoke(router, new object[] { "Player1", Body(a) });
            Check(AiRequestRouter.DecidePlan("Player1", a, false, out _, out _) && plans.Count == 0, "Explicit reject consumes without executing.");
            Check(!AiRequestRouter.DecidePlan("Player1", a, true, out _, out _), "Rejected plan cannot be approved later.");
            remember.Invoke(router, new object[] { "Player1", Body(a) });
            AiRequestRouter.ForgetTeam("Player1");
            Check(plans.Count == 0 && !Take("Player1", a, out _), "Disconnect clears pending plan.");
            remember.Invoke(router, new object[] { "Player1", Body(a) });
            // Edit Mode does not invoke runtime-only MonoBehaviour lifecycle callbacks automatically.
            typeof(AiRequestRouter).GetMethod("OnDestroy", flags).Invoke(router, null);
            Check(plans.Count == 0, "Cleanup clears pending plans.");
            Debug.Log("[PlanApprovalChecks] PASS: bounded decisions, canonical storage, isolation, replacement, consume/replay, rejection, disconnect, cleanup, invalid/unchecked replies.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            instance.SetValue(null, previous);
        }
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
