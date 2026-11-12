using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class ArtPolishChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Output = "evaluation/art_polish/VIS-TACTICAL-ART/";

    [MenuItem("NumerForge/Checks/Tactical map and artwork")]
    public static string Run()
    {
        if(Application.isPlaying)throw new InvalidOperationException("Use Edit Mode.");
        var units=Enum.GetNames(typeof(UnitType)).Select(x=>"Unit_"+x).ToArray();
        var buildings=Enum.GetNames(typeof(BuildingType)).Select(x=>"Bld_"+x).Concat(new[]{"Bld_Academy_Age2"}).ToArray();
        foreach(string name in buildings)
        {
            var icon=new Texture2D(2,2);icon.LoadImage(File.ReadAllBytes("Assets/Art/Resources/UI/Icons/"+name+".png"));
            try
            {
                Check(icon.width==128 && icon.height==128,"Command building icon remains small.");
                Check(icon.GetPixel(0,0).a==0 && icon.GetPixel(127,127).a==0,"Building command icon has no backdrop.");
                Check(icon.GetPixels().Any(c=>c.a>.9f),"Transparent building icon retains its model.");
            }
            finally {UnityEngine.Object.DestroyImmediate(icon);}
        }
        foreach(string name in units.Concat(buildings))foreach(string team in new[]{"Blue","Red"})
        {
            string path="Assets/Art/Resources/UI/Icons/"+name+"_"+team+".png";
            Check(UiTheme.Icon(name+"_"+team)!=null,"Portrait sprite imported: "+path);
            var texture=new Texture2D(2,2);texture.LoadImage(File.ReadAllBytes(path));
            try
            {
                Check(texture.width==512 && texture.height==512,"Selected portrait resolution: "+name);
                foreach(var p in new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one})
                {
                    var color=texture.GetPixelBilinear(p.x,p.y);
                    Check(color.a>.99f && color.grayscale>.025f,"Portrait has artwork instead of black/transparent corners: "+name);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }
        foreach(string unit in new[]{"Worker","Spearman","Archer","Cavalry","NumericAdept"})
        {
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art/Resources/Units/PF_UNIT_"+unit+"_Body.asset");
            var rest=new List<Vector3>();mesh.GetUVs(2,rest);
            Check(rest.SequenceEqual(mesh.vertices),"Fabric follows rest coordinates: "+unit);
        }
        var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Shaders/UnitFabric.shader");
        Check(shader!=null && !ShaderUtil.ShaderHasError(shader),"Fabric shader compiles.");
        var root=new GameObject("ArtworkCheck");root.SetActive(false);
        try
        {
            var hud=root.AddComponent<AoEHUDManager>();
            var frame=new GameObject("Portrait",typeof(RectTransform));frame.transform.SetParent(root.transform);
            var image=new GameObject("Image",typeof(RectTransform),typeof(Image)).GetComponent<Image>();image.transform.SetParent(frame.transform);hud.portraitImage=image;
            var set=typeof(AoEHUDManager).GetMethod("SetPortrait",Private);
            foreach(string team in new[]{"Player1","Player2"})
            {
                set.Invoke(hud,new object[]{"Unit_Worker",team});
                Check(image.sprite==UiTheme.Icon("Unit_Worker_"+TeamColors.Variant(team)),"Selected portrait follows actual owner.");
            }
            set.Invoke(hud,new object[]{null,null});Check(!frame.activeSelf,"Empty selection hides portrait.");
            var map=root.AddComponent<MiniMapController>();
            void Field(string name,object value)=>typeof(MiniMapController).GetField(name,Private).SetValue(map,value);
            Field("texW",600);Field("texH",400);Field("worldW",120f);Field("worldH",80f);
            var point=typeof(MiniMapController).GetMethod("MapPoint",Private);
            Check((Vector2Int)point.Invoke(map,new object[]{new Vector3(-60,0,-40)})==Vector2Int.zero,"Rectangular map lower edge.");
            Check((Vector2Int)point.Invoke(map,new object[]{new Vector3(60,0,40)})==new Vector2Int(599,399),"Rectangular map upper edge.");
            Check((Vector2Int)point.Invoke(map,new object[]{new Vector3(6000,0,-4000)})==new Vector2Int(599,0),"Map coordinates clamp at edges.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
        Directory.CreateDirectory(Output);
        Gallery(units,7,"unit-gallery.png");Gallery(buildings,7,"building-gallery.png");
        return "PASS 40 team portraits, five fabric meshes, owner routing and rectangular-map edges";
    }

    private static void Gallery(string[] names,int columns,string file)
    {
        const int tile=192;
        int rows=(names.Length+columns-1)/columns;
        var sheet=new Texture2D(columns*tile,rows*2*tile,TextureFormat.RGBA32,false);
        var pixels=Enumerable.Repeat(new Color(.04f,.06f,.08f,1),sheet.width*sheet.height).ToArray();
        for(int team=0;team<2;team++)for(int i=0;i<names.Length;i++)
        {
            var portrait=new Texture2D(2,2);portrait.LoadImage(File.ReadAllBytes("Assets/Art/Resources/UI/Icons/"+names[i]+(team==0?"_Blue.png":"_Red.png")));
            int col=i%columns,row=team*rows+i/columns;
            for(int y=0;y<tile;y++)for(int x=0;x<tile;x++)pixels[((rows*2-1-row)*tile+y)*sheet.width+col*tile+x]=portrait.GetPixelBilinear((x+.5f)/tile,(y+.5f)/tile);
            UnityEngine.Object.DestroyImmediate(portrait);
        }
        sheet.SetPixels(pixels);sheet.Apply();File.WriteAllBytes(Output+file,sheet.EncodeToPNG());UnityEngine.Object.DestroyImmediate(sheet);
    }

    public static string RunLive()
    {
        if(!Application.isPlaying || !EditorUtility.audioMasterMute || Environment.GetEnvironmentVariable("AI_BUDGET_USD")!="0")
            throw new InvalidOperationException("Use muted zero-budget Play.");
        var fog=FogOfWarManager.Instance;Check(fog!=null && !fog.revealAllMap,"Normal fog required.");
        var map=MiniMapController.Current;var render=typeof(MiniMapController).GetMethod("RenderMiniMap",Private);
        Color32[] Pixels(){render.Invoke(map,null);return ((Texture2D)typeof(MiniMapController).GetField("mapTexture",Private).GetValue(map)).GetPixels32();}
        string team=SelectionManager.Instance.playerTeam;
        var hidden=FogOfWarManager.RegisteredUnits.First(x=>x.teamId!=team && !fog.IsTileVisible(team,x.transform.position));
        var position=hidden.transform.position;int value=hidden.unitValue,health=hidden.currentHealth;
        var nodeObject=new GameObject("KnownHiddenResource");nodeObject.transform.position=position;
        var node=nodeObject.AddComponent<ResourceNode>();node.resourceType=ResourceType.Gold;node.amountRemaining=120;
        var stock=fog.LastSeenStock(team);stock[node]=120;
        var camera=Camera.main;var cameraPosition=camera.transform.position;
        GameObject bindings=null;
        try
        {
            var before=Pixels();
            hidden.unitValue=value+3;hidden.currentHealth=Mathf.Max(1,health/2);
            var alternate=position+Vector3.right*2;Check(!fog.IsTileVisible(team,alternate),"Alternate fixture position hidden.");hidden.transform.position=alternate;
            node.amountRemaining=0;
            Check(before.SequenceEqual(Pixels()),"Hidden unit changes and unseen resource depletion do not change minimap pixels.");
            var pointer=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,map.miniMapRect.TransformPoint(Vector3.zero))};
            bindings=CommandBindingsPanel.Build(UnityEngine.Object.FindAnyObjectByType<AoEHUDManager>().gameObject);bindings.SetActive(true);
            map.OnPointerDown(pointer);Check(camera.transform.position==cameraPosition,"Modal blocks minimap pan.");
            bindings.SetActive(false);map.OnPointerDown(pointer);Check(camera.transform.position!=cameraPosition,"Click still pans after closing modal.");
            map.Ping(position,Color.yellow);
            var ring=map.transform.Find("MiniMapPing").GetComponent<Image>();
            Check(ring.sprite!=null && ring.sprite.texture.GetPixel(0,0).a==0 && ring.sprite.texture.GetPixel(16,16).a==0,"Ping is a hollow circle, not a square.");
            var samples=new List<double>();var watch=new System.Diagnostics.Stopwatch();
            for(int i=0;i<36;i++){watch.Restart();render.Invoke(map,null);watch.Stop();samples.Add(watch.Elapsed.TotalMilliseconds);}
            samples.Sort();
            return $"PASS hidden-state pixel parity, remembered stock, modal/pan, circular ping; minimap CPU p50={samples[18]:F3}ms p95={samples[34]:F3}ms (36 same-frame samples, not a full-game benchmark)";
        }
        finally
        {
            hidden.transform.position=position;hidden.unitValue=value;hidden.currentHealth=health;
            stock.Remove(node);UnityEngine.Object.DestroyImmediate(nodeObject);
            if(bindings!=null){bindings.SetActive(false);UnityEngine.Object.DestroyImmediate(bindings);}
            camera.transform.position=cameraPosition;
        }
    }

    private static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
}
