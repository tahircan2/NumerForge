using UnityEngine;

/// <summary>
/// One global wind for shaders that sway (flags now, R6-02 grass later): <c>_WindDir</c> (xz) and <c>_WindStrength</c>.
/// Visual only. Strength is a smoothed function of the shared <see cref="WeatherManager"/> state, so host and client agree.
/// </summary>
public class WindController : MonoBehaviour
{
    private const float CalmStrength = 0.35f;
    private const float StormStrength = 1f;
    private const float EaseSeconds = 4f;
    private const float TurnDegreesPerSecond = 2f;

    private static readonly int DirId = Shader.PropertyToID("_WindDir");
    private static readonly int StrengthId = Shader.PropertyToID("_WindStrength");
    private static readonly int PhaseId = Shader.PropertyToID("_NfWindPhase");

    private WindZone zone;
    private float strength = CalmStrength;
    private float phase;

    private void Start()
    {
        zone = new GameObject("WindZone").AddComponent<WindZone>();
        zone.transform.SetParent(transform, false);
        zone.mode = WindZoneMode.Directional;
    }

    private void Update()
    {
        var weather = WeatherManager.Instance;
        bool storm = weather != null && !weather.IsTransitioning && weather.currentWeather == WeatherType.Storm;
        strength = Mathf.MoveTowards(strength, storm ? StormStrength : CalmStrength, Time.deltaTime * (StormStrength - CalmStrength) / EaseSeconds);

        float yaw = 40f + Time.time * TurnDegreesPerSecond + Mathf.Sin(Time.time * 0.13f) * 25f;
        zone.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        float gust = (strength - CalmStrength) * 0.35f * (Mathf.PerlinNoise(Time.time * 0.35f, 3.7f) - 0.5f) * 2f;
        zone.windMain = strength + gust;
        zone.windTurbulence = strength * 0.5f;

        Vector3 dir = zone.transform.forward;
        Shader.SetGlobalVector(DirId, new Vector4(dir.x, dir.z, 0f, 0f));
        Shader.SetGlobalFloat(StrengthId, strength + gust);
        phase += Time.deltaTime * (0.6f + strength + gust);
        Shader.SetGlobalFloat(PhaseId, phase);
    }

    private void OnDisable() => Shader.SetGlobalFloat(StrengthId, CalmStrength);
}
