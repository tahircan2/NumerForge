using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.InputSystem;

/// <summary>
/// Local player settings (R2-03): PlayerPrefs-backed, applied at startup and on every change. Never networked,
/// so host and client choose independently.
/// </summary>
public static class GameSettings
{
    public static readonly string[] AaNames = { "Otomatik", "Kapalı", "FXAA", "SMAA", "MSAA 4x", "TAA" };
    public static readonly string[] ModeNames = { "Tam ekran pencere", "Özel tam ekran", "Pencere" };
    public static readonly int[] FrameCaps = { 0, 60, 120, 144, 165, 240 };
    public static readonly string[] Channels = { "Master", "Music", "SFX", "Ambience", "UI" };

    // Unity API calls cannot run when CommandBindingsPanel first touches this class from a field initializer.
    private static int? bootQuality;
    private static bool? bootVsync;
    private static readonly Dictionary<string, float> mixerBaseline = new Dictionary<string, float>();
    private static AudioMixer mixer;
    private static int lastQuality = -1, lastAa = -1;

    public static event System.Action Changed;

    // A PlayerPrefs read is a registry read on Windows (~8 µs) and per-unit HUD reads settings every frame. Every write in
    // this class ends in Apply(), which drops the cache; code that writes PlayerPrefs directly calls ReloadPrefs().
    private static readonly Dictionary<string, int?> intPrefs = new Dictionary<string, int?>();
    private static readonly Dictionary<string, float?> floatPrefs = new Dictionary<string, float?>();
    public static void ReloadPrefs() { intPrefs.Clear(); floatPrefs.Clear(); }
    private static int Int(string k, int d)
    {
        if (!intPrefs.TryGetValue(k, out var v)) { string key = "set." + k; intPrefs[k] = v = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key, d) : (int?)null; }
        return v ?? d;
    }
    private static float Flt(string k, float d)
    {
        if (!floatPrefs.TryGetValue(k, out var v)) { string key = "set." + k; floatPrefs[k] = v = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetFloat(key, d) : (float?)null; }
        return v ?? d;
    }

    private static void Store(string k, int v) { PlayerPrefs.SetInt("set." + k, v); Apply(); }
    private static void Store(string k, float v) { PlayerPrefs.SetFloat("set." + k, v); Apply(); }

    public static int Quality { get => Mathf.Clamp(Int("quality", bootQuality ??= DefaultQuality), 0, QualitySettings.names.Length - 1); set => Store("quality", value); }
    public static int Aa { get => Mathf.Clamp(Int("aa", 0), 0, AaNames.Length - 1); set => Store("aa", value); }
    public static bool VSync { get => Int("vsync", (bootVsync ??= QualitySettings.vSyncCount > 0) ? 1 : 0) == 1; set => Store("vsync", value ? 1 : 0); }
    public static int FrameCap { get => Int("fps", 0); set => Store("fps", value); }
    public static int WindowMode { get => Mathf.Clamp(Int("mode", 0), 0, ModeNames.Length - 1); set => Store("mode", value); }
    public static float UiScale { get => Mathf.Clamp(Flt("ui", 1f), 0.8f, 1.25f); set => Store("ui", value); }
    public static float CameraSpeed { get => Mathf.Clamp(Flt("cam", 1f), 0.5f, 2f); set => Store("cam", value); }
    public static float StepVolume { get => Mathf.Clamp01(Flt("step", 0.5f)); set => Store("step", value); } // march/footstep level; 0.5 = half the old loudness
    public static bool EdgeScroll { get => Int("edge", 0) == 1; set => Store("edge", value ? 1 : 0); }
    public static int MinimapSize { get => Mathf.Clamp(Int("minimapSize", 0), 0, 2); set => Store("minimapSize", Mathf.Clamp(value, 0, 2)); }
    public static bool StripAlways { get => Int("stripAlways", 0) == 1; set => Store("stripAlways", value ? 1 : 0); }
    public static bool ReducedMotion { get => Int("reduceMotion", 0) == 1; set => Store("reduceMotion", value ? 1 : 0); }
    public static float FogExplored { get => Mathf.Clamp(Flt("fogExplored", 0.52f), FogExploredMin, FogExploredMax); set => Store("fogExplored", value); }
    public const float FogExploredMin = 0.47f, FogExploredMax = 0.60f; // gain; measured ratio stays inside plan §4.1 0.45–0.60 (desaturation costs ~3%)
    public static bool ReducedAtmosphere { get => Int("atmo", 0) == 1; set => Store("atmo", value ? 1 : 0); }
    public static bool ColorblindMap { get => Int("colorblind", 0) == 1; set => Store("colorblind", value ? 1 : 0); }
    public static bool ReducedFlashes { get => Int("reduceFlashes", 0) == 1; set => Store("reduceFlashes", value ? 1 : 0); }
    public static int Language { get => Mathf.Clamp(Int("language",0),0,1); set { Store("language",Mathf.Clamp(value,0,1)); UiTheme.RefreshLanguage(); } }

    public static readonly Key[] CommandDefaults = { Key.Z, Key.X, Key.C, Key.R, Key.T, Key.Y, Key.G, Key.H, Key.V, Key.U, Key.I, Key.O, Key.P, Key.J,
        Key.L, Key.B, Key.K, Key.F }; // last four: formations (NAV-03b)
    private static Key[] commandKeys;
    public static int CommandBindingRevision { get; private set; }
    private static bool AllowedCommandKey(Key key) => CommandDefaults.Contains(key) || key == Key.N || key == Key.M || key == Key.Space;

    private static void LoadCommandKeys()
    {
        if (commandKeys != null) return;
        commandKeys = System.Array.ConvertAll(CommandDefaults, k => (Key)Int("key." + k, (int)k));
        if (commandKeys.Any(k => !AllowedCommandKey(k)) || commandKeys.Distinct().Count() != commandKeys.Length)
            commandKeys = (Key[])CommandDefaults.Clone();
    }

    public static Key CommandKey(Key original)
    {
        LoadCommandKeys();
        int index = System.Array.IndexOf(CommandDefaults, original);
        return index < 0 ? original : commandKeys[index];
    }
    public static bool IsCommandKey(Key key) { LoadCommandKeys(); return System.Array.IndexOf(commandKeys, key) >= 0; }
    public static string CommandKeyLabel(Key key) => key == Key.Space ? "SP" : key.ToString();

    // Shortcuts outside the command grid: the attack alert (F2; Shift+it cycles military buildings) and the army
    // select (Ctrl+A). Each keeps its own kind of key, so it can never collide with a command letter.
    public static Key AlertKey { get { var k = (Key)Int("key.alert", (int)Key.F2); return AllowedAlertKey(k) ? k : Key.F2; } }
    public static Key ArmyKey { get { var k = (Key)Int("key.army", (int)Key.A); return k >= Key.A && k <= Key.Z ? k : Key.A; } }
    private static bool AllowedAlertKey(Key k) => k == Key.F2 || (k >= Key.F6 && k <= Key.F12); // F1, F3–F5 have their own jobs

    /// <summary>Slot 0 binds the attack alert (F2, F6–F12), slot 1 the army select letter used with Ctrl.</summary>
    public static bool TryBindShortcut(int slot, Key key, out string reason)
    {
        reason = null;
        if (slot == 0 ? !AllowedAlertKey(key) : key < Key.A || key > Key.Z)
        {
            reason = UiText.Format(slot == 0 ? "keys.alert.invalid" : "keys.army.invalid");
            return false;
        }
        PlayerPrefs.SetInt(slot == 0 ? "set.key.alert" : "set.key.army", (int)key);
        CommandBindingRevision++;
        Apply();
        return true;
    }

    public static bool TryBindCommand(Key original, Key key, out string reason)
    {
        reason = null;
        int index = System.Array.IndexOf(CommandDefaults, original);
        if (index < 0 || !AllowedCommandKey(key)) { reason = "Bu tuş kamera veya genel komutlar için ayrılmış. Komut harfi ya da Space seç."; return false; }
        LoadCommandKeys();
        int other = System.Array.IndexOf(commandKeys, key);
        if (other == index) return true;
        if (other >= 0) commandKeys[other] = commandKeys[index]; // Swap preserves unique slots in one edit.
        commandKeys[index] = key;
        SaveCommandKeys();
        return true;
    }

    /// <summary>Every setting back to its default except the language and the command keys (the keys have their own reset).</summary>
    public static void ResetDefaults()
    {
        foreach (var k in new[] { "quality", "aa", "vsync", "fps", "mode", "resW", "resH", "ui", "cam", "step", "edge", "stripAlways",
            "minimapSize", "colorblind", "reduceMotion", "reduceFlashes", "atmo", "fogExplored" }) PlayerPrefs.DeleteKey("set." + k);
        foreach (var c in Channels) PlayerPrefs.DeleteKey("set.vol." + c);
        Apply();
    }

    public static void ResetCommandKeys()
    {
        commandKeys = (Key[])CommandDefaults.Clone();
        PlayerPrefs.DeleteKey("set.key.alert");
        PlayerPrefs.DeleteKey("set.key.army");
        SaveCommandKeys();
    }

    private static void SaveCommandKeys()
    {
        for (int i = 0; i < commandKeys.Length; i++) PlayerPrefs.SetInt("set.key." + CommandDefaults[i], (int)commandKeys[i]);
        CommandBindingRevision++;
        Apply();
    }

    // `-fps N` on the command line pins the frame cap (vsync off) for this run: reproduces mismatched host/client rates.
    private static readonly int LaunchFps = ParseLaunchFps();
    private static int ParseLaunchFps()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-fps" && int.TryParse(args[i + 1], out int fps)) return Mathf.Max(0, fps);
        return 0;
    }

    public static bool HasDisplay => PlayerPrefs.HasKey("set.resW");

    public static float Volume(string channel) => Mathf.Clamp01(Flt("vol." + channel, 1f));
    public static void SetVolume(string channel, float v) => Store("vol." + channel, Mathf.Clamp01(v));

    public static Vector2Int Resolution
    {
        get => new Vector2Int(Int("resW", Screen.width), Int("resH", Screen.height));
        set { PlayerPrefs.SetInt("set.resH", value.y); Store("resW", value.x); }
    }

    /// <summary>Stores every display setting at once and applies them in one pass (the settings panel's Uygula).</summary>
    public static void SetDisplay(Vector2Int res, int mode, int quality, int aa, bool vsync, int cap)
    {
        PlayerPrefs.SetInt("set.resW", res.x);
        PlayerPrefs.SetInt("set.resH", res.y);
        PlayerPrefs.SetInt("set.mode", mode);
        PlayerPrefs.SetInt("set.quality", quality);
        PlayerPrefs.SetInt("set.aa", aa);
        PlayerPrefs.SetInt("set.vsync", vsync ? 1 : 0);
        PlayerPrefs.SetInt("set.fps", cap);
        Apply();
    }

    public static List<Vector2Int> Resolutions()
    {
        var list = Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)).Distinct().ToList();
        var cur = Resolution;
        if (!list.Contains(cur)) list.Add(cur);
        list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        return list;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        bootQuality ??= DefaultQuality;
        bootVsync ??= QualitySettings.vSyncCount > 0;
        Apply();
        Application.focusChanged += _ => ApplyFrameRate();
    }

    // Unfocused (alt-tab) the match keeps running for the network, but an uncapped game would starve the desktop.
    private const int BackgroundFps = 30;

    // One pacing control at a time: vSync on paces to the display (no cap on top, it adds latency); vSync off caps just
    // under the refresh rate so a laptop GPU does not run flat out and G-Sync stays inside its range.
    public static int AutoFrameCap
    {
        get
        {
            int hz = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            return hz >= 33 ? hz - 3 : 60;
        }
    }

    private static void ApplyFrameRate()
    {
        bool vsync = VSync && LaunchFps == 0 && Application.isFocused;
        QualitySettings.vSyncCount = vsync ? 1 : 0;
        int fps = LaunchFps > 0 ? LaunchFps : vsync ? -1 : FrameCap > 0 ? FrameCap : AutoFrameCap;
        Application.targetFrameRate = Application.isFocused || LaunchFps > 0 ? fps : fps > 0 ? Mathf.Min(fps, BackgroundFps) : BackgroundFps;
    }

    public static void Apply()
    {
        ReloadPrefs();
        if (Quality != lastQuality || Aa != lastAa)
        {
            lastQuality = Quality;
            lastAa = Aa;
            QualitySettings.SetQualityLevel(Quality, true); // resets MSAA to the tier's value
            // An explicit mode overrides the tier. MSAA and a PPv2 AA mode never run together.
            if (Aa != 0) QualitySettings.antiAliasing = Aa == 4 ? 4 : 0;
            foreach (var q in Object.FindObjectsByType<QualityAntiAliasing>(FindObjectsInactive.Include)) q.Apply();
        }

        ApplyFrameRate();

        // Unity's launch resolution overrides stored display preferences for reproducible standalone tests.
        if (HasDisplay && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-screen-width") < 0)
        {
            var r = Resolution;
            var mode = WindowMode switch { 1 => FullScreenMode.ExclusiveFullScreen, 2 => FullScreenMode.Windowed, _ => FullScreenMode.FullScreenWindow };
            if (Screen.width != r.x || Screen.height != r.y || Screen.fullScreenMode != mode) Screen.SetResolution(r.x, r.y, mode);
        }

        ApplyAudio();
        UiTheme.RefreshScalers();
        Changed?.Invoke();
    }

    private static void ApplyAudio()
    {
        AudioListener.volume = Volume("Master");
        if (mixer == null) mixer = Resources.Load<AudioMixer>("Audio/MasterMixer");
        if (mixer == null) return;
        foreach (var ch in Channels.Skip(1))
        {
            string p = ch + "Vol";
            if (!mixerBaseline.ContainsKey(p) && mixer.GetFloat(p, out float b)) mixerBaseline[p] = b;
            if (!mixerBaseline.TryGetValue(p, out float baseDb)) continue;
            float v = Volume(ch);
            mixer.SetFloat(p, v <= 0.0001f ? -80f : baseDb + 20f * Mathf.Log10(v));
        }
    }

    // G3: first run picks the tier by video memory (a 4 GB laptop GPU lands on High, never Ultra); the player's choice
    // is stored after that. Integrated GPUs report little dedicated memory and land on Low.
    private static int DefaultQuality
    {
        get
        {
            int mb = SystemInfo.graphicsMemorySize;
            return Mathf.Min(mb >= 7000 ? 4 : mb >= 3500 ? 3 : mb >= 1800 ? 2 : 1, QualitySettings.names.Length - 1);
        }
    }

    // The tier's own AA when the player leaves it on Otomatik. SMAA from Medium up: TAA smears small moving units.
    public static PostProcessLayer.Antialiasing TierAa(int level) => level switch
    {
        0 => PostProcessLayer.Antialiasing.None,
        1 => PostProcessLayer.Antialiasing.FastApproximateAntialiasing,
        _ => PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing,
    };

    public static string AaLabel => AaLabelFor(Aa, Quality);
    public static string AaLabelFor(int aa, int quality) => aa != 0 ? AaNames[aa] : "Otomatik (" + TierAa(quality) switch
    {
        PostProcessLayer.Antialiasing.FastApproximateAntialiasing => "FXAA",
        PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing => "SMAA",
        _ => "Kapalı",
    } + ")";

    /// <summary>PPv2 AA mode for the current settings (used by <see cref="QualityAntiAliasing"/>).</summary>
    public static PostProcessLayer.Antialiasing? PostAa() => Aa switch
    {
        0 => null,
        2 => PostProcessLayer.Antialiasing.FastApproximateAntialiasing,
        3 => PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing,
        5 => PostProcessLayer.Antialiasing.TemporalAntialiasing,
        _ => PostProcessLayer.Antialiasing.None,
    };
}
