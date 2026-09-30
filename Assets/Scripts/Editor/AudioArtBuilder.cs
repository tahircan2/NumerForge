using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// V9 AudioMixer: Master → Music / SFX / Ambience / UI, each with an exposed volume ("MusicVol" …). Unity has no public
/// API to author a mixer, so this drives the editor's own controller type by reflection; rebuild with the menu item.
/// </summary>
public static class AudioArtBuilder
{
    private const string Path = "Assets/Art/Resources/Audio/MasterMixer.mixer";
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly (string group, float db)[] Groups = { ("Music", -8f), ("SFX", 0f), ("Ambience", -6f), ("UI", -3f) };

    [MenuItem("Tools/CSE377/Art/Build V9 Audio Mixer")]
    public static void Build()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
        AssetDatabase.DeleteAsset(Path);
        var asm = typeof(AudioImporter).Assembly;
        var controllerType = asm.GetType("UnityEditor.Audio.AudioMixerController");
        var groupType = asm.GetType("UnityEditor.Audio.AudioMixerGroupController");
        var paramType = asm.GetType("UnityEditor.Audio.AudioMixerController+ExposedAudioParameter")
                        ?? asm.GetType("UnityEditor.Audio.ExposedAudioParameter");
        var ctl = controllerType.GetMethod("CreateMixerControllerAtPath", Any).Invoke(null, new object[] { Path });
        var master = controllerType.GetProperty("masterGroup", Any).GetValue(ctl);
        var snapshot = controllerType.GetProperty("TargetSnapshot", Any).GetValue(ctl);

        var exposed = new System.Collections.Generic.List<object>();
        foreach (var (name, db) in Groups)
        {
            var g = controllerType.GetMethod("CreateNewGroup", Any).Invoke(ctl, new object[] { name, true });
            controllerType.GetMethod("AddChildToParent", Any).Invoke(ctl, new[] { g, master });
            var guid = groupType.GetMethod("GetGUIDForVolume", Any).Invoke(g, null);
            var p = Activator.CreateInstance(paramType);
            paramType.GetField("guid", Any).SetValue(p, guid);
            paramType.GetField("name", Any).SetValue(p, name + "Vol");
            exposed.Add(p);
            snapshot.GetType().GetMethod("SetValue", Any).Invoke(snapshot, new[] { guid, (object)db });
        }
        var arr = Array.CreateInstance(paramType, exposed.Count);
        for (int i = 0; i < exposed.Count; i++) arr.SetValue(exposed[i], i);
        controllerType.GetProperty("exposedParameters", Any).SetValue(ctl, arr);

        EditorUtility.SetDirty((UnityEngine.Object)ctl);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(Path);
        Debug.Log("[AudioArtBuilder] Built " + Path);
    }
}
