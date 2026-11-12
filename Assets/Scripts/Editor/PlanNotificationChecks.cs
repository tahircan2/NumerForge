using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class PlanNotificationChecks
{
    [MenuItem("NumerForge/Checks/Plan preview and notification history")]
    public static string Run()
    {
        if(Application.isPlaying)throw new InvalidOperationException("Use Edit Mode.");
        var history=new NotificationHistory();
        history.Add("Attack",NotificationGroup.General,Vector3.zero,0);
        history.Add("Attack",NotificationGroup.General,Vector3.zero,2);
        Check(history.Entries.Count==1 && history.Entries[0].count==2,"Repeats merge.");
        history.Add("Attack",NotificationGroup.General,Vector3.right*20,3);
        history.Add("Task",NotificationGroup.Task,null,4);
        history.Add("Result",NotificationGroup.Result,null,5);
        Check(history.Unread()==4 && history.Unread(NotificationGroup.Task)==1,"Groups have independent unread counts.");
        history.MarkRead(NotificationGroup.General);
        Check(history.Unread()==2,"Viewing one group leaves the others unread.");
        history.Prune(303);
        Check(history.Entries.Count==2 && history.Entries.All(e=>e.group!=NotificationGroup.General),"Only old read general notices expire.");
        history.MarkRead(NotificationGroup.Task);history.Prune(9999);
        Check(history.Entries.Count==2,"Seal history survives time-based cleanup.");
        history.ClearRead();Check(history.Entries.Count==1,"Clear read preserves unread result.");
        history.Remove(history.Entries[0].id);Check(history.Entries.Count==0,"Individual dismiss.");
        for(int i=0;i<NotificationHistory.Capacity+20;i++)history.Add("Event"+i,NotificationGroup.General,null,i*10);
        Check(history.Entries.Count==NotificationHistory.Capacity,"History is bounded.");
        history.Clear();Check(history.Unread()==0,"Clear history resets unread.");

        var root=new GameObject("PlanProjectionCheck");root.SetActive(false);
        try
        {
            Unit Make(string name,UnitType type,string team)
            {var go=new GameObject(name);go.transform.SetParent(root.transform);var u=go.AddComponent<Unit>();u.unitId=name;u.unitType=type;u.teamId=team;u.currentHealth=100;return u;}
            var caster=Make("Caster",UnitType.NumericAdept,"Player1");
            var own=Make("Own",UnitType.Spearman,"Player1");own.unitValue=3;
            var enemy=Make("Hidden",UnitType.Spearman,"Player2");enemy.unitValue=9;
            var projection=new AiPlanPreview.Projection();
            var add=GameData.GetOperation("ADD");
            string first=projection.Describe("Player1",add,caster,own,1,null);
            Check(first.Contains(UiText.Format("plan.effect.value",3,4)),"Known immediate effect uses the shared math.");
            string next=projection.Describe("Player1",GameData.GetOperation("MULTIPLY"),caster,own,2,null);
            Check(next==UiText.Format("plan.effect.conditional"),"An earlier temporary gain makes the next result conditional.");
            projection.Reset();own.unitValue=9;
            Check(projection.Describe("Player1",add,caster,own,3,null).Contains(UiText.Format("plan.effect.value",9,10)),"Shared clamp respected.");
            projection.Reset();projection.Note(new ActionData{actionType="MOVE_GROUP"});
            Check(projection.Describe("Player1",add,caster,own,1,null)==UiText.Format("plan.effect.conditional"),"Movement does not promise a future value.");
            projection.Reset();
            string hidden=projection.Describe("Player1",GameData.GetOperation("DIVIDE"),caster,enemy,2,null);
            enemy.unitValue=1;
            Check(hidden==projection.Describe("Player1",GameData.GetOperation("DIVIDE"),caster,enemy,2,null),"Different hidden values produce identical output.");
            Check(projection.Describe("Player1",GameData.GetOperation("DIVIDE"),caster,own,0,null)==UiText.Format("plan.effect.conditional"),"Invalid divisor never reaches arithmetic.");
            Check(own.unitValue==9 && enemy.unitValue==1,"Projection never mutates units.");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
        return "PASS history grouping/merge/read/expiry/dismiss/cap; known/clamped/temporary/movement/hidden/invalid-divisor projection without mutation";
    }
    private static void Check(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}

    public static string RunLive()
    {
        if(!Application.isPlaying || !EditorUtility.audioMasterMute || Environment.GetEnvironmentVariable("AI_BUDGET_USD")!="0")throw new InvalidOperationException("Use muted zero-budget Play.");
        var panel=AiCommanderPanel.Instance;Check(panel!=null && panel.PendingPlan==null,"Use a fresh verification match.");
        string team=SelectionManager.Instance.playerTeam;
        var worker=FogOfWarManager.RegisteredUnits.First(u=>u!=null && u.teamId==team);
        var adept=Unit.Create(UnitType.NumericAdept,team,worker.transform.position+Vector3.right*2);
        var target=Unit.Create(UnitType.Spearman,team,worker.transform.position+Vector3.right*3);
        if(string.IsNullOrEmpty(adept.unitId))adept.unitId=Guid.NewGuid().ToString();
        if(string.IsNullOrEmpty(target.unitId))target.unitId=Guid.NewGuid().ToString();
        FogOfWarManager.RegisterUnit(adept);FogOfWarManager.RegisterUnit(target);
        var grid=GridManager.Instance;
        var tile=CoordinateUtility.WorldToGrid(worker.transform.position,grid.gridSizeX,grid.gridSizeY,grid.nodeRadius*2);
        tile.x=Mathf.Clamp(tile.x+5,0,grid.gridSizeX-1);
        var plan=new ActionPlanData{plan_id="preview-verification",summary="Plan preview verification",actions=new System.Collections.Generic.List<ActionData>{
            new(){actionType="BUILD",buildingType="House",targetTile=tile,description="House"},
            new(){actionType="MOVE_GROUP",unitIds=new(){target.unitId},targetTile=tile,description="Move"},
            new(){actionType="CAST_OPERATION",operationType="ADD",operationValue=1,targetUnitId=target.unitId,description="ADD"},
            new(){actionType="TRAIN_UNIT",unitType="Archer",count=1,targetTile=tile,description="Archer"},
            new(){actionType="RESEARCH",technologyId="AgeII",description="Age II"},
            new(){actionType="TRAIN_UNIT",unitType="Worker",count=1,description="Worker"},
            new(){actionType="CAST_OPERATION",operationType="MEASURE",targetUnitId="hidden-or-absent",description="Measure"},
            new(){actionType="CAST_OPERATION",operationType="ADD",operationValue=1,targetUnitId=target.unitId,description="ADD again"}
        }};
        var economy=PlayerEconomy.Instance.GetEconomy(team);string before=JsonUtility.ToJson(economy);int value=target.unitValue,revision=target.OrderRevision;
        panel.ShowPlan(plan,team);
        var preview=panel.GetComponentInChildren<AiPlanPreview>(true);
        try
        {
            foreach(int i in new[]{0,1,2,3}){preview.Select(plan,plan.actions[i]);Check(preview.Visible,"Positioned action draws: "+i);}
            preview.Select(plan,plan.actions[4]);Check(!preview.Visible,"Research has no invented position.");
            preview.Select(plan,plan.actions[5]);Check(!preview.Visible,"Untargeted training has no invented producer.");
            preview.Select(plan,plan.actions[6]);Check(!preview.Visible,"Hidden/absent target has no marker.");
            Check(preview.GetComponentsInChildren<Collider>().Length==0,"No preview collider.");
            preview.Select(plan,plan.actions[0]);panel.HidePanel();Check(!preview.Visible && panel.PendingPlan==plan,"Closing hides geometry but retains pending plan.");
            panel.TogglePanel();preview.Refresh();Check(preview.Visible,"Reopening restores the same selected pending plan.");
            Check(JsonUtility.ToJson(economy)==before && target.unitValue==value && target.OrderRevision==revision,"Preview preserves economy, Might and orders.");
            var center=HudOverlay.Instance.Notifications;
            center.History.Clear();
            HudOverlay.Toast("Building finished",NotificationGroup.General,worker.transform.position);
            var proof=ObeliskProofManager.Instance;
            bool active=proof.Active;int oldTarget=proof.Target,p1=proof.ProofsP1,p2=proof.ProofsP2;float remaining=proof.Remaining;
            try
            {
                proof.ApplyHost(true,GameData.Constants.obeliskProof.targetMin,30,p1,p2);
                proof.ApplyHost(false,GameData.Constants.obeliskProof.targetMin,0,p1,p2);
                Check(center.History.Unread(NotificationGroup.Task)==1 && center.History.Unread(NotificationGroup.Result)==1,"Host mirror routes task/results separately.");
                center.SetOpen(true);center.RefreshView();Check(!panel.IsOpen && !preview.Visible,"Notification drawer closes chat without clearing the plan.");
                var root=(RectTransform)center.transform;
                Canvas.ForceUpdateCanvases();
                var bellMesh=root.Find("NotificationBell").GetComponent<CanvasRenderer>().GetMesh();
                Check(bellMesh!=null && bellMesh.vertexCount>0,"Bell produces renderable geometry.");
                root.Find("NotificationCenter/Tab2").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();center.RefreshView();
                Check(center.History.Unread(NotificationGroup.General)==0,"General tab marks its own group read.");
                Check(center.History.Unread(NotificationGroup.Result)==1,"Unvisited result stays unread.");
                Check(root.Find("NotificationCenter/History/Viewport/Content").GetComponentsInChildren<UnityEngine.UI.Button>().Any(b=>b.name=="Locate"),"Known local event has a Locate action.");
                Canvas.ForceUpdateCanvases();
                var locate=root.Find("NotificationCenter/History/Viewport/Content").GetComponentsInChildren<UnityEngine.UI.Button>().First(b=>b.name=="Locate");
                var locateLabel=locate.GetComponentInChildren<TMPro.TMP_Text>();locateLabel.ForceMeshUpdate();
                Check(!locateLabel.isTextTruncated,"Locate label fits its button.");
                var camera=Camera.main;camera.transform.position+=Vector3.right*3;
                locate.onClick.Invoke();Check(!NotificationCenter.IsOpen,"Locate closes drawer; smooth arrival is checked across frames.");
                center.SetOpen(true);center.RefreshView();
                root.Find("NotificationCenter/ClearRead").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();center.RefreshView();
                Check(center.History.Entries.Count==1,"Clear read preserves the unread result.");
                root.Find("NotificationCenter/ClearAll").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();center.RefreshView();
                Check(center.History.Entries.Count==0 && proof.ProofsP1==p1 && proof.ProofsP2==p2,"History cleanup does not change Seal scores.");
            }
            finally{proof.ApplyHost(active,oldTarget,remaining,p1,p2);center.SetOpen(false);center.History.Clear();}
            var replacement=new ActionPlanData{plan_id="replacement",summary="Replacement",actions=new(){new(){actionType="RESEARCH",technologyId="AgeII"}}};
            panel.ShowPlan(replacement,team);preview.Refresh();Check(!preview.Visible,"Replacement clears old geometry.");
            Check(panel.PendingPlan==replacement,"Replacement remains pending for approval.");
            panel.HidePanel();
            return "PASS eight-row/five-action preview, membership/visibility/no-position, hide/reopen/replace, no world mutation; task/result/general routing, unread, wired clear buttons, Locate, score preservation";
        }
        finally{UnityEngine.Object.DestroyImmediate(adept.gameObject);UnityEngine.Object.DestroyImmediate(target.gameObject);}
    }
}
