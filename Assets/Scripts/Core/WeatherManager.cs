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
    public WeatherType afterNextWeather = WeatherType.Rain; // two-cycle forecast (Observatory)
    // False on a client whose host snapshot withholds the forecast ("Unknown": no Observatory).
    public bool NextWeatherKnown { get; private set; } = true;
    public float timerRemaining;

    private float elapsed;
    private int cycleIndex = -1;
    private float cycleStart;
    private float cycleLength;
    private System.Random accuracyRng;

    public event Action<WeatherType> OnWeatherChanged;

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
        gameObject.AddComponent<WeatherVfx>();
        gameObject.AddComponent<WindController>();
        gameObject.AddComponent<WorldLighting>();
        gameObject.AddComponent<LightShafts>();
    }

    private void Update()
    {
        // Clients take weather from the host snapshot; nobody advances it before the match starts.
        var net = RTSNetworkManager.Instance;
        if (net != null && (!net.IsHostAuthority || net.lobbyState != NetworkLobbyState.InGame)) return;
        var context = GridManager.Instance != null ? GridManager.Instance.Context : null;
        if (context == null) return;

        elapsed += Time.deltaTime;
        bool advanced = false;
        while (cycleIndex < 0 || elapsed >= cycleStart + cycleLength)
        {
            if (cycleIndex >= 0) cycleStart += cycleLength;
            cycleIndex++;
            cycleLength = CycleSeconds(context.WeatherSeed, cycleIndex);
            advanced = true;
        }
        timerRemaining = cycleStart + cycleLength - elapsed;
        if (!advanced) return;

        accuracyRng ??= new System.Random((int)context.WeatherSeed);
        currentWeather = WeatherForCycle(context.WeatherSeed, cycleIndex);
        nextWeather = WeatherForCycle(context.WeatherSeed, cycleIndex + 1);
        afterNextWeather = WeatherForCycle(context.WeatherSeed, cycleIndex + 2);
        ApplyWeatherAmbiance();
        OnWeatherChanged?.Invoke(currentWeather);
        Debug.Log($"[WeatherManager] Cycle {cycleIndex} ({cycleLength:F0}s): {currentWeather}, next {nextWeather}, then {afterNextWeather}");
    }

    /// <summary>Weather part of the cycle, seeded per match: min..max seconds, plus the fixed transition.</summary>
    public static float CycleSeconds(uint weatherSeed, int index)
    {
        var c = GameData.Constants;
        int span = Mathf.Max(1, Mathf.RoundToInt(c.weatherDurationMaxSeconds - c.weatherDurationMinSeconds) + 1);
        float duration = c.weatherDurationMinSeconds + Mix(weatherSeed ^ 0xA5A5A5A5u, index) % (uint)span;
        return duration + c.weatherTransitionSeconds;
    }

    /// <summary>Last weatherTransitionSeconds of a cycle (and before the first): the zone behaves as Clear.</summary>
    public bool IsTransitioning => timerRemaining <= GameData.Constants.weatherTransitionSeconds;

    // murmur3 finalizer: FNV over "Cycle"+index barely mixes a trailing digit and yields a fixed rotation.
    private static uint Mix(uint weatherSeed, int index)
    {
        uint h = weatherSeed ^ ((uint)index * 0x9E3779B9u);
        h ^= h >> 16; h *= 0x85EBCA6Bu;
        h ^= h >> 13; h *= 0xC2B2AE35u;
        h ^= h >> 16;
        return h;
    }

    public static WeatherType WeatherForCycle(uint weatherSeed, int index) => (WeatherType)(Mix(weatherSeed, index) % 4);

    public void SyncFromHost(string hostWeather, float remaining, string hostNextWeather, string hostAfterNextWeather)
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
        if (NextWeatherKnown)
        {
            nextWeather = nextW;
            if (Enum.TryParse<WeatherType>(hostAfterNextWeather, true, out var afterW)) afterNextWeather = afterW;
        }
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

    /// <summary>Weather effect on a caster standing in the zone; null = neutral (Clear, transition, outside).</summary>
    public GameData.WeatherEffect OperationEffectAt(Vector3 casterPosition) => EffectAt(casterPosition);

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
        if (IsTransitioning && currentWeather != WeatherType.Clear) return UiText.Format("weather.changing",remaining);
        switch (currentWeather)
        {
            case WeatherType.Rain: return UiText.Format("weather.rain",remaining);
            case WeatherType.Storm: return UiText.Format("weather.storm",remaining);
            case WeatherType.Heatwave: return UiText.Format("weather.heat",remaining);
            default: return UiText.Format("weather.clear",remaining);
        }
    }

    // Weather tints only the Contested Center: the sun stays untouched and a point light over the zone carries the mood.
    private Light centerLight;

    private void ApplyWeatherAmbiance()
    {
        var context = GridManager.Instance != null ? GridManager.Instance.Context : null;
        if (context == null) return;

        if (centerLight == null)
        {
            var go = new GameObject("WeatherCenterLight");
            go.transform.SetParent(transform, false);
            centerLight = go.AddComponent<Light>();
            centerLight.type = LightType.Point;
            centerLight.shadows = LightShadows.None;
        }

        var b = context.ContestedCenterBounds;
        Vector3 center = CoordinateUtility.GridToWorld(new Vector2Int(b.x + b.width / 2, b.y + b.height / 2), context.Width, context.Height, context.CellSize);
        center.y = MapVisualBuilder.GetTerrainHeightAtWorld(center) + 18f;
        centerLight.transform.position = center;
        centerLight.range = b.width * context.CellSize * 0.8f;

        switch (currentWeather)
        {
            case WeatherType.Rain:     centerLight.color = new Color(0.55f, 0.7f, 0.95f); centerLight.intensity = 1.2f; break;
            case WeatherType.Storm:    centerLight.color = new Color(0.4f, 0.45f, 0.75f); centerLight.intensity = 1.6f; break;
            case WeatherType.Heatwave: centerLight.color = new Color(1f, 0.7f, 0.3f);     centerLight.intensity = 1.8f; break;
            default:                   centerLight.intensity = 0f; break;
        }
        centerLight.enabled = centerLight.intensity > 0f;
    }
}
