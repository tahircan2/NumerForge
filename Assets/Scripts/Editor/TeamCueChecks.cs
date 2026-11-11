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
        Check((string)owner.Invoke(null,new object[]{"Player1",2})==UiText.Format("unit.might.badge","P1",2),"Player1 marker");
        Check((string)owner.Invoke(null,new object[]{"Player2",null})==UiText.Format("unit.might.badge","P2","?"),"Unknown Might stays unknown");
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
            var pixels=new Color32[33*33]; Set("texW",33); Set("texH",33); Set("mapPixels",pixels);
            var plot=typeof(MiniMapController).GetMethod("PlotSymbol",BindingFlags.NonPublic|BindingFlags.Instance);
            string[] Symbol(string name)=>(string[])typeof(MiniMapController).GetField(name,BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
            var gray=new Color32(100,100,100,255);
            plot.Invoke(map,new object[]{new Vector2Int(16,16),gray,Symbol("Friendly"),false});
            Check(pixels.Count(p=>p.r==100)==61 && pixels[12*33+12].r!=100,"Friendly dot has a rounded, non-square silhouette in grayscale");
            var friendly=pixels.Select(p=>p.r==100).ToArray();
            Array.Clear(pixels,0,pixels.Length);
            plot.Invoke(map,new object[]{new Vector2Int(16,16),gray,Symbol("Hostile"),false});
            Check(!pixels.Select(p=>p.r==100).SequenceEqual(friendly),"Enemy spearhead remains distinct without team colour");
            Array.Clear(pixels,0,pixels.Length);
            plot.Invoke(map,new object[]{Vector2Int.zero,gray,Symbol("Castle"),true});
            Check(pixels.Any(p=>p.r==100),"Last-known building outline clips safely at the map edge");
            var resources=new[]{"Tree","Wheat","Ore","Essence"}.Select(name=>string.Join("",Symbol(name))).ToArray();
            Check(resources.Distinct().Count()==4,"All four resources have distinct silhouettes");
            pixels=new Color32[576*576];Set("texW",576);Set("texH",576);Set("mapPixels",pixels);
            plot.Invoke(map,new object[]{new Vector2Int(288,288),gray,Symbol("Friendly"),false});
            Check(pixels.Count(p=>p.r==100)==61*4,"Larger minimap raster preserves the marker's screen footprint.");
            // OV-20: the shield face, plume and tunic carry the team; the pike sharing the shield's wood region does not.
            var spear=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Units/PF_UNIT_Spearman"),go.transform);
            Color Block(string part,string prop)
            {
                var b=new MaterialPropertyBlock();
                spear.GetComponentsInChildren<Renderer>().First(r=>r.name.Contains(part)).GetPropertyBlock(b);
                return b.GetColor(prop);
            }
            TeamColors.Apply(spear,"Player1");
            var linen=Block("CombinedBody","_CLOTH3COLOR");
            Check(linen.b>TeamColors.Player1.b*.2f && linen.r>TeamColors.Player1.r,"Linen retains a natural base instead of a flat team uniform");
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
