using PrimeTween;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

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
    private float nextStrike, flash, stormFog, heat, sunBase, dustRate;
    private const float HeatSunBoost = 1.25f, ShimmerHeight = 1.5f;
    private static readonly int DrynessId = Shader.PropertyToID("_Dryness");
    private static readonly int ShimmerId = Shader.PropertyToID("_HeatShimmer");
    private Transform shimmer;
    private Light flashLight;
    private const float SoundMetresPerSecond = 120f, MaxThunderDelay = 3f, FlashIntensity = 8f;
    private static readonly int StormFogId = Shader.PropertyToID("_StormFog");

    // Local sky: a box PostProcessVolume (grade) + a directional-light cookie (cloud shadows) over the zone, both fading
    // with `sky`. The volume trigger is the ground point the camera looks at, not the camera body.
    private const float SkyFadeSeconds = 3f, SkyBlendMetres = 12f, CookieRes = 32, CloudDarkness = 0.55f;
    private struct Grade { public float exposure, saturation, cloud; public Color filter; }
    private static readonly Grade[] Grades =
    {
        default,
        new Grade { exposure = -0.4f, saturation = -25f, cloud = 0.6f, filter = new Color(0.85f, 0.9f, 1f) },
        new Grade { exposure = -0.9f, saturation = -40f, cloud = 1f, filter = new Color(0.75f, 0.8f, 0.95f) },
        new Grade { exposure = 0.3f, saturation = 15f, cloud = 0f, filter = new Color(1f, 0.92f, 0.78f) },
    };
    private PostProcessVolume skyVolume;
    private ColorGrading skyGrade;
    private BoxCollider skyBox;
    private Transform skyTrigger;
    private Light sun;
    private Texture2D cookie;
    private float[] cloudNoise;
    private float sky, zoneGround;
    private WeatherType skyType = WeatherType.Rain;

    private void Start()
    {
        Make(WeatherType.Rain, "Weather_Rain");
        Make(WeatherType.Storm, "Weather_Storm");
        Make(WeatherType.Heatwave, "Weather_Heat");
        MakeSky();
        MakeShimmer();
        flashLight = new GameObject("LightningFlash").AddComponent<Light>();
        flashLight.transform.SetParent(transform, false);
        flashLight.type = LightType.Point;
        flashLight.range = 45f;
        flashLight.color = new Color(0.8f, 0.88f, 1f);
        flashLight.shadows = LightShadows.None;
        flashLight.enabled = false;
    }

    private void MakeShimmer()
    {
        var shader = Shader.Find("Custom/HeatShimmer");
        if (shader == null) { Debug.LogWarning("[WeatherVfx] Missing Custom/HeatShimmer"); return; }
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(quad.GetComponent<Collider>());
        quad.name = "HeatShimmer";
        quad.transform.SetParent(transform, false);
        quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var r = quad.GetComponent<MeshRenderer>();
        r.sharedMaterial = new Material(shader);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        shimmer = quad.transform;
    }

    private void MakeSky()
    {
        skyGrade = ScriptableObject.CreateInstance<ColorGrading>();
        skyGrade.enabled.Override(true);
        skyGrade.postExposure.Override(0f);
        skyGrade.saturation.Override(0f);
        skyGrade.colorFilter.Override(Color.white);
        var profile = ScriptableObject.CreateInstance<PostProcessProfile>();
        profile.settings.Add(skyGrade);
        var go = new GameObject("WeatherSkyVolume");
        go.transform.SetParent(transform, false);
        skyBox = go.AddComponent<BoxCollider>();
        skyBox.isTrigger = true;
        skyVolume = go.AddComponent<PostProcessVolume>();
        skyVolume.sharedProfile = profile;
        skyVolume.priority = 10f;
        skyVolume.weight = 0f;

        skyTrigger = new GameObject("WeatherSkyTrigger").transform;
        skyTrigger.SetParent(transform, false);
        var layer = Camera.main != null ? Camera.main.GetComponent<PostProcessLayer>() : null;
        if (layer != null) layer.volumeTrigger = skyTrigger;

        sun = RenderSettings.sun;
        cloudNoise = new float[(int)(CookieRes * CookieRes)];
        for (int y = 0; y < CookieRes; y++)
            for (int x = 0; x < CookieRes; x++)
                cloudNoise[y * (int)CookieRes + x] = Mathf.PerlinNoise(x * 0.17f + 7.3f, y * 0.17f + 2.1f);
        cookie = new Texture2D((int)CookieRes, (int)CookieRes, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
    }

    private void UpdateSky(WeatherType want)
    {
        if (skyVolume == null) return;
        if (want != WeatherType.Clear) skyType = want;
        sky = Mathf.MoveTowards(sky, want == WeatherType.Clear ? 0f : 1f, Time.deltaTime / SkyFadeSeconds);
        var g = Grades[(int)skyType];
        skyVolume.weight = sky;
        skyVolume.enabled = sky > 0f;
        skyGrade.postExposure.value = g.exposure;
        skyGrade.saturation.value = g.saturation;
        skyGrade.colorFilter.value = g.filter;

        var cam = Camera.main;
        if (cam != null && skyTrigger != null)
        {
            var ground = new Plane(Vector3.up, -zoneGround);
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            skyTrigger.position = ground.Raycast(ray, out float t) ? ray.GetPoint(t) : cam.transform.position;
        }
        ApplyCookie(g.cloud * sky);
    }

    // Cloud shadow blobs fade to white (no shadow) at the cookie edge, so the Clamp border never shows.
    private void ApplyCookie(float strength)
    {
        if (sun == null) return;
        if (strength <= 0f) { sun.cookie = null; return; }
        int n = (int)CookieRes;
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(x, n - 1 - x), Mathf.Min(y, n - 1 - y)) / (n * 0.25f));
                float cloud = Mathf.SmoothStep(0.35f, 0.75f, cloudNoise[y * n + x]) * strength * edge;
                byte v = (byte)(255f * (1f - cloud * (1f - CloudDarkness)));
                px[y * n + x] = new Color32(v, v, v, v);
            }
        cookie.SetPixels32(px);
        cookie.Apply(false);
        sun.cookie = cookie;
    }

    private void Make(WeatherType type, string prefabName)
    {
        var prefab = Resources.Load<GameObject>("VFX/PF_VFX_" + prefabName);
        if (prefab == null) { Debug.LogWarning($"[WeatherVfx] Missing Resources/VFX/PF_VFX_{prefabName}"); return; }
        var ps = Instantiate(prefab, transform).GetComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        loops[(int)type] = new Loop { ps = ps, baseRate = ps.emission.rateOverTimeMultiplier };
    }

    // Eased fade of the shader parameters; a new weather retargets from the current values (latest wins).
    private void FadeParameters(WeatherType want)
    {
        Tween.StopAll(onTarget: this);
        var settings = PrimeTweenDefaults.World(WetFadeSeconds, Ease.InOutSine);
        Tween.Custom(this, new TweenSettings<float>(wetness, want == WeatherType.Rain || want == WeatherType.Storm ? 1f : 0f, settings), (w, v) => w.wetness = v);
        Tween.Custom(this, new TweenSettings<float>(stormFog, want == WeatherType.Storm ? 1f : 0f, settings), (w, v) => w.stormFog = v);
        Tween.Custom(this, new TweenSettings<float>(heat, want == WeatherType.Heatwave ? 1f : 0f, settings), (w, v) => w.heat = v);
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
            FadeParameters(want);
        }

        Shader.SetGlobalFloat(WetnessId, wetness);
        Shader.SetGlobalFloat(StormFogId, stormFog);
        Shader.SetGlobalFloat(DrynessId, heat);
        Shader.SetGlobalFloat(ShimmerId, heat);
        if (shimmer != null) shimmer.gameObject.SetActive(heat > 0f);

        UpdateSky(want);
        if (sun != null)
        {
            if (sunBase == 0f) sunBase = sun.intensity;
            sun.intensity = sunBase * Mathf.Lerp(1f, HeatSunBoost, heat);
        }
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
        zoneGround = ground;
        if (skyBox != null)
        {
            skyBox.transform.position = zoneCenter + Vector3.up * ground;
            skyBox.size = new Vector3(zoneSize.x, 400f, zoneSize.z);
            skyVolume.blendDistance = SkyBlendMetres;
        }
        if (sun != null)
        {
            sun.transform.position = zoneCenter + Vector3.up * ground;
            sun.cookieSize2D = Vector2.one * (Mathf.Max(zoneSize.x, zoneSize.z) * 1.6f);
        }
        if (shimmer != null)
        {
            shimmer.position = zoneCenter + Vector3.up * (ground + ShimmerHeight);
            shimmer.localScale = new Vector3(zoneSize.x, zoneSize.z, 1f);
        }
        float rateScale = Mathf.Clamp(zoneSize.x * zoneSize.z / ReferenceArea, 0.1f, MaxRateScale);

        for (int i = 1; i < loops.Length; i++)
        {
            var ps = loops[i].ps;
            if (ps == null) continue;
            bool haze = i == (int)WeatherType.Heatwave;
            ps.transform.position = zoneCenter + Vector3.up * (haze ? ground + 0.3f : ground + FallHeight);
            var plane = ps.transform.Find("GroundPlane");
            if (plane != null) plane.position = new Vector3(zoneCenter.x, ground, zoneCenter.z);
            var shape = ps.shape;
            shape.scale = new Vector3(zoneSize.x, shape.scale.y, zoneSize.z);
            var em = ps.emission;
            em.rateOverTimeMultiplier = loops[i].baseRate * rateScale;
            var dust = haze ? ps.transform.Find("Dust") : null;
            if (dust != null)
            {
                var dps = dust.GetComponent<ParticleSystem>();
                var ds = dps.shape;
                ds.scale = new Vector3(zoneSize.x, ds.scale.y, zoneSize.z);
                var dem = dps.emission;
                if (dustRate == 0f) dustRate = dem.rateOverTimeMultiplier;
                dem.rateOverTimeMultiplier = dustRate * rateScale;
            }
        }
    }

    private void Strike()
    {
        nextStrike = Time.time + Random.Range(3f, 8f);
        var p = new Vector3(Random.Range(zoneCenter.x - zoneSize.x * 0.5f, zoneCenter.x + zoneSize.x * 0.5f), 0f,
            Random.Range(zoneCenter.z - zoneSize.z * 0.5f, zoneCenter.z + zoneSize.z * 0.5f));
        p.y = MapVisualBuilder.GetTerrainHeightAtWorld(p);
        VfxPool.Play("Lightning", p);
        flashLight.transform.position = p + Vector3.up * 8f;
        flash = 1f;
        var cam = Camera.main;
        float delay = cam != null ? Mathf.Min(Vector3.Distance(cam.transform.position, p) / SoundMetresPerSecond, MaxThunderDelay) : 0f;
        StartCoroutine(Thunder(p, delay));
    }

    private System.Collections.IEnumerator Thunder(Vector3 at, float delay)
    {
        yield return new WaitForSeconds(delay);
        AudioService.OnVfx("Thunder", at);
    }

    // Local point-light pulse at the strike; nothing global to restore.
    private void Flash()
    {
        if (flashLight == null) return;
        flash = Mathf.Max(0f, flash - Time.deltaTime * 4f);
        flashLight.enabled = flash > 0f;
        flashLight.intensity = flash * FlashIntensity;
    }

    private void OnDisable()
    {
        Tween.StopAll(onTarget: this);
        Shader.SetGlobalFloat(WetnessId, 0f);
        if (sun != null) sun.cookie = null;
        Shader.SetGlobalFloat(StormFogId, 0f);
        Shader.SetGlobalFloat(DrynessId, 0f);
        Shader.SetGlobalFloat(ShimmerId, 0f);
        if (sun != null && sunBase > 0f) sun.intensity = sunBase;
    }
}
