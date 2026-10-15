#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class TeamCueChecks
{
    [MenuItem("NumerForge/Checks/Color independent team cues")]
    public static void Run()
    {
        if(Application.isPlaying) throw new InvalidOperationException("Run outside Play Mode.");
        var owner=typeof(WorldHealthBar).GetMethod("ValueLabel",BindingFlags.NonPublic|BindingFlags.Static);
        Check((string)owner.Invoke(null,new object[]{"Player1",2})=="[P1 V: 2]","Player1 marker");
        Check((string)owner.Invoke(null,new object[]{"Player2",null})=="[P2 V: ?]","Unknown Value stays unknown");
        Check(TeamColors.PlayerLabel("Neutral")=="-","Neutral is not player one");
        var previous=MiniMapController.Current;
        var go=new GameObject("TeamCueCheck",typeof(RectTransform));
        try
        {
            var body=new GameObject("CueUnit"); body.transform.SetParent(go.transform);
            var unit=body.AddComponent<Unit>(); unit.teamId=SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1";
            unit.currentHealth=unit.maxHealth=25; unit.unitType=UnitType.NumericAdept;
            var health=body.AddComponent<WorldHealthBar>(); health.Initialize(unit);
            var late=typeof(WorldHealthBar).GetMethod("LateUpdate",BindingFlags.NonPublic|BindingFlags.Instance);
            late.Invoke(health,null);
            var canvas=body.transform.Find("Overhead_HealthBar").gameObject;
            Check(!canvas.activeSelf,"Idle full-health canvas hidden");
            unit.unitValue+=1; late.Invoke(health,null);
            Check(canvas.activeSelf && canvas.transform.Find("ValueBadge").gameObject.activeSelf,"Value change shows badge");
            unit.SetGarrisoned("cue-shelter"); late.Invoke(health,null);
            Check(!canvas.activeSelf,"Garrison ownership badge hidden");
            unit.SetGarrisoned(null); late.Invoke(health,null);
            Check(canvas.activeSelf,"Unload restores badge");
            var map=go.AddComponent<MiniMapController>();
            void Set(string key,object value)=>typeof(MiniMapController).GetField(key,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(map,value);
            var pixels=new Color32[49]; Set("texW",7); Set("texH",7); Set("cellSize",1f); Set("markerScale",1); Set("mapPixels",pixels);
            var plot=typeof(MiniMapController).GetMethod("PlotMarker",BindingFlags.NonPublic|BindingFlags.Instance);
            var gray=new Color32(100,100,100,255);
            plot.Invoke(map,new object[]{Vector3.zero,gray,2,false,true});
            Check(pixels.Count(p=>p.a>0)==25,"Friendly square in grayscale");
            Array.Clear(pixels,0,pixels.Length);
            plot.Invoke(map,new object[]{Vector3.zero,gray,2,true,true});
            Check(pixels.Count(p=>p.a>0)==13 && pixels[24].r==255,"Enemy diamond and light center in same grayscale");
            Array.Clear(pixels,0,pixels.Length);
            plot.Invoke(map,new object[]{new Vector3(-100,0,-100),gray,3,true,true});
            Check(pixels[0].r==255 && pixels.Count(p=>p.a>0)==10,"Edge clipped without index error");
            // OV-20: the shield face, plume and tunic carry the team; the pike sharing the shield's wood region does not.
            var spear=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Units/PF_UNIT_Spearman"),go.transform);
            Color Block(string part,string prop)
            {
                var b=new MaterialPropertyBlock();
                spear.GetComponentsInChildren<Renderer>().First(r=>r.name.Contains(part)).GetPropertyBlock(b);
                return b.GetColor(prop);
            }
            TeamColors.Apply(spear,"Player1");
            Check(Block("CombinedBody","_CLOTH3COLOR").b>Block("CombinedBody","_CLOTH3COLOR").r,"Blue tunic over warm linen");
            TeamColors.Apply(spear,"Player2");
            Check(Block("Shield_01_a_body","_WOOD1COLOR")==TeamColors.Player2*0.8f,"Shield face is team");
            Check(Block("Pike","_WOOD1COLOR")==default,"Pike shaft stays wood");
            Check(Block("CombinedBody","_FEATHERS1COLOR")==TeamColors.Player2,"Plume is team");
            Debug.Log("[TeamCueChecks] PASS");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            typeof(MiniMapController).GetProperty("Current").GetSetMethod(true).Invoke(null,new object[]{previous});
        }
    }
    private static void Check(bool ok,string name) { if(!ok) throw new Exception(name); }
}
#endif
