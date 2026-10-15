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
    private const float Crossfade = 2f;
    private const int StepVoices = 10;
    private const float StepRadius = 45f;
    private const int StepsPerFrame = 3, GrassVariants = 6;

    // vfx name -> (clips picked at random, volume, pitch spread). Pitch spread keeps repeats from sounding machine-gunned.
    private static readonly Dictionary<string, (string[] clips, float vol, float pitch)> Map = new Dictionary<string, (string[], float, float)>
    {
        ["Hit_Flash"] = (new[] { "sword_hit", "blunt_hit", "sword_cut1", "sword_cut2", "sword_cut3", "wood_hit1", "wood_hit2", "wood_hit3" }, 0.8f, 0f),
        ["Swing"] = (new[] { "swing" }, 0.45f, 0.08f),
        ["Block_Spark"] = (new[] { "metal_hit" }, 0.7f, 0f),
        ["Arrow"] = (new[] { "arrow_shot" }, 0.5f, 0f),
        ["Arrow_Impact"] = (new[] { "arrow_hit" }, 0.7f, 0f),
        ["Bolt"] = (new[] { "bolt_shot" }, 0.6f, 0f),
        ["Bolt_Impact"] = (new[] { "metal_hit" }, 0.5f, 0f),
        ["Siege"] = (new[] { "siege_fire" }, 0.9f, 0f),
        ["Siege_Impact"] = (new[] { "boom", "boom_heavy" }, 1f, 0f),
        ["Death_Dust"] = (new[] { "death" }, 0.7f, 0f),
        ["Building_Collapse"] = (new[] { "collapse" }, 1f, 0f),
        ["Building_Complete"] = (new[] { "build_done" }, 0.8f, 0f),
        ["Construction_Dust"] = (new[] { "build_start" }, 0.8f, 0f),
        ["Hammer_Spark"] = (new[] { "hammer" }, 0.8f, 0f),
        ["Unit_Spawn"] = (new[] { "spawn" }, 0.6f, 0f),
        ["Age_Up"] = (new[] { "age_up" }, 1f, 0f),
        ["Tech_Done"] = (new[] { "tech_done" }, 0.8f, 0f),
        ["Deposit_Gold"] = (new[] { "coin" }, 0.8f, 0f),
        ["Deposit_Food"] = (new[] { "deposit" }, 0.8f, 0f),
        ["Deposit_Wood"] = (new[] { "deposit" }, 0.8f, 0f),
        ["Gather_Wood"] = (new[] { "gather_wood" }, 0.8f, 0f),
        ["Gather_Gold"] = (new[] { "gather_stone" }, 0.8f, 0f),
        ["Gather_Food"] = (new[] { "gather_food" }, 0.8f, 0f),
        ["Op_Add"] = (new[] { "op_cast" }, 0.8f, 0.1f),
        ["Op_Subtract"] = (new[] { "op_cast" }, 0.8f, -0.1f),
        ["Op_Multiply"] = (new[] { "op_cast" }, 0.9f, 0.2f),
        ["Op_Divide"] = (new[] { "op_cast" }, 0.9f, -0.2f),
        ["Op_Power"] = (new[] { "op_big" }, 1f, 0.05f),
        ["Op_Derivative"] = (new[] { "op_big" }, 0.9f, -0.1f),
        ["Op_Measure"] = (new[] { "op_measure" }, 0.8f, 0.05f),
        ["Thunder"] = (new[] { "thunder" }, 1f, 0f), // played by WeatherVfx after the light-to-sound delay
        ["Ping_Move"] = (new[] { "ping" }, 0.8f, 0.03f),
        ["Ping_Attack"] = (new[] { "ping" }, 0.9f, -0.1f),
        ["Ping_Gather"] = (new[] { "ping" }, 0.8f, 0.1f),
        ["Ping_Obelisk"] = (new[] { "ping" }, 0.8f, 0.2f),
    };
    private static readonly HashSet<string> CombatVfx = new HashSet<string>
        { "Hit_Flash", "Block_Spark", "Arrow_Impact", "Bolt_Impact", "Siege_Impact", "Death_Dust" };
    // Workers' hammering/chopping/mining is background texture: heard only when the view is close on the people doing it.
    private static readonly HashSet<string> WorkVfx = new HashSet<string>
        { "Gather_Wood", "Gather_Gold", "Gather_Food", "Hammer_Spark", "Construction_Dust", "Deposit_Gold", "Deposit_Food", "Deposit_Wood" };
    // Player feedback (commands, spawns, ages, weather) is never attenuated by where the camera looks.
    private static readonly HashSet<string> FeedbackVfx = new HashSet<string>
        { "Building_Complete", "Unit_Spawn", "Age_Up", "Tech_Done", "Thunder", "Ping_Move", "Ping_Attack", "Ping_Gather", "Ping_Obelisk",
          "Op_Add", "Op_Subtract", "Op_Multiply", "Op_Divide", "Op_Power", "Op_Derivative", "Op_Measure" };

    private const float WorkZoomStart = 0.15f;   // zoom-in below this gets only the faint floor gain
    private const float WorkMinGain = 0.35f;     // work sounds at full zoom-out, relative to full zoom-in
    private const float WorkMinGap = 0.15f;      // seconds between any two work sounds
    private const float WorldMinZoomGain = 0.45f; // combat/world sounds at full zoom-out, relative to full zoom-in
    // A battle is a run of visible blows, not one stray arrow: BattleHits combat events within BattleWindow seconds start
    // it, BattleCalm seconds without one end it. The horn marks a new battle at most once per HornGap.
    private const int BattleHits = 6;
    private const float BattleWindow = 4f, BattleCalm = 12f, HornGap = 60f;

    private static AudioService instance;
    private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    private readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
    private readonly List<AudioSource> voices = new List<AudioSource>();
    private AudioMixer mixer;
    private AudioMixerGroup music, sfx, ambience, ui;
    private AudioSource ui2D, stinger, voiceLine;
    private AudioClip lastVoice;
    private readonly Dictionary<string, AudioClip[]> voiceBanks = new Dictionary<string, AudioClip[]>();
    private readonly Dictionary<string, float> voiceGate = new Dictionary<string, float>();
    private AudioSource[] beds = new AudioSource[2];
    private readonly Dictionary<string, AudioSource> amb = new Dictionary<string, AudioSource>();
    private int bed, voice, deathFrame = -1;
    private readonly List<AudioSource> stepVoices = new List<AudioSource>();
    private readonly List<Unit> staleUnits = new List<Unit>();
    private AudioSource river;
    private readonly AudioSource[] fires = new AudioSource[2];
    private AudioLowPassFilter pauseFilter;
    private float quiet = 1f;
    private float crowdVolume = 0.4f;
    private string bedState = "";
    private string bedClip = "";
    private float lastCombat = -100f, lastWork = -100f, lastHorn = -100f;
    private readonly Queue<float> blows = new Queue<float>();
    private bool ended, battle, battleBed;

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
        if (CombatVfx.Contains(vfxName)) { instance.lastCombat = Time.time; instance.blows.Enqueue(Time.time); }
        if (vfxName == "Death_Dust" && instance.deathFrame == Time.frameCount) return;
        if (vfxName == "Age_Up") instance.PlayStinger("mus_ageup");
        if (Map.TryGetValue(vfxName, out var e)) instance.Play(vfxName, e.clips, pos, e.vol, e.pitch);
    }

    /// <summary>
    /// Weapon whoosh, scheduled on the audio clock so its peak (~0.09 s into the clip) falls just before the blow lands
    /// <paramref name="untilImpact"/> seconds from now. Same fog and view rules as the hit it precedes.
    /// </summary>
    public static void PlaySwing(Vector3 pos, float untilImpact)
    {
        if (instance == null || !VfxPool.Visible(pos)) return;
        var e = Map["Swing"];
        instance.Play("Swing", e.clips, pos, e.vol, e.pitch, Mathf.Max(0f, untilImpact - 0.12f));
    }

    public static void PlayUi(string clip, float vol, float pitch = 1f)
    {
        if (instance == null) return;
        var c = instance.Clip("SFX/" + clip);
        if (c == null) return;
        instance.ui2D.pitch = pitch;
        instance.ui2D.PlayOneShot(c, vol);
    }

    /// <summary>
    /// Unit acknowledgement ("Select", "Move", "Attack", "Gather") or building select sound (<c>Select</c> under a
    /// <see cref="BuildingType"/> name). Clips are optional files <c>Resources/Audio/Voice/{UnitType|BuildingType}/{Kind}*</c>, falling back to <c>Voice/Any</c>; no clips, no sound.
    /// One voice line at a time, never the same clip twice in a row.
    /// </summary>
    public static void PlayVoice(string unit, string kind, bool anyFallback = true)
    {
        if (instance == null) return;
        var bank = instance.VoiceBank(unit, kind, anyFallback);
        if (bank.Length == 0 && kind == "Gather") bank = instance.VoiceBank(unit, "Move", anyFallback);
        if (bank.Length == 0) return;
        // A voice line is an answer, not a click sound: spaced per kind, and a command line never cuts one still playing.
        float now = Time.unscaledTime;
        if (instance.voiceGate.TryGetValue(kind, out float until) && now < until) return;
        if (kind != "Select" && instance.voiceLine.isPlaying) return;
        instance.voiceGate[kind] = now + (kind == "Select" ? 1f : kind == "Gather" ? 5f : kind == "UnderAttack" ? 0f : 3f);
        var clip = bank[Random.Range(0, bank.Length)];
        if (bank.Length > 1 && clip == instance.lastVoice) clip = bank[(System.Array.IndexOf(bank, clip) + 1) % bank.Length];
        instance.lastVoice = clip;
        var s = instance.voiceLine;
        s.clip = clip;
        s.volume = 0.9f * instance.quiet;
        s.Play();
    }

    /// <summary>
    /// Optional per-type death cry (<c>Voice/{UnitType}/Death*</c>), heard under the same fog and view rules as the
    /// generic death sound, which it replaces. No clip, no change.
    /// </summary>
    public static void PlayDeath(string unit, Vector3 pos)
    {
        if (instance == null) return;
        var bank = instance.VoiceBank(unit, "Death");
        var sel = SelectionManager.Instance;
        if (bank.Length == 0 || sel == null || !LookPoint(out var look)) return;
        if (Flat(pos, look) > SfxRadius || !VisibilityService.IsEnemyVisible(sel.playerTeam, pos)) return;
        instance.deathFrame = Time.frameCount;
        var s = instance.voices[instance.voice];
        instance.voice = (instance.voice + 1) % instance.voices.Count;
        s.transform.position = pos;
        s.pitch = 1f + Random.Range(-0.08f, 0.08f);
        s.clip = bank[Random.Range(0, bank.Length)];
        s.volume = 0.8f * Mathf.Lerp(WorldMinZoomGain, 1f, ZoomIn());
        s.Play();
    }

    private AudioClip[] VoiceBank(string unit, string kind, bool anyFallback = true)
    {
        string key = unit + "/" + kind + (anyFallback ? "" : "!");
        if (voiceBanks.TryGetValue(key, out var bank)) return bank;
        bank = LoadVoices(unit, kind);
        if (bank.Length == 0 && anyFallback) bank = LoadVoices("Any", kind);
        voiceBanks[key] = bank;
        return bank;
    }

    private static AudioClip[] LoadVoices(string folder, string kind)
    {
        var list = new List<AudioClip>();
        foreach (var c in Resources.LoadAll<AudioClip>("Audio/Voice/" + folder))
            if (c.name.StartsWith(kind, System.StringComparison.OrdinalIgnoreCase)) list.Add(c);
        return list.ToArray();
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
        voiceLine = Make("VoiceLine", sfx, false);
        for (int i = 0; i < beds.Length; i++) beds[i] = Make("Music" + i, music, false);
        battleBed = Resources.Load<AudioClip>("Audio/Music/mus_battle") != null;   // optional: without it the match bed plays on
        for (int i = 0; i < StepVoices; i++) stepVoices.Add(Make("Step" + i, sfx, true));
        river = Make("amb_river", ambience, true);
        river.loop = true;
        river.clip = Clip("Ambience/amb_river");
        river.minDistance = 10f;
        river.maxDistance = 60f;
        for (int i = 0; i < fires.Length; i++)
        {
            fires[i] = Make("amb_fire" + i, ambience, true);
            fires[i].loop = true;
            fires[i].clip = Clip("Ambience/amb_fire");
            fires[i].minDistance = 3f;
            fires[i].maxDistance = 25f;
        }
        foreach (var n in new[] { "amb_nature", "amb_rain", "amb_storm", "amb_heat", "amb_wind", "amb_forest" })
        {
            var s = Make(n, ambience, false);
            s.loop = true;
            s.clip = Clip("Ambience/" + n);
            amb[n] = s;
        }
        // Optional battle crowd loop: absent file, silent layer (no warning).
        var crowd = Resources.Load<AudioClip>("Audio/Ambience/amb_battle");
        if (crowd != null)
        {
            var s = Make("amb_battle", ambience, false);
            s.loop = true;
            s.clip = crowd;
            amb["amb_battle"] = s;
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

    private const float SfxRadius = 70f;

    // 0 = camera at its highest, 1 = at its closest. Sound follows attention: the closer the view, the more of the world is heard.
    private static float ZoomIn()
    {
        var rig = RTSCameraController.Instance;
        var cam = Camera.main;
        if (rig == null || cam == null) return 1f;
        return 1f - Mathf.InverseLerp(rig.minHeight, rig.maxHeight, cam.transform.position.y);
    }

    // GLSL smoothstep(edge0, edge1, x). Mathf.SmoothStep's third argument is a 0..1 ratio, not a position between two edges.
    private static float Edge(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    private static float Flat(Vector3 a, Vector3 b) => Mathf.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));

    private void Play(string vfxName, string[] names, Vector3 pos, float vol, float pitchOffset, float delay = 0f)
    {
        // World sounds only count when the local player can see the spot and it is near the view; an enemy building
        // site across the map must not be heard.
        var sel = SelectionManager.Instance;
        float gain = 1f;
        bool work = WorkVfx.Contains(vfxName);
        if (sel != null && LookPoint(out var look))
        {
            if ((pos - look).sqrMagnitude > SfxRadius * SfxRadius || !VisibilityService.IsEnemyVisible(sel.playerTeam, pos)) return;
            if (!FeedbackVfx.Contains(vfxName))
            {
                float zoom = ZoomIn(), d = Flat(pos, look);
                if (work)
                {
                    // Faint when zoomed out, swelling as the view closes in on the worker; only the middle of the view is heard.
                    float r = Mathf.Lerp(24f, 44f, zoom);
                    gain = Mathf.Lerp(WorkMinGain, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WorkZoomStart, 1f, zoom)))
                        * (1f - Edge(r * 0.4f, r, d));
                    if (gain < 0.03f) return;
                }
                else
                {
                    gain = Mathf.Lerp(WorldMinZoomGain, 1f, zoom) * Mathf.Lerp(1f, 0.4f, Edge(SfxRadius * 0.2f, SfxRadius, d));
                }
            }
        }
        string name = names[Random.Range(0, names.Length)];
        // Cheap flood guard: the same sound within 60 ms is one sound (a 30-unit volley is one clash, not 30 voices).
        // Work sounds additionally share one gap so a crowd of workers is a few taps, not a wall.
        if (lastPlayed.TryGetValue(name, out var t) && Time.unscaledTime - t < 0.06f) return;
        if (work && Time.unscaledTime - lastWork < WorkMinGap) return;
        lastPlayed[name] = Time.unscaledTime;
        if (work) lastWork = Time.unscaledTime;
        vol *= gain;
        var clip = Clip("SFX/" + name);
        if (clip == null) return;
        var s = voices[voice];
        voice = (voice + 1) % voices.Count;
        s.transform.position = pos;
        s.pitch = 1f + pitchOffset + Random.Range(-0.08f, 0.08f);
        s.clip = clip;
        s.volume = vol;
        // One playing clip per pooled source: PlayOneShot could accumulate unbounded overlapping voices.
        if (delay > 0f) s.PlayScheduled(AudioSettings.dspTime + delay); else s.Play();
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
        UpdateBattle(inGame && !over);

        string state = over ? "" : !inGame ? "menu" : battle ? "battle" : "game";
        UpdateMusic(state);
        UpdateAmbience(inGame && !over);
        UpdateRiver(inGame && !over);
        UpdateFires(inGame && !over);
        UpdatePauseFilter();
        quiet = Mathf.MoveTowards(quiet, over ? 0.3f : 1f, Time.unscaledDeltaTime / 1.5f); // result screen: world sound ducks under the stinger
        if (inGame && !over) UpdateSteps();

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && EventSystem.current != null
            && EventSystem.current.IsPointerOverGameObject())
        {
            PlayUi("click", 0.7f);
        }
    }

    // lastCombat/blows are stamped only by fights the local player can see (VfxPool's fog check), so the music never
    // reveals a hidden battle.
    private void UpdateBattle(bool inMatch)
    {
        while (blows.Count > 0 && Time.time - blows.Peek() > BattleWindow) blows.Dequeue();
        bool was = battle;
        battle = inMatch && (battle ? Time.time - lastCombat < BattleCalm : blows.Count >= BattleHits);
        if (battle && !was && Time.time - lastHorn > HornGap)
        {
            lastHorn = Time.time;
            PlayStinger("mus_battle_start");
        }
    }

    private void UpdateMusic(string state)
    {
        // Pick a new track when the state changes or the current one ends; the old bed fades out under it. A state with
        // the same track (battle without a battle bed) keeps the bed playing instead of restarting it.
        if (state != bedState || (state != "" && !beds[bed].isPlaying))
        {
            bedState = state;
            if (state != "" && (Pick(state) != bedClip || !beds[bed].isPlaying))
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
        return state == "menu" ? "mus_menu" : state == "battle" && battleBed ? "mus_battle" : "mus_game";
    }

    private void UpdateAmbience(bool inMatch)
    {
        var w = WeatherManager.Instance;
        var weather = !inMatch || w == null || w.IsTransitioning ? WeatherType.Clear : w.currentWeather;
        Bed("amb_nature", inMatch ? 0.5f : 0f);
        Bed("amb_wind", !inMatch ? 0f : weather == WeatherType.Storm ? 0.7f : weather == WeatherType.Rain ? 0.25f : 0.12f);
        Bed("amb_forest", inMatch && NearMapEdge() ? 0.5f : 0f);
        // Full inside the weather zone (where the view looks), muffled outside it.
        var zone = Shader.GetGlobalVector("_WetZone");
        bool inZone = LookPoint(out var look) && Mathf.Abs(look.x - zone.x) <= zone.z && Mathf.Abs(look.z - zone.y) <= zone.w;
        Bed("amb_rain", weather == WeatherType.Rain || weather == WeatherType.Storm ? (inZone ? 0.6f : 0.2f) : 0f);
        Bed("amb_storm", weather == WeatherType.Storm ? 0.8f : 0f);
        Bed("amb_heat", weather == WeatherType.Heatwave ? 0.5f : 0f);
        // lastCombat is stamped only by fought-over spots the player can see, so this never reveals hidden fighting.
        Bed("amb_battle", inMatch && Time.time - lastCombat < 4f ? Mathf.Lerp(0.3f, 0.7f, ZoomIn()) : 0f);
    }

    private void Bed(string n, float target)
    {
        if (!amb.TryGetValue(n, out var s) || s.clip == null) return;
        s.volume = Mathf.MoveTowards(s.volume, target * quiet, Time.unscaledDeltaTime / 1.5f);
        if (s.volume > 0f && !s.isPlaying) s.Play();
        else if (s.volume == 0f && s.isPlaying) s.Stop();
    }

    // Ground point under the screen centre: where the player is looking, so sound follows the view, not the hovering camera.
    private static bool LookPoint(out Vector3 p)
    {
        p = default;
        var cam = Camera.main;
        if (cam == null) return false;
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (Mathf.Abs(ray.direction.y) < 0.01f) return false;
        p = ray.origin + ray.direction * (-ray.origin.y / ray.direction.y);
        return true;
    }

    // The forest belt rings the map edge, so birds play when the view is within EdgeBand of the camera bounds.
    private static bool NearMapEdge()
    {
        var cam = RTSCameraController.Instance;
        if (cam == null || !LookPoint(out var p)) return false;
        const float EdgeBand = 14f;
        return p.x - cam.minBounds.x < EdgeBand || cam.maxBounds.x - p.x < EdgeBand
            || p.z - cam.minBounds.y < EdgeBand || cam.maxBounds.y - p.z < EdgeBand;
    }

    // Fire loops sit on the two lit torches nearest the view; TorchLight only lights while its flame is drawn (fog-gated).
    private void UpdateFires(bool inMatch)
    {
        Vector3 lp = default;
        bool look = inMatch && LookPoint(out lp);
        TorchLight a = null, b = null;
        float da = StepRadius * StepRadius, db = da;
        if (look)
        {
            foreach (var t in TorchLight.Lit)
            {
                float d = (t.transform.position - lp).sqrMagnitude;
                if (d < da) { b = a; db = da; a = t; da = d; }
                else if (d < db) { b = t; db = d; }
            }
        }
        for (int i = 0; i < fires.Length; i++)
        {
            var t = i == 0 ? a : b;
            var s = fires[i];
            if (s == null) continue; // source destroyed or never built (Awake aborted / hot reload)
            if (t != null) s.transform.position = t.transform.position;
            s.volume = Mathf.MoveTowards(s.volume, t != null ? 0.4f * quiet * Mathf.Lerp(0.45f, 1f, ZoomIn()) : 0f, Time.unscaledDeltaTime / 1f);
            if (s.volume > 0f && !s.isPlaying) s.Play();
            else if (s.volume == 0f && s.isPlaying) s.Stop();
        }
    }

    // ESC menu muffles the world (the mixer's exposed volumes belong to the settings screen, so this is a listener filter).
    private void UpdatePauseFilter()
    {
        if (pauseFilter == null)
        {
            var l = FindAnyObjectByType<AudioListener>();
            if (l == null) return;
            if (!l.TryGetComponent(out pauseFilter)) pauseFilter = l.gameObject.AddComponent<AudioLowPassFilter>(); // not `??`: bypasses Unity's null check
        }
        float target = EscMenuUI.IsOpen ? 700f : 22000f;
        pauseFilter.cutoffFrequency = Mathf.MoveTowards(pauseFilter.cutoffFrequency, target, Time.unscaledDeltaTime * 60000f);
        pauseFilter.enabled = pauseFilter.cutoffFrequency < 21999f;
    }

    // One looping source parked on the river point nearest the view; no river on the map means silence.
    private void UpdateRiver(bool inMatch)
    {
        Vector3 look = default;
        float z = 0f;
        bool on = inMatch && river.clip != null && LookPoint(out look)
            && MapVisualBuilder.TryGetRiverCenterlineWorldZ(look.x, out z);
        if (on) river.transform.position = new Vector3(look.x, 0f, z);
        river.volume = Mathf.MoveTowards(river.volume, on ? 0.5f * quiet : 0f, Time.unscaledDeltaTime / 1.5f);
        if (river.volume > 0f && !river.isPlaying) river.Play();
        else if (river.volume == 0f && river.isPlaying) river.Stop();
    }

    // A footstep sounds the frame a foot comes down: each foot (hoof) of a walking unit near the view is tracked against
    // the unit's ground; it "lands" when it drops back into the lowest fifth of its own swing. Animation, not distance,
    // decides when, so steps stay on the feet at any speed. Voices are a fixed pool; when all are busy a step is dropped.
    private sealed class Gait
    {
        public Transform[] feet; public float[] low, high; public bool[] lifted; public bool hoof;
    }
    private readonly Dictionary<Unit, Gait> gaits = new Dictionary<Unit, Gait>();
    private static readonly int SpeedParam = Animator.StringToHash("Speed");

    private static Gait GaitOf(Unit u)
    {
        Animator mount = u.MountAnimator, rig = u.RigAnimator;
        Transform[] feet;
        if (mount != null)
        {
            var list = new List<Transform>();
            foreach (var t in mount.GetComponentsInChildren<Transform>())
                if (t.name == "FrontFoot.L" || t.name == "FrontFoot.R" || t.name == "BackFoot.L" || t.name == "BackFoot.R") list.Add(t);
            feet = list.ToArray();
        }
        else if (rig != null && rig.isHuman) feet = new[] { rig.GetBoneTransform(HumanBodyBones.LeftFoot), rig.GetBoneTransform(HumanBodyBones.RightFoot) };
        else return null;   // the siege rolls
        if (feet.Length == 0 || System.Array.IndexOf(feet, null) >= 0) return null;
        return new Gait { feet = feet, low = new float[feet.Length], high = new float[feet.Length], lifted = new bool[feet.Length], hoof = mount != null };
    }

    private void UpdateSteps()
    {
        var sel = SelectionManager.Instance;
        if (sel == null || !LookPoint(out var look)) return;
        var w = WeatherManager.Instance;
        bool wet = w != null && !w.IsTransitioning && (w.currentWeather == WeatherType.Rain || w.currentWeather == WeatherType.Storm);
        int walkers = 0, played = 0;
        float stepRadius = Mathf.Lerp(StepRadius * 0.45f, StepRadius, ZoomIn()); // zoomed out, only the middle of the view is heard
        float relax = Time.deltaTime * 0.1f;   // faster, the low edge creeps up during a swing and the step sounds early
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null) continue;
            Vector3 pos = u.transform.position;
            if (u.IsDead || u.IsGarrisoned || (pos - look).sqrMagnitude > stepRadius * stepRadius
                || (u.teamId != sel.playerTeam && !VisibilityService.IsEnemyVisible(sel.playerTeam, pos)))
            {
                gaits.Remove(u);
                continue;
            }
            Animator drive = u.MountAnimator != null ? u.MountAnimator : u.RigAnimator;
            if (drive == null || drive.GetFloat(SpeedParam) < 0.2f) { gaits.Remove(u); continue; }
            if (!gaits.TryGetValue(u, out var g))
            {
                g = GaitOf(u);
                if (g == null) continue;
                gaits[u] = g;
                for (int i = 0; i < g.feet.Length; i++) g.low[i] = g.high[i] = g.feet[i].position.y - pos.y;
                continue;
            }
            walkers++;
            for (int i = 0; i < g.feet.Length; i++)
            {
                float h = g.feet[i].position.y - pos.y;
                // the swing range adapts to the clip and the ground; it relaxes slowly so a slope does not freeze it
                g.low[i] = Mathf.Min(g.low[i] + relax * (g.high[i] - g.low[i]), h);
                g.high[i] = Mathf.Max(g.high[i] - relax * (g.high[i] - g.low[i]), h);
                float range = g.high[i] - g.low[i];
                if (range < 0.04f) continue;
                if (g.lifted[i] && h < g.low[i] + range * 0.1f)
                {
                    g.lifted[i] = false;
                    if (played >= StepsPerFrame) continue;
                    played++;
                    Vector3 at = g.feet[i].position;
                    string surface = BridgeCrossing.TryGetBridgeSurfaceY(at, out _) ? "wood"
                        : w != null && w.IsInWeatherZone(at) ? (wet ? "mud" : "dirt") : "grass";
                    PlayStep($"SFX/step_{(g.hoof ? "hoof" : surface)}{Random.Range(1, !g.hoof && surface == "grass" ? GrassVariants + 1 : 4)}", at, g.hoof ? 0.55f : 1f);
                }
                else if (!g.lifted[i] && h > g.low[i] + range * 0.5f) g.lifted[i] = true;
            }
        }
        crowdVolume = 0.4f / Mathf.Sqrt(Mathf.Max(1f, walkers / 3f)) * Mathf.Lerp(0.3f, 1f, ZoomIn());
        if (gaits.Count > FogOfWarManager.RegisteredUnits.Count + 16)
        {
            staleUnits.Clear();
            foreach (var k in gaits.Keys) if (k == null || k.IsDead) staleUnits.Add(k);
            foreach (var k in staleUnits) gaits.Remove(k);
        }
    }

    private void PlayStep(string path, Vector3 pos, float gain)
    {
        var clip = Clip(path);
        if (clip == null) return;
        foreach (var s in stepVoices)
        {
            if (s.isPlaying) continue;
            s.transform.position = pos;
            s.pitch = Random.Range(0.9f, 1.1f);
            s.clip = clip;
            s.volume = crowdVolume * gain * GameSettings.StepVolume;
            s.Play();
            return;
        }
    }
}
