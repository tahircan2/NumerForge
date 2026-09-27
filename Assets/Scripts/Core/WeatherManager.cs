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

    [Header("Weather Zone Settings")]
    public string zoneName = "Contested Center";
    public Vector3 zoneCenter = Vector3.zero;
    public float zoneRadius = 11f;

    [Header("Current State")]
    public WeatherType currentWeather = WeatherType.Clear;
    public WeatherType nextWeather = WeatherType.Rain;
    public float durationPerCycle = 35f;
    public float timerRemaining = 35f;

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
        timerRemaining = durationPerCycle;
        ApplyWeatherAmbiance();
    }

    private void Update()
    {
        // On client instances, weather is authoritative from Host snapshot
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            return;
        }

        timerRemaining -= Time.deltaTime;
        if (timerRemaining <= 0)
        {
            CycleToNextWeather();
        }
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
        if (Enum.TryParse<WeatherType>(hostNextWeather, true, out var nextW))
        {
            nextWeather = nextW;
        }
        timerRemaining = remaining;
    }

    public void CycleToNextWeather()
    {
        currentWeather = nextWeather;
        nextWeather = GetRandomNextWeather(currentWeather);
        timerRemaining = durationPerCycle;

        ApplyWeatherAmbiance();
        OnWeatherChanged?.Invoke(currentWeather);

        Debug.Log($"[WeatherManager] Weather changed to {currentWeather}! Next forecast: {nextWeather} in {durationPerCycle:F0}s");
    }

    public void SetWeather(WeatherType type)
    {
        currentWeather = type;
        timerRemaining = durationPerCycle;
        ApplyWeatherAmbiance();
        OnWeatherChanged?.Invoke(currentWeather);
    }

    private WeatherType GetRandomNextWeather(WeatherType current)
    {
        switch (current)
        {
            case WeatherType.Clear: return WeatherType.Rain;
            case WeatherType.Rain: return WeatherType.Storm;
            case WeatherType.Storm: return WeatherType.Heatwave;
            case WeatherType.Heatwave: return WeatherType.Clear;
            default: return WeatherType.Clear;
        }
    }

    public bool IsInWeatherZone(Vector3 position)
    {
        Vector2 pos2D = new Vector2(position.x, position.z);
        Vector2 center2D = new Vector2(zoneCenter.x, zoneCenter.z);
        return Vector2.Distance(pos2D, center2D) <= zoneRadius;
    }

    public float GetSpeedMultiplier(Vector3 position)
    {
        if (!IsInWeatherZone(position)) return 1.0f;

        switch (currentWeather)
        {
            case WeatherType.Rain: return 0.85f;      // -15% Speed in mud/rain
            case WeatherType.Storm: return 0.70f;     // -30% Speed in violent tempest
            case WeatherType.Heatwave: return 1.10f;  // +10% Speed in dry heat
            default: return 1.0f;
        }
    }

    public float GetRangeModifier(Vector3 position)
    {
        if (!IsInWeatherZone(position)) return 0f;

        switch (currentWeather)
        {
            case WeatherType.Rain: return -0.5f;   // Reduced visibility/range
            case WeatherType.Storm: return -1.5f;  // Heavy wind and gale
            default: return 0f;
        }
    }

    public string GetWeatherDisplayBadge()
    {
        int remaining = Mathf.CeilToInt(timerRemaining);
        switch (currentWeather)
        {
            case WeatherType.Clear:
                return $"☀️ Clear (1.0x) [{remaining}s]";
            case WeatherType.Rain:
                return $"🌧️ Rain (0.85x) [{remaining}s]";
            case WeatherType.Storm:
                return $"⛈️ Storm (0.70x) [{remaining}s]";
            case WeatherType.Heatwave:
                return $"🔥 Heat (1.10x) [{remaining}s]";
            default:
                return "☀️ Clear (1.0x)";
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
                RenderSettings.fog = false;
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
