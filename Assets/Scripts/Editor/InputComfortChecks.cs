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
            Check(GameSettings.CommandDefaults.Select(GameSettings.CommandKey).Distinct().Count()==14,"Unique mapped keys");
            Check(!GameSettings.TryBindCommand(Key.R,Key.W,out _) && GameSettings.CommandKey(Key.R)==Key.T,"Camera key rejected without mutation");
            Check(GameSettings.TryBindCommand(Key.R,Key.Space,out _) && GameSettings.CommandKeyLabel(Key.Space)=="SP","Compact Space binding");
            cache.SetValue(null,null);
            Check(GameSettings.CommandKey(Key.R)==Key.Space,"Saved binding reload");
            PlayerPrefs.SetInt("set.key.R",(int)Key.W); cache.SetValue(null,null);
            Check(GameSettings.CommandKey(Key.R)==Key.R,"Corrupt preferences fall back to valid defaults");
            GameSettings.ResetCommandKeys();

            GameSettings.ReducedMotion=true; GameSettings.ReducedFlashes=true;
            var group=new GameObject("Fade").AddComponent<PanelTween>(); group.Play(1);
            Check(group.GetComponent<CanvasGroup>().alpha==1,"Reduced mode has no delayed fade");
            var selected=new GameObject("Selection").AddComponent<SelectionTween>(); Invoke(selected,"OnEnable");
            Check(selected.Scale==1,"No selection bounce");
            var counter=new GameObject("Counter",typeof(RectTransform)).AddComponent<TextMeshProUGUI>().gameObject.AddComponent<ResourceCounterTween>();
            counter.Set(1); counter.Set(9); counter.Pulse();
            Check(counter.GetComponent<TMP_Text>().text=="9" && counter.transform.localScale==Vector3.one,"Immediate value without pulse");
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
            var reduced=(System.Collections.IEnumerator)show.Invoke(result,new object[]{"Player1","Player1",false,false,false});
            Check(!reduced.MoveNext() && resultPanel.transform.localScale==Vector3.one,"Reduced victory is immediate and never scales");
            GameSettings.ReducedMotion=false;
            var animated=(System.Collections.IEnumerator)show.Invoke(result,new object[]{"Player1","Player1",false,false,false});
            Check(animated.MoveNext() && animated.Current is WaitForSeconds,"Default victory preserves its delay");
            animated.MoveNext(); GameSettings.ReducedMotion=true;
            Check(!animated.MoveNext() && resultPanel.transform.localScale==Vector3.one,"Enabling reduced motion stops an existing victory animation");
            var parent=new GameObject("Keys",typeof(RectTransform)); ((RectTransform)parent.transform).sizeDelta=new Vector2(1920,1080);
            var panel=CommandBindingsPanel.Build(parent); panel.SetActive(true);
            var control=panel.GetComponent<CommandBindingsPanel>(); Invoke(control,"OnEnable");
            Check(!CommandBindingsPanel.IsCapturing && SelectionManager.IsTypingInField,"Open modal owns keyboard after capture ends");
            typeof(CommandBindingsPanel).GetMethod("BeginCapture",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(control,new object[]{3});
            Check(CommandBindingsPanel.IsCapturing && SelectionManager.IsTypingInField,"Capture owns world keyboard");
            Invoke(control,"OnDisable"); Check(!CommandBindingsPanel.IsCapturing,"Capture cleared when closed");
            UnityEngine.Debug.Log("[InputComfortChecks] PASS");
        }
        finally
        {
            foreach(var item in saved) { if(item.Value.exists) PlayerPrefs.SetInt(item.Key,item.Value.value); else PlayerPrefs.DeleteKey(item.Key); }
            cache.SetValue(null,null); GameSettings.Apply();
            EditorSceneManager.CloseScene(scene,true); SceneManager.SetActiveScene(previous); motion.SetValue(null,previousMotion);
        }
    }
    private static FieldInfo Field(object target,string name)=>target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);
    private static void Invoke(object target,string name)=>target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,null);
    private static void Check(bool condition,string name) { if(!condition) throw new Exception(name); }
}
#endif
