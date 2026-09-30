using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Sound for the match (asset plan §40 V9). SFX ride on <see cref="VfxPool.Play"/> — the same fog-gated state host and
/// client both show — so a sound never reveals fogged activity and needs no call site of its own. Music follows the
/// lobby/match/combat state, ambience follows weather. Everything routes through <c>Resources/Audio/MasterMixer</c>
/// (Music / SFX / Ambience / UI groups); a missing mixer or clip only skips that sound.
/// </summary>
public class AudioService : MonoBehaviour
{
    private const int Voices = 20;
    private const float CombatMemory = 12f, Crossfade = 2f;

    // vfx name -> (clips picked at random, volume, pitch spread). Pitch spread keeps repeats from sounding machine-gunned.
    private static readonly Dictionary<string, (string[] clips, float vol, float pitch)> Map = new Dictionary<string, (string[], float, float)>
    {
        ["Hit_Flash"] = (new[] { "sword_hit", "blunt_hit" }, 0.8f, 0f),
        ["Block_Spark"] = (new[] { "metal_hit" }, 0.7f, 0f),
        ["Arrow"] = (new[] { "arrow_shot" }, 0.5f, 0f),
        ["Arrow_Impact"] = (new[] { "arrow_hit" }, 0.7f, 0f),
        ["Bolt"] = (new[] { "bolt_shot" }, 0.6f, 0f),
        ["Bolt_Impact"] = (new[] { "metal_hit" }, 0.5f, 0f),
        ["Siege"] = (new[] { "siege_fire" }, 0.9f, 0f),
        ["Siege_Impact"] = (new[] { "boom" }, 1f, 0f),
        ["Death_Dust"] = (new[] { "death" }, 0.7f, 0f),
        ["Building_Collapse"] = (new[] { "boom" }, 1f, -0.3f),
        ["Building_Complete"] = (new[] { "build_done" }, 0.8f, 0f),
        ["Construction_Dust"] = (new[] { "build_start" }, 0.6f, 0f),
        ["Hammer_Spark"] = (new[] { "hammer" }, 0.5f, 0f),
        ["Unit_Spawn"] = (new[] { "spawn" }, 0.6f, 0f),
        ["Age_Up"] = (new[] { "age_up" }, 1f, 0f),
        ["Tech_Done"] = (new[] { "tech_done" }, 0.8f, 0f),
        ["Deposit_Gold"] = (new[] { "coin" }, 0.6f, 0f),
        ["Deposit_Food"] = (new[] { "deposit" }, 0.6f, 0f),
        ["Deposit_Wood"] = (new[] { "deposit" }, 0.6f, 0f),
        ["Gather_Wood"] = (new[] { "gather_wood" }, 0.5f, 0f),
        ["Gather_Gold"] = (new[] { "gather_stone" }, 0.5f, 0f),
        ["Gather_Food"] = (new[] { "gather_food" }, 0.5f, 0f),
        ["Op_Add"] = (new[] { "op_cast" }, 0.8f, 0.1f),
        ["Op_Subtract"] = (new[] { "op_cast" }, 0.8f, -0.1f),
        ["Op_Multiply"] = (new[] { "op_cast" }, 0.9f, 0.2f),
        ["Op_Divide"] = (new[] { "op_cast" }, 0.9f, -0.2f),
        ["Op_Power"] = (new[] { "op_big" }, 1f, 0.05f),
        ["Op_Derivative"] = (new[] { "op_big" }, 0.9f, -0.1f),
        ["Op_Measure"] = (new[] { "op_measure" }, 0.8f, 0.05f),
        ["Lightning"] = (new[] { "thunder" }, 1f, 0f),
        ["Ping_Move"] = (new[] { "ping" }, 0.8f, 0.03f),
        ["Ping_Attack"] = (new[] { "ping" }, 0.9f, -0.1f),
        ["Ping_Gather"] = (new[] { "ping" }, 0.8f, 0.1f),
        ["Ping_Obelisk"] = (new[] { "ping" }, 0.8f, 0.2f),
    };
    private static readonly HashSet<string> CombatVfx = new HashSet<string>
        { "Hit_Flash", "Block_Spark", "Arrow_Impact", "Bolt_Impact", "Siege_Impact", "Death_Dust" };

