#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

public static class AudioPresentationChecks
{
    public static void Run()
    {
        if (!Application.isPlaying) throw new Exception("Run audio checks in Play mode.");
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var service = UnityEngine.Object.FindAnyObjectByType<AudioService>();
        var type = typeof(AudioService);
        var sources = (List<AudioSource>)type.GetField("voices", flags).GetValue(service);
        var clips = (Dictionary<string, AudioClip>)type.GetField("clips", flags).GetValue(service);
        var gates = (Dictionary<string, float>)type.GetField("lastPlayed", flags).GetValue(service);
        var cameras = UnityEngine.Object.FindObjectsByType<Camera>().Where(x => x.CompareTag("MainCamera")).ToArray();
        var clip = AudioClip.Create("VoiceBoundCheck", 44100 * 3, 1, 44100, false);
        clips.Add("SFX/voice_bound_check", clip);
        try
        {
            foreach (var camera in cameras) camera.tag = "Untagged";
            for (int i = 0; i < sources.Count * 3; i++)
            {
                gates.Remove("voice_bound_check");
                type.GetMethod("Play", flags).Invoke(service, new object[] { "check", new[] { "voice_bound_check" }, Vector3.zero, .3f, 0f });
            }
            if (sources.Count != 20 || sources.Any(x => x.clip != clip || Mathf.Abs(x.volume - .3f) > .0001f))
                throw new Exception("World SFX pool did not replace one clip per source.");
        }
        finally
        {
            foreach (var source in sources) { source.Stop(); source.clip = null; }
            foreach (var camera in cameras) camera.tag = "MainCamera";
            clips.Remove("SFX/voice_bound_check"); gates.Remove("voice_bound_check");
            UnityEngine.Object.DestroyImmediate(clip);
        }

        var args = new object[] { Vector3.zero };
        if (!(bool)type.GetMethod("LookPoint", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args))
            throw new Exception("Audio check needs a camera looking at ground.");
        Vector3 look = (Vector3)args[0], hidden = look;
        string team = SelectionManager.Instance.playerTeam;
        for (int i = 0; i < 32; i++)
        {
            Vector3 candidate = look + Quaternion.Euler(0, i * 360f / 32, 0) * Vector3.forward * 18;
            if (!VisibilityService.IsEnemyVisible(team, candidate)) { hidden = candidate; break; }
        }
        if (hidden == look) throw new Exception("Audio check needs a hidden spot within the footstep radius.");
        var registry = FogOfWarManager.RegisteredUnits;
        var saved = registry.ToArray();
        var created = new List<Unit>();
        var strides = (Dictionary<Unit, (Vector3 pos, float dist)>)type.GetField("strides", flags).GetValue(service);
        var savedStrides = new Dictionary<Unit, (Vector3 pos, float dist)>(strides);
        float savedTick = (float)type.GetField("nextStepTick", flags).GetValue(service);
        float savedVolume = (float)type.GetField("crowdVolume", flags).GetValue(service);
        try
        {
            registry.Clear(); strides.Clear();
            for (int i = 0; i < 9; i++)
            {
                var unit = new GameObject("AudioVisibilityCheck").AddComponent<Unit>();
                created.Add(unit); unit.currentHealth = 1;
                unit.teamId = i < 5 ? team : team == "Player1" ? "Player2" : "Player1";
                unit.garrisonedIn = i > 0 && i < 5 ? "audio-check" : null;
                unit.transform.position = i < 5 ? look + Vector3.right : hidden;
                registry.Add(unit);
                strides[unit] = (unit.transform.position - Vector3.right * .1f, 0);
            }
            type.GetField("nextStepTick", flags).SetValue(service, 0f);
            type.GetMethod("UpdateSteps", flags).Invoke(service, null);
            float crowded = (float)type.GetField("crowdVolume", flags).GetValue(service);
            if (strides.Count != 1) throw new Exception("Hidden/garrisoned movement entered footstep history.");
            foreach (var unit in created.Skip(1)) registry.Remove(unit);
            strides[created[0]] = (created[0].transform.position - Vector3.right * .1f, 0);
            type.GetField("nextStepTick", flags).SetValue(service, 0f);
            type.GetMethod("UpdateSteps", flags).Invoke(service, null);
            if (Mathf.Abs(crowded - (float)type.GetField("crowdVolume", flags).GetValue(service)) > .0001f)
                throw new Exception("Hidden or garrisoned walkers attenuated audible footsteps.");
        }
        finally
        {
            registry.Clear(); foreach (var unit in saved) registry.Add(unit);
            strides.Clear(); foreach (var entry in savedStrides) strides.Add(entry.Key, entry.Value);
            type.GetField("nextStepTick", flags).SetValue(service, savedTick);
            type.GetField("crowdVolume", flags).SetValue(service, savedVolume);
            foreach (var unit in created) UnityEngine.Object.DestroyImmediate(unit.gameObject);
        }
        var banks = (Dictionary<string, AudioClip[]>)type.GetField("voiceBanks", flags).GetValue(service);
        var line = (AudioSource)type.GetField("voiceLine", flags).GetValue(service);
        var spoken = AudioClip.Create("VoiceLineCheck", 4410, 1, 44100, false);
        banks["Worker/Select"] = new[] { spoken };
        try
        {
            AudioService.PlayVoice(UnitType.Worker, "Select");
            if (line.clip != spoken) throw new Exception("Unit voice line did not play from its bank.");
            line.Stop(); line.clip = null;
            AudioService.PlayVoice(UnitType.Worker, "Nonexistent");
            if (line.clip != null) throw new Exception("A missing voice bank must stay silent.");
        }
        finally { line.Stop(); line.clip = null; banks.Remove("Worker/Select"); UnityEngine.Object.DestroyImmediate(spoken); }
        Debug.Log("[AudioPresentationChecks] PASS 60 events / 20 replaceable clips; hidden/garrisoned crowd independence");
    }
}
#endif
