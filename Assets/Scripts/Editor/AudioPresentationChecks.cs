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
                type.GetMethod("Play", flags).Invoke(service, new object[] { "check", new[] { "voice_bound_check" }, Vector3.zero, .3f, 0f, 0f });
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
        // Footsteps (OV-19 foot-contact model): a hidden enemy or a garrisoned walker never enters the gait table and never
        // thins the crowd volume the audible walker is heard at.
        var registry = FogOfWarManager.RegisteredUnits;
        var saved = registry.ToArray();
        var created = new List<Unit>();
        var gaits = (System.Collections.IDictionary)type.GetField("gaits", flags).GetValue(service);
        float savedVolume = (float)type.GetField("crowdVolume", flags).GetValue(service);
        string enemy = team == "Player1" ? "Player2" : "Player1";
        // The audible walker is a real unit in view (its rig gives the feet); hidden and garrisoned walkers are filtered
        // before the rig is read, so bare stand-ins cover them.
        var walker = saved.FirstOrDefault(u => u != null && u.teamId == team && !u.IsGarrisoned && u.RigAnimator != null
            && (u.transform.position - look).sqrMagnitude < 20f * 20f);
        if (walker == null) throw new Exception("Audio check needs a friendly unit in view.");
        void Steps()
        {
            walker.RigAnimator.SetFloat("Speed", 1f);
            type.GetMethod("UpdateSteps", flags).Invoke(service, null);
        }
        try
        {
            registry.Clear(); gaits.Clear();
            registry.Add(walker);
            for (int i = 0; i < 8; i++)
            {
                var unit = new GameObject("AudioVisibilityCheck").AddComponent<Unit>();
                unit.currentHealth = 1;
                unit.teamId = i < 4 ? team : enemy;
                unit.garrisonedIn = i < 4 ? "audio-check" : null;
                unit.transform.position = i < 4 ? walker.transform.position : hidden;
                created.Add(unit); registry.Add(unit);
            }
            Steps(); Steps();
            float crowded = (float)type.GetField("crowdVolume", flags).GetValue(service);
            if (gaits.Count != 1 || !gaits.Contains(walker)) throw new Exception("Hidden/garrisoned movement entered footstep history.");
            foreach (var unit in created) registry.Remove(unit);
            Steps();
            if (Mathf.Abs(crowded - (float)type.GetField("crowdVolume", flags).GetValue(service)) > .0001f)
                throw new Exception("Hidden or garrisoned walkers attenuated audible footsteps.");
        }
        finally
        {
            registry.Clear(); foreach (var unit in saved) registry.Add(unit);
            gaits.Clear();
            type.GetField("crowdVolume", flags).SetValue(service, savedVolume);
            foreach (var unit in created) if (unit != null) UnityEngine.Object.DestroyImmediate(unit.gameObject);
        }
        var banks = (Dictionary<string, AudioClip[]>)type.GetField("voiceBanks", flags).GetValue(service);
        var line = (AudioSource)type.GetField("voiceLine", flags).GetValue(service);
        var spoken = AudioClip.Create("VoiceLineCheck", 4410, 1, 44100, false);
        banks["Worker/Select"] = new[] { spoken };
        try
        {
            AudioService.PlayVoice("Worker", "Select");
            if (line.clip != spoken) throw new Exception("Unit voice line did not play from its bank.");
            line.Stop(); line.clip = null;
            AudioService.PlayVoice("Worker", "Nonexistent");
            if (line.clip != null) throw new Exception("A missing voice bank must stay silent.");
        }
        finally { line.Stop(); line.clip = null; banks.Remove("Worker/Select"); UnityEngine.Object.DestroyImmediate(spoken); }

        // OV-30 battle music: a run of visible blows starts a battle (horn), calm ends it, a fogged fight never counts.
        var blows = (Queue<float>)type.GetField("blows", flags).GetValue(service);
        var stinger = (AudioSource)type.GetField("stinger", flags).GetValue(service);
        int needed = (int)type.GetField("BattleHits", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        float calm = (float)type.GetField("BattleCalm", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        bool Battle() { type.GetMethod("UpdateBattle", flags).Invoke(service, new object[] { true }); return (bool)type.GetField("battle", flags).GetValue(service); }
        try
        {
            blows.Clear(); type.GetField("battle", flags).SetValue(service, false); type.GetField("lastHorn", flags).SetValue(service, -100f);
            for (int i = 0; i < needed * 2; i++) VfxPool.Play("Hit_Flash", hidden);
            if (blows.Count != 0 || Battle()) throw new Exception("A fight hidden by fog reached the battle music.");
            for (int i = 0; i < needed - 1; i++) AudioService.OnVfx("Hit_Flash", look);
            if (Battle()) throw new Exception("Fewer blows than BattleHits started a battle.");
            AudioService.OnVfx("Hit_Flash", look);
            if (!Battle() || !stinger.isPlaying || stinger.clip == null || stinger.clip.name != "mus_battle_start")
                throw new Exception("A battle did not start with the horn.");
            type.GetField("lastCombat", flags).SetValue(service, Time.time - calm - 0.1f);
            if (Battle()) throw new Exception("The battle did not end after the calm.");
        }
        finally { stinger.Stop(); blows.Clear(); type.GetField("battle", flags).SetValue(service, false); }
        Debug.Log("[AudioPresentationChecks] PASS 60 events / 20 replaceable clips; hidden/garrisoned crowd independence; battle music");
    }
}
#endif