    private static AudioService instance;
    private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    private readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
    private readonly List<AudioSource> voices = new List<AudioSource>();
    private AudioMixer mixer;
    private AudioMixerGroup music, sfx, ambience, ui;
    private AudioSource ui2D, stinger;
    private AudioSource[] beds = new AudioSource[2];
    private readonly Dictionary<string, AudioSource> amb = new Dictionary<string, AudioSource>();
    private int bed, voice;
    private string bedState = "";
    private string bedClip = "";
    private float lastCombat = -100f;
    private bool ended;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        instance = new GameObject("AudioService").AddComponent<AudioService>();
        DontDestroyOnLoad(instance.gameObject);
    }

    /// <summary>Called by <see cref="VfxPool.Play"/> once the fog check has passed.</summary>
    public static void OnVfx(string vfxName, Vector3 pos)
    {
        if (instance == null) return;
        if (CombatVfx.Contains(vfxName)) instance.lastCombat = Time.time;
        if (vfxName == "Age_Up") instance.PlayStinger("mus_ageup");
        if (Map.TryGetValue(vfxName, out var e)) instance.Play(e.clips, pos, e.vol, e.pitch);
    }

    public static void PlayUi(string clip, float vol, float pitch = 1f)
    {
        if (instance == null) return;
        var c = instance.Clip("SFX/" + clip);
        if (c == null) return;
        instance.ui2D.pitch = pitch;
        instance.ui2D.PlayOneShot(c, vol);
    }

    private void Awake()
    {
        mixer = Resources.Load<AudioMixer>("Audio/MasterMixer");
        if (mixer != null)
        {
            music = Group("Music"); sfx = Group("SFX"); ambience = Group("Ambience"); ui = Group("UI");
        }
        for (int i = 0; i < Voices; i++) voices.Add(Make("Voice" + i, sfx, true));
        ui2D = Make("UI", ui, false);
        stinger = Make("Stinger", music, false);
        for (int i = 0; i < beds.Length; i++) beds[i] = Make("Music" + i, music, false);
        foreach (var n in new[] { "amb_nature", "amb_rain", "amb_storm", "amb_heat" })
        {
            var s = Make(n, ambience, false);
            s.loop = true;
            s.clip = Clip("Ambience/" + n);
            amb[n] = s;
        }
    }

    private AudioMixerGroup Group(string n) => mixer.FindMatchingGroups("Master/" + n)[0];

    private AudioSource Make(string n, AudioMixerGroup g, bool spatial)
    {
        var s = new GameObject(n).AddComponent<AudioSource>();
        s.transform.SetParent(transform);
        s.playOnAwake = false;
        s.outputAudioMixerGroup = g;
        s.spatialBlend = spatial ? 1f : 0f;
        s.rolloffMode = AudioRolloffMode.Linear; // the camera hovers 10-40 m up, so near sounds need a wide inner radius
        s.minDistance = 30f;
        s.maxDistance = 120f;
        return s;
    }

    private AudioClip Clip(string path)
    {
        if (clips.TryGetValue(path, out var c)) return c;
        c = Resources.Load<AudioClip>("Audio/" + path);
        if (c == null) Debug.LogWarning($"[AudioService] Missing Resources/Audio/{path}");
        clips[path] = c; // a missing clip is cached as null so it warns once
        return c;
    }

    private void Play(string[] names, Vector3 pos, float vol, float pitchOffset)
    {
        string name = names[Random.Range(0, names.Length)];
        // Cheap flood guard: the same sound within 60 ms is one sound (a 30-unit volley is one clash, not 30 voices).
        if (lastPlayed.TryGetValue(name, out var t) && Time.unscaledTime - t < 0.06f) return;
        lastPlayed[name] = Time.unscaledTime;
        var clip = Clip("SFX/" + name);
        if (clip == null) return;
        var s = voices[voice];
        voice = (voice + 1) % voices.Count;
        s.transform.position = pos;
        s.pitch = 1f + pitchOffset + Random.Range(-0.08f, 0.08f);
        s.PlayOneShot(clip, vol);
    }

    private void PlayStinger(string name)
    {
        var clip = Clip("Music/" + name);
        if (clip == null) return;
        stinger.clip = clip;
        stinger.Play();
    }

    private void Update()
    {
        var net = RTSNetworkManager.Instance;
        bool inGame = net != null && net.lobbyState == NetworkLobbyState.InGame;
        var vic = GameVictoryManager.Instance;
        bool over = inGame && vic != null && vic.IsGameEnded;
        if (over && !ended)
        {
            var sel = SelectionManager.Instance;
            PlayStinger(sel != null && sel.playerTeam == vic.Winner ? "mus_victory" : "mus_defeat");
        }
        if (!inGame) lastCombat = -100f;
        ended = over;

        string state = over ? "" : !inGame ? "menu" : Time.time - lastCombat < CombatMemory ? "battle" : "peace";
        UpdateMusic(state);
        UpdateAmbience(inGame && !over);

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && EventSystem.current != null
            && EventSystem.current.IsPointerOverGameObject())
        {
            PlayUi("click", 0.7f);
        }
    }

    private void UpdateMusic(string state)
    {
        // Pick a new track when the state changes or the current one ends; the old bed fades out under it.
        if (state != bedState || (state != "" && !beds[bed].isPlaying))
        {
            bedState = state;
            if (state != "")
            {
                string next = Pick(state);
                bed = 1 - bed;
                beds[bed].clip = Clip("Music/" + next);
                beds[bed].volume = 0f;
                beds[bed].Play();
                bedClip = next;
            }
        }
        float duck = stinger.isPlaying ? 0.25f : 1f;
        for (int i = 0; i < beds.Length; i++)
        {
            float target = i == bed && bedState != "" ? duck : 0f;
            beds[i].volume = Mathf.MoveTowards(beds[i].volume, target, Time.unscaledDeltaTime / Crossfade);
            if (beds[i].volume == 0f && beds[i].isPlaying && i != bed) beds[i].Stop();
        }
    }

    private string Pick(string state)
    {
        string[] pool = state == "menu" ? new[] { "mus_menu" }
            : state == "battle" ? new[] { "mus_battle1", "mus_battle2" }
            : new[] { "mus_peace1", "mus_peace2" };
        string pick = pool[Random.Range(0, pool.Length)];
        return pool.Length > 1 && pick == bedClip ? pool[(System.Array.IndexOf(pool, pick) + 1) % pool.Length] : pick;
    }

    private void UpdateAmbience(bool inMatch)
    {
        var w = WeatherManager.Instance;
        var weather = !inMatch || w == null || w.IsTransitioning ? WeatherType.Clear : w.currentWeather;
        Bed("amb_nature", inMatch ? 0.5f : 0f);
        Bed("amb_rain", weather == WeatherType.Rain || weather == WeatherType.Storm ? 0.6f : 0f);
        Bed("amb_storm", weather == WeatherType.Storm ? 0.8f : 0f);
        Bed("amb_heat", weather == WeatherType.Heatwave ? 0.5f : 0f);
    }

    private void Bed(string n, float target)
    {
        if (!amb.TryGetValue(n, out var s) || s.clip == null) return;
        s.volume = Mathf.MoveTowards(s.volume, target, Time.unscaledDeltaTime / 1.5f);
        if (s.volume > 0f && !s.isPlaying) s.Play();
        else if (s.volume == 0f && s.isPlaying) s.Stop();
    }
}
