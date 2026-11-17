using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class HudRevisionChecks
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}

    public static string RunLive()
    {
        Check(Application.isPlaying && EditorUtility.audioMasterMute && Environment.GetEnvironmentVariable("AI_BUDGET_USD")=="0","Use muted zero-budget verification match.");
        var selection=SelectionManager.Instance;string originalTeam=selection.playerTeam;
        var center=HudOverlay.Instance.Notifications;var overlay=HudOverlay.Instance;
        var selectedField=typeof(NotificationCenter).GetField("selected",Private);var oldGroup=selectedField.GetValue(center);
        var obelisk=FogOfWarManager.RegisteredObelisks.First();var fog=FogOfWarManager.Instance;
        var tile=GridManager.Instance.NodeFromWorldPoint(obelisk.transform.position);
        var lastEvent=typeof(HudOverlay).GetField("lastEventPos",Private);
        var oldEvent=lastEvent.GetValue(overlay);var camera=Camera.main;var originalCamera=camera.transform.position;
        bool hadMotion=PlayerPrefs.HasKey("set.reduceMotion");
        bool reducedMotion=GameSettings.ReducedMotion;GameSettings.ReducedMotion=true;
        int cases=0;
        try
        {
            foreach(string team in new[]{"Player1","Player2"})
            {
                selection.playerTeam=team;
                var grid=(FogState[,])typeof(FogOfWarManager).GetField(team=="Player1"?"player1Fog":"player2Fog",Private).GetValue(fog);
                var old=grid[tile.gridX,tile.gridY];
                try
                {
                    center.History.Clear();lastEvent.SetValue(overlay,null);grid[tile.gridX,tile.gridY]=FogState.Unexplored;
                    HudOverlay.Toast("Hidden landmark",NotificationGroup.General,obelisk.transform.position);
                    Check(center.History.Entries.Last().position==null && lastEvent.GetValue(overlay)==null,"Hidden landmark never enters history or Space target.");
                    Check(!HudOverlay.CanLocate(obelisk.transform.position) && !HudOverlay.CanLocate(new Vector3(float.NaN,0,0)),"Unexplored and invalid positions are denied.");
                    Check(GameActionValidator.TryResolveZoneTile("CentralCenter",out var anchor),"Generated landmark zone exists.");
                    var oldAnchor=grid[anchor.x,anchor.y];
                    try
                    {
                        grid[anchor.x,anchor.y]=FogState.Unexplored;
                        var zoneAction=new ActionData{actionType="MOVE_GROUP",targetZone="CentralCenter"};
                        Check(!AiPlanPreview.TryPosition(zoneAction,team,out _),"Named landmark preview does not reveal its hidden anchor.");
                        grid[anchor.x,anchor.y]=FogState.Explored;
                        Check(AiPlanPreview.TryPosition(zoneAction,team,out _),"Discovered named landmark preview is available.");
                    }
                    finally {grid[anchor.x,anchor.y]=oldAnchor;}
                    center.SetOpen(true);center.transform.Find("NotificationCenter/Tab2").GetComponent<Button>().onClick.Invoke();center.RefreshView();
                    Check(!center.transform.Find("NotificationCenter/History/Viewport/Content").GetComponentsInChildren<Button>().Any(b=>b.name=="Locate"),"Hidden event has no Locate action.");
                    grid[tile.gridX,tile.gridY]=FogState.Explored;
                    Check(center.History.Entries.Last().position==null,"Discovery does not retrofit an old hidden location.");
                    HudOverlay.Toast("Known landmark",NotificationGroup.General,obelisk.transform.position);center.RefreshView();
                    Check(center.History.Entries.Last().position.HasValue && lastEvent.GetValue(overlay)!=null,"Discovered landmark allows a snapshot and Space target.");
                    var locate=center.transform.Find("NotificationCenter/History/Viewport/Content").GetComponentsInChildren<Button>().First(b=>b.name=="Locate");
                    grid[tile.gridX,tile.gridY]=FogState.Unexplored;
                    locate.onClick.Invoke();Check(camera.transform.position==originalCamera,"Locate rechecks visibility at click time.");
                    grid[tile.gridX,tile.gridY]=FogState.Explored;
                    center.SetOpen(true);center.RefreshView();
                    Check(center.transform.Find("NotificationCenter/Retention")==null,"Unwanted retention footer removed.");
                    var entry=center.History.Entries.Last();var metadata=typeof(NotificationCenter).GetMethod("Metadata",BindingFlags.Static|BindingFlags.NonPublic);
                    entry.time=Time.unscaledTime-61;var text=(string)metadata.Invoke(null,new object[]{entry});
                    entry.time=Time.unscaledTime-119;Check(text==(string)metadata.Invoke(null,new object[]{entry}),"Age text is stable within the minute.");
                    entry.time=Time.unscaledTime-120;Check(text!=(string)metadata.Invoke(null,new object[]{entry}),"Age advances at the minute boundary.");
                    cases++;
                }
                finally {grid[tile.gridX,tile.gridY]=old;center.History.Clear();center.SetOpen(false);}
            }
            return "PASS both teams: undiscovered landmark/history/Space/Locate, click-time recheck, later discovery and minute timestamps ("+cases+")";
        }
        finally {selectedField.SetValue(center,oldGroup);GameSettings.ReducedMotion=reducedMotion;if(!hadMotion)PlayerPrefs.DeleteKey("set.reduceMotion");GameSettings.ReloadPrefs();selection.playerTeam=originalTeam;lastEvent.SetValue(overlay,oldEvent);camera.transform.position=originalCamera;}
    }
}
