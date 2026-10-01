using System;
using UnityEngine;

public enum WeatherType
{
    Clear,
    Rain,
    Storm,
    Heatwave
}

/// <summary>
/// WeatherManager — Simulates dynamic environmental weather in the contested center zone.
/// Affects unit movement speed, combat range, and visual ambiance (Section 8 & Section 42).
/// </summary>
public class WeatherManager : MonoBehaviour
{
    private static WeatherManager instance;
    public static WeatherManager Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<WeatherManager>();
            return instance;
        }
        private set => instance = value;
    }

    [Header("Current State")]
    public WeatherType currentWeather = WeatherType.Clear;
    public WeatherType nextWeather = WeatherType.Rain;
    // False on a client whose host snapshot withholds the forecast ("Unknown": no Observatory).
    public bool NextWeatherKnown { get; private set; } = true;
    public float timerRemaining;

    private float elapsed;
    private int cycleIndex = -1;
    private System.Random accuracyRng;

    public event Action<WeatherType> OnWeatherChanged;

    private Light sunLight;
    private Color defaultSunColor = Color.white;
    private float defaultSunIntensity = 1.2f;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    private void Start()
    {
        sunLight = FindAnyObjectByType<Light>();
        if (sunLight != null)
        {
            defaultSunColor = sunLight.color;
            defaultSunIntensity = sunLight.intensity;
        }
        ApplyWeatherAmbiance();
        gameObject.AddComponent<WeatherVfx>();
        gameObject.AddComponent<WindController>();
    }

    private void Update()
    {
        // Clients take weather from the host snapshot; nobody advances it before the match starts.
        var net = RTSNetworkManager.Instance;
        if (net != null && (!net.IsHostAuthority || net.lobbyState != NetworkLobbyState.InGame)) return;
        var context = GridManager.Instance != null ? GridManager.Instance.Context : null;
        if (context == null) return;

        elapsed += Time.deltaTime;
        float cycle = CycleSeconds;
        int index = Mathf.FloorToInt(elapsed / cycle);
        timerRemaining = cycle * (index + 1) - elapsed;
        if (index == cycleIndex) return;

        cycleIndex = index;
        accuracyRng ??= new System.Random((int)context.WeatherSeed);
        currentWeather = WeatherForCycle(context.WeatherSeed, index);
        nextWeather = WeatherForCycle(context.WeatherSeed, index + 1);
        ApplyWeatherAmbiance();
        OnWeatherChanged?.Invoke(currentWeather);
        Debug.Log($"[WeatherManager] Cycle {index}: {currentWeather}, next {nextWeather}");
    }

    private static float CycleSeconds =>
        GameData.Constants.weatherDurationSeconds + GameData.Constants.weatherTransitionSeconds;

    /// <summary>Last weatherTransitionSeconds of a cycle (and before the first): the zone behaves as Clear.</summary>
    public bool IsTransitioning => timerRemaining <= GameData.Constants.weatherTransitionSeconds;

    // murmur3 finalizer: FNV over "Cycle"+index barely mixes a trailing digit and yields a fixed rotation.
    public static WeatherType WeatherForCycle(uint weatherSeed, int index)
    {
        uint h = weatherSeed ^ ((uint)index * 0x9E3779B9u);
        h ^= h >> 16; h *= 0x85EBCA6Bu;
        h ^= h >> 13; h *= 0xC2B2AE35u;
        h ^= h >> 16;
        return (WeatherType)(h % 4);
    }

    public void SyncFromHost(string hostWeather, float remaining, string hostNextWeather)
    {
        if (Enum.TryParse<WeatherType>(hostWeather, true, out var curW))
        {
            if (currentWeather != curW)
            {
                currentWeather = curW;
                ApplyWeatherAmbiance();
                OnWeatherChanged?.Invoke(currentWeather);
            }
        }
        NextWeatherKnown = Enum.TryParse<WeatherType>(hostNextWeather, true, out var nextW);
        if (NextWeatherKnown) nextWeather = nextW;
        timerRemaining = remaining;
    }

    public void SetWeather(WeatherType type)
    {
        currentWeather = type;
        ApplyWeatherAmbiance();
        OnWeatherChanged?.Invoke(currentWeather);
    }

    public bool IsInWeatherZone(Vector3 position)
    {
        var context = GridManager.Instance != null ? GridManager.Instance.Context : null;
        if (context == null) return false;
        Vector2Int tile = CoordinateUtility.WorldToGrid(position, context.Width, context.Height, context.CellSize);
        return context.ContestedCenterBounds.Contains(tile);
    }

    /// <summary>rules.md effect at position; null (neutral) for Clear, the transition, or outside the zone.</summary>
    public GameData.WeatherEffect EffectAt(Vector3 position)
    {
        if (IsTransitioning || !IsInWeatherZone(position)) return null;
        string name = currentWeather.ToString();
        return Array.Find(GameData.Constants.weatherEffects, e => e.weather == name);
    }

    public float GetSpeedMultiplier(Vector3 position) => EffectAt(position)?.moveMultiplier ?? 1f;

    public float GetRangeMultiplier(Unit unit) =>
        unit.IsRanged ? EffectAt(unit.transform.position)?.rangedRangeMultiplier ?? 1f : 1f;

    public float GetVisionMultiplier(Vector3 position) => EffectAt(position)?.visionMultiplier ?? 1f;

    public float GetGatherMultiplier(Vector3 position, ResourceType type)
    {
        var e = EffectAt(position);
        if (e == null) return 1f;
        switch (type)
        {
            case ResourceType.Food: return e.foodGatherMultiplier;
            case ResourceType.Wood: return e.woodGatherMultiplier;
            case ResourceType.Gold: return e.goldGatherMultiplier;
            default: return 1f;
        }
    }

    /// <summary>False = this ranged attack misses. Host-only (combat authority), seeded per match.</summary>
    public bool RollRangedHit(Unit attacker)
    {
        var e = attacker.IsRanged ? EffectAt(attacker.transform.position) : null;
        if (e == null || accuracyRng == null) return true;
        return accuracyRng.NextDouble() < e.rangedHitChance;
    }

    public string GetWeatherDisplayBadge()
    {
        int remaining = Mathf.CeilToInt(timerRemaining);
        // Effects are neutral during the transition; the badge must not keep showing Storm/Rain/Heat.
        if (IsTransitioning && currentWeather != WeatherType.Clear) return $"🌤️ Changing [{remaining}s]";
        switch (currentWeather)
        {
            case WeatherType.Rain: return $"🌧️ Rain [{remaining}s]";
            case WeatherType.Storm: return $"⛈️ Storm [{remaining}s]";
            case WeatherType.Heatwave: return $"🔥 Heat [{remaining}s]";
            default: return $"☀️ Clear [{remaining}s]";
        }
    }

    private void ApplyWeatherAmbiance()
    {
        if (sunLight == null) sunLight = FindAnyObjectByType<Light>();
        if (sunLight == null) return;

        switch (currentWeather)
        {
            case WeatherType.Clear:
                sunLight.color = new Color(1f, 0.96f, 0.88f);
                sunLight.intensity = defaultSunIntensity;
                break;
            case WeatherType.Rain:
                sunLight.color = new Color(0.7f, 0.8f, 0.95f);
                sunLight.intensity = 0.85f;
                break;
            case WeatherType.Storm:
                sunLight.color = new Color(0.45f, 0.5f, 0.7f);
                sunLight.intensity = 0.55f;
                break;
            case WeatherType.Heatwave:
                sunLight.color = new Color(1.0f, 0.82f, 0.55f);
                sunLight.intensity = 1.35f;
                break;
        }
    }
}
