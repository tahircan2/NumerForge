using UnityEngine;

/// <summary>
/// Rain, storm (+ lightning) and heat haze over the contested center zone (asset plan §40 V8). Visual only: reads the
/// same <see cref="WeatherManager"/> state host and client both have, and shows Clear during the transition exactly
/// like the gameplay effects do. The loop prefabs are authored for 10×10 m; the zone size sets their shape and rate.
/// </summary>
public class WeatherVfx : MonoBehaviour
{
    private const float ReferenceArea = 100f;
    private const float MaxRateScale = 8f;
    private const float FallHeight = 12f;

    private const float WetFadeSeconds = 3f;
    private static readonly int WetnessId = Shader.PropertyToID("_WeatherWetness");
    private static readonly int WetZoneId = Shader.PropertyToID("_WetZone");
    private float wetness;

    private struct Loop
    {
        public ParticleSystem ps;
        public float baseRate;
    }

    private readonly Loop[] loops = new Loop[4]; // indexed by WeatherType; Clear has none
    private WeatherType shown = WeatherType.Clear;
    private MapRuntimeContext placedFor;
    private Vector3 zoneCenter, zoneSize;
    private float nextStrike, flash, baseAmbient;

    private void Start()
    {
        Make(WeatherType.Rain, "Weather_Rain");
        Make(WeatherType.Storm, "Weather_Storm");
        Make(WeatherType.Heatwave, "Weather_Heat");
    }

    private void Make(WeatherType type, string prefabName)
    {
        var prefab = Resources.Load<GameObject>("VFX/PF_VFX_" + prefabName);
        if (prefab == null) { Debug.LogWarning($"[WeatherVfx] Missing Resources/VFX/PF_VFX_{prefabName}"); return; }
        var ps = Instantiate(prefab, transform).GetComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        loops[(int)type] = new Loop { ps = ps, baseRate = ps.emission.rateOverTimeMultiplier };
    }

    private void Update()
    {
        var weather = WeatherManager.Instance;
        var context = GridManager.Instance != null ? GridManager.Instance.Context : null;
        var want = weather == null || context == null || weather.IsTransitioning ? WeatherType.Clear : weather.currentWeather;

        if (context != placedFor) Place(context);
        if (want != shown)
        {
            var old = loops[(int)shown].ps;
            if (old != null) old.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            var next = loops[(int)want].ps;
            if (next != null) next.Play(true);
            shown = want;
            nextStrike = Time.time + Random.Range(1f, 3f);
        }

        bool wet = want == WeatherType.Rain || want == WeatherType.Storm;
        wetness = Mathf.MoveTowards(wetness, wet ? 1f : 0f, Time.deltaTime / WetFadeSeconds);
        Shader.SetGlobalFloat(WetnessId, wetness);

        if (shown == WeatherType.Storm && Time.time >= nextStrike) Strike();
        Flash();
    }

    // Loops sit over the zone centre; rain falls from FallHeight, haze rises from the ground.
    private void Place(MapRuntimeContext context)
    {
        placedFor = context;
        if (context == null) return;
        RectInt tiles = context.ContestedCenterBounds;
        float cell = context.CellSize;
        Vector3 lo = CoordinateUtility.GridToWorld(tiles.xMin, tiles.yMin, context.Width, context.Height, cell);
        Vector3 hi = CoordinateUtility.GridToWorld(tiles.xMax - 1, tiles.yMax - 1, context.Width, context.Height, cell);
        zoneCenter = (lo + hi) * 0.5f;
        zoneSize = new Vector3(hi.x - lo.x + cell, 0f, hi.z - lo.z + cell);
        Shader.SetGlobalVector(WetZoneId, new Vector4(zoneCenter.x, zoneCenter.z, zoneSize.x * 0.5f, zoneSize.z * 0.5f));
        float ground = MapVisualBuilder.GetTerrainHeightAtWorld(zoneCenter);
        float rateScale = Mathf.Clamp(zoneSize.x * zoneSize.z / ReferenceArea, 0.1f, MaxRateScale);

        for (int i = 1; i < loops.Length; i++)
        {
            var ps = loops[i].ps;
            if (ps == null) continue;
            bool haze = i == (int)WeatherType.Heatwave;
            ps.transform.position = zoneCenter + Vector3.up * (haze ? ground + 0.3f : ground + FallHeight);
            var shape = ps.shape;
            shape.scale = new Vector3(zoneSize.x, shape.scale.y, zoneSize.z);
            var em = ps.emission;
            em.rateOverTimeMultiplier = loops[i].baseRate * rateScale;
        }
    }

    private void Strike()
    {
        nextStrike = Time.time + Random.Range(3f, 8f);
        var p = new Vector3(Random.Range(zoneCenter.x - zoneSize.x * 0.5f, zoneCenter.x + zoneSize.x * 0.5f), 0f,
            Random.Range(zoneCenter.z - zoneSize.z * 0.5f, zoneCenter.z + zoneSize.z * 0.5f));
        p.y = MapVisualBuilder.GetTerrainHeightAtWorld(p);
        VfxPool.Play("Lightning", p);
        if (flash <= 0f) baseAmbient = RenderSettings.ambientIntensity;
        flash = 1f;
    }

    // Brief ambient pulse with each strike; restored exactly to the level it started from.
    private void Flash()
    {
        if (flash <= 0f) return;
        flash -= Time.deltaTime * 4f;
        RenderSettings.ambientIntensity = flash > 0f ? baseAmbient + flash * 1.2f : baseAmbient;
    }

    private void OnDisable()
    {
        Shader.SetGlobalFloat(WetnessId, 0f);
        if (flash > 0f) RenderSettings.ambientIntensity = baseAmbient;
    }
}
