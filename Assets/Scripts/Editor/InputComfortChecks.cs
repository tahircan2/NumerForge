#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public static class InputComfortChecks
{
    [MenuItem("NumerForge/Checks/Input and comfort")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run outside Play Mode.");
        var saved = new Dictionary<string, (bool exists, int value)>();
        foreach (var key in GameSettings.CommandDefaults.Select(k=>"set.key."+k).Concat(new[]{"set.reduceMotion","set.reduceFlashes"}))
            saved[key]=(PlayerPrefs.HasKey(key),PlayerPrefs.GetInt(key));
        var cache=typeof(GameSettings).GetField("commandKeys",BindingFlags.NonPublic|BindingFlags.Static);
        var motion=typeof(UiMotion).GetField("instance",BindingFlags.NonPublic|BindingFlags.Static);
        var previousMotion=motion.GetValue(null);
        var previous=SceneManager.GetActiveScene();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            motion.SetValue(null,new GameObject("ComfortMotion").AddComponent<UiMotion>());
            GameSettings.ResetCommandKeys();
            Check(GameSettings.TryBindCommand(Key.R,Key.T,out _),"Swap accepted");
            Check(GameSettings.CommandKey(Key.R)==Key.T && GameSettings.CommandKey(Key.T)==Key.R,"Slot swap preserves both commands");
            Check(GameSettings.CommandDefaults.Select(GameSettings.CommandKey).Distinct().Count()==GameSettings.CommandDefaults.Length,"Unique mapped keys");
            Check(!GameSettings.TryBindCommand(Key.R,Key.W,out _) && GameSettings.CommandKey(Key.R)==Key.T,"Camera key rejected without mutation");
            Check(GameSettings.TryBindCommand(Key.R,Key.Space,out _) && GameSettings.CommandKeyLabel(Key.Space)=="SP","Compact Space binding");
            cache.SetValue(null,null);
            Check(GameSettings.CommandKey(Key.R)==Key.Space,"Saved binding reload");
            PlayerPrefs.SetInt("set.key.R",(int)Key.W); GameSettings.ReloadPrefs(); cache.SetValue(null,null);
            Check(GameSettings.CommandKey(Key.R)==Key.R,"Corrupt preferences fall back to valid defaults");
            GameSettings.ResetCommandKeys();

            GameSettings.ReducedMotion=true; GameSettings.ReducedFlashes=true;
            var group=new GameObject("Fade").AddComponent<PanelTween>(); group.Play(1);
            Check(group.GetComponent<CanvasGroup>().alpha==1,"Reduced mode has no delayed fade");
            var selected=new GameObject("Selection").AddComponent<SelectionTween>(); Invoke(selected,"OnEnable");
            Check(selected.Scale==1,"No selection bounce");
            var counter=new GameObject("Counter",typeof(RectTransform)).AddComponent<TextMeshProUGUI>().gameObject.AddComponent<ResourceCounterTween>();
            counter.Set(1); counter.Set(9); counter.Pulse(); counter.Shortfall();
            Check(counter.GetComponent<TMP_Text>().text=="9" && counter.transform.localScale==Vector3.one && counter.transform.localRotation==Quaternion.identity,"Immediate value without pulse or wobble");
            var spin=new GameObject("Spin").AddComponent<UiSpin>(); Invoke(spin,"Update");
            Check(spin.transform.rotation==Quaternion.identity,"UI rotation frozen");
            var weather=new GameObject("Flash").AddComponent<WeatherVfx>();
            var light=new GameObject("Light").AddComponent<Light>(); light.enabled=true;
            Field(weather,"flashLight").SetValue(weather,light); Field(weather,"flash").SetValue(weather,1f); Invoke(weather,"Flash");
            Check(!light.enabled && (float)Field(weather,"flash").GetValue(weather)==0,"Existing lightning pulse disabled");
            var camera=new GameObject("ComfortCamera").AddComponent<RTSCameraController>(); camera.Shake(Vector3.zero,1);
            Check((float)Field(camera,"trauma").GetValue(camera)==0,"Reduced camera shake");
            var resultRoot=new GameObject("ComfortVictory"); resultRoot.SetActive(false);
            var result=resultRoot.AddComponent<VictoryScreenUI>(); Invoke(result,"BuildUI");
            var resultPanel=(GameObject)Field(result,"panel").GetValue(result); resultPanel.transform.localScale=Vector3.one*0.6f;
            var show=typeof(VictoryScreenUI).GetMethod("ShowCoroutine",BindingFlags.NonPublic|BindingFlags.Instance);
            var animate=typeof(VictoryScreenUI).GetMethod("AnimatePanel",BindingFlags.NonPublic|BindingFlags.Instance);
            var reduced=(System.Collections.IEnumerator)animate.Invoke(result,null);
            Check(!reduced.MoveNext() && resultPanel.transform.localScale==Vector3.one,"Reduced victory is immediate and never scales");
            GameSettings.ReducedMotion=false;
            var delayed=(System.Collections.IEnumerator)show.Invoke(result,new object[]{"Player1","Player1",false,false,false});
            Check(delayed.MoveNext() && delayed.Current is WaitForSeconds,"Default victory preserves its delay");
            ((IDisposable)delayed).Dispose();
            var animated=(System.Collections.IEnumerator)animate.Invoke(result,null);
            Check(animated.MoveNext(),"Default victory animates"); GameSettings.ReducedMotion=true;
            Check(!animated.MoveNext() && resultPanel.transform.localScale==Vector3.one,"Enabling reduced motion stops an existing victory animation");
            var parent=new GameObject("Keys",typeof(RectTransform)); ((RectTransform)parent.transform).sizeDelta=new Vector2(1920,1080);
            var panel=CommandBindingsPanel.Build(parent); panel.SetActive(true);
            var control=panel.GetComponent<CommandBindingsPanel>(); Invoke(control,"OnEnable");
            Check(!CommandBindingsPanel.IsCapturing && SelectionManager.IsTypingInField,"Open modal owns keyboard after capture ends");
            typeof(CommandBindingsPanel).GetMethod("BeginCapture",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(control,new object[]{3});
            Check(CommandBindingsPanel.IsCapturing && SelectionManager.IsTypingInField,"Capture owns world keyboard");
            Invoke(control,"OnDisable"); Check(!CommandBindingsPanel.IsCapturing,"Capture cleared when closed");
            HalfBuildingPick();
            UnityEngine.Debug.Log("[InputComfortChecks] PASS");
        }
        finally
        {
            foreach(var item in saved) { if(item.Value.exists) PlayerPrefs.SetInt(item.Key,item.Value.value); else PlayerPrefs.DeleteKey(item.Key); }
            cache.SetValue(null,null); GameSettings.Apply();
            EditorSceneManager.CloseScene(scene,true); SceneManager.SetActiveScene(previous); motion.SetValue(null,previousMotion);
        }
    }
    // INPUT-01: lower half (midline included) of the projected body picks the building, upper half picks the ground
    // behind; empty box corners, undrawn enemies in front and a >16 hit ray never decide the result.
    private static void HalfBuildingPick()
    {
        var mains=GameObject.FindGameObjectsWithTag("MainCamera");
        foreach(var m in mains) m.tag="Untagged";
        try
        {
            var cam=new GameObject("PickCamera"){tag="MainCamera"}.AddComponent<Camera>();
            cam.transform.position=new Vector3(0,18,-18); cam.transform.LookAt(new Vector3(0,1,0));
            var ground=GameObject.CreatePrimitive(PrimitiveType.Cube); ground.transform.localScale=new Vector3(200,1,200); ground.transform.position=Vector3.down*0.5f;
            var house=Building.Create(BuildingType.House,"Player1",Vector3.zero);
            var box=house.GetComponent<BoxCollider>();
            var visual=GameObject.CreatePrimitive(PrimitiveType.Cube); visual.name="VisualRoot"; UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(house.transform,false); visual.transform.localPosition=box.center; visual.transform.localScale=box.size;
            Physics.SyncTransforms();
            float lo=float.MaxValue,hi=float.MinValue;
            for(int i=0;i<8;i++)
            {
                var c=box.center+Vector3.Scale(box.size*0.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                float y=cam.WorldToScreenPoint(house.transform.TransformPoint(c)).y; lo=Mathf.Min(lo,y); hi=Mathf.Max(hi,y);
            }
            float x=cam.WorldToScreenPoint(house.transform.position).x;
            Ray At(float f)=>cam.ScreenPointToRay(new Vector3(x,lo+(hi-lo)*f));
            bool Picks(Ray r,Component c,string team="Player1")=>SelectionManager.PickRaycast(r,out RaycastHit h,1000f,viewerTeam:team) && h.collider.gameObject==c.gameObject;
            foreach(float f in new[]{0.25f,0.49f,0.5f}) Check(Picks(At(f),house),$"Lower half {f} picks the building");
            foreach(float f in new[]{0.51f,0.75f}) Check(Picks(At(f),ground.transform),$"Upper half {f} picks the ground");
            Check(SelectionManager.PickRaycast(At(0.75f),out RaycastHit top,1000f,radius:0.65f) && top.collider.gameObject==ground,"Spherecast keeps the upper-half ground intent");
            Check(Mathf.Abs(top.point.y)<0.01f,"Ground intent lands on the real surface");

            for(int i=0;i<20;i++) Building.Create(BuildingType.House,"Player2",At(0.3f).GetPoint(4f+i*0.4f)-Vector3.up);
            Physics.SyncTransforms();
            Check(Picks(At(0.3f),house),"Undrawn enemies in front are skipped even past 16 hits");

            visual.transform.localScale=new Vector3(box.size.x*0.3f,box.size.y,box.size.z);
            Physics.SyncTransforms();
            Vector3 edge=cam.WorldToScreenPoint(house.transform.TransformPoint(box.center+new Vector3(box.size.x*0.45f,-box.size.y*0.4f,-box.size.z*0.5f)));
            Check(!Picks(cam.ScreenPointToRay(edge),house),"Empty box corner is not the building");
        }
        finally { foreach(var m in mains) if(m!=null) m.tag="MainCamera"; }
    }
    private static FieldInfo Field(object target,string name)=>target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);
    private static void Invoke(object target,string name)=>target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,null);
    private static void Check(bool condition,string name) { if(!condition) throw new Exception(name); }
}
#endif
