using UnityEngine;

/// <summary>
/// W-01: the light of the world. The sun walks a slow arc over the match (long warm shadows early, high neutral light at
/// noon), soft cloud shadows drift over the whole map (sun cookie, so only direct light is shaded), and the same cloud
/// map is handed to the volumetric fog so its light shafts open and close with the gaps. Visual only; the clock is the
/// match clock, so host and client light the world alike. <see cref="WeatherVfx"/> owns the sun's weather multiplier and
/// runs earlier in the frame; this multiplies on top of it in LateUpdate.
/// </summary>
public class WorldLighting : MonoBehaviour
{
    /// <summary>0..1, how overcast the current weather makes the sky; set by <see cref="WeatherVfx"/>.</summary>
    public static float WeatherCloud;

    private const float DayLength = 720f;          // seconds for sun to rise to noon and come back
    private const float StartPhase = 0.05f;        // the match opens in low gold light
    public static float LowElevation = 38f, HighElevation = 60f, LowBoost = 1.2f, AmbientBoost = 1.1f;
    private const float AzimuthBase = -32f, AzimuthSwing = 26f;
    private const float CookieSize = 150f;         // metres per cookie tile
    private const int CookieRes = 64;
    private const float ClearCloud = 0.55f;        // cloud cover of a clear day (0..1 of WeatherCloud scale)
    private const float DriftSpeed = 1.6f;         // m/s

    private static readonly Color LowSun = new Color(1f, 0.70f, 0.44f), HighSun = new Color(1f, 0.95f, 0.84f);
    private static readonly Color WarmFog = new Color(0.95f, 0.78f, 0.62f);

    private static readonly int CloudTexId = Shader.PropertyToID("_NfCloudTex");
    private static readonly int CloudMatId = Shader.PropertyToID("_NfCloudM");
    private static readonly int CloudParamsId = Shader.PropertyToID("_NfCloud");

    private Light sun;
    private Texture2D cookie;
    private float[] noise;
    private Color32[] pixels;
    private Color baseFog;
    private Vector3 anchor;
    private Vector2 drift;
    private float shownCover = -1f;

    private void Start()
    {
        sun = RenderSettings.sun != null ? RenderSettings.sun : FindAnyObjectByType<Light>();
        if (sun == null || sun.type != LightType.Directional) { enabled = false; return; }
        baseFog = RenderSettings.fogColor;
        anchor = sun.transform.position;

        noise = new float[CookieRes * CookieRes];
        for (int y = 0; y < CookieRes; y++)
            for (int x = 0; x < CookieRes; x++) noise[y * CookieRes + x] = Tileable(x, y);
        pixels = new Color32[CookieRes * CookieRes];
        cookie = new Texture2D(CookieRes, CookieRes, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        sun.cookie = cookie;
        sun.cookieSize2D = Vector2.one * CookieSize;
        ShapeCookie(ClearCloud);
    }

    // Perlin that wraps at CookieRes in both axes (blend of four shifted samples), two octaves.
    private static float Tileable(int x, int y)
    {
        float Octave(float freq, float ox)
        {
            float u = x * freq, v = y * freq, w = CookieRes * freq;
            float a = Mathf.PerlinNoise(u + ox, v + ox), b = Mathf.PerlinNoise(u - w + ox, v + ox);
            float c = Mathf.PerlinNoise(u + ox, v - w + ox), d = Mathf.PerlinNoise(u - w + ox, v - w + ox);
            float tx = x / (float)CookieRes, ty = y / (float)CookieRes;
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }
        return Octave(0.075f, 11.3f) * 0.72f + Octave(0.19f, 3.1f) * 0.28f;
    }

    // cover 0..1: more of the sky is cloud and the shade is deeper. Smoothstep edges keep the shadows soft.
    private void ShapeCookie(float cover)
    {
        shownCover = cover;
        float lo = Mathf.Lerp(0.56f, 0.30f, cover), hi = lo + 0.24f, dark = Mathf.Lerp(0.30f, 0.62f, cover);
        for (int i = 0; i < noise.Length; i++)
        {
            byte v = (byte)(255f * (1f - dark * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lo, hi, noise[i]))));
            pixels[i] = new Color32(v, v, v, v);
        }
        cookie.SetPixels32(pixels);
        cookie.Apply(false);
        Shader.SetGlobalTexture(CloudTexId, cookie);
    }

    private void LateUpdate()
    {
        float t = RTSNetworkManager.MatchElapsed / DayLength + StartPhase;
        float s = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f); // 0 low sun, 1 noon
        float elevation = Mathf.Lerp(LowElevation, HighElevation, s);
        float azimuth = AzimuthBase + AzimuthSwing * Mathf.Sin(t * Mathf.PI * 2f);
        sun.transform.rotation = Quaternion.Euler(elevation, azimuth, 0f);
        sun.color = Color.Lerp(LowSun, HighSun, Mathf.Pow(s, 0.7f));
        sun.intensity *= Mathf.Lerp(LowBoost, 1f, s); // after WeatherVfx wrote the weather level this frame
        RenderSettings.ambientIntensity = AmbientBoost;

        float warmth = (1f - s) * 0.28f;
        RenderSettings.fogColor = Color.Lerp(baseFog, WarmFog, warmth);

        // Clouds: cover follows the weather; the shape is rebuilt only when it moved enough to see.
        float cover = Mathf.Clamp01(Mathf.Max(ClearCloud, WeatherCloud));
        if (Mathf.Abs(cover - shownCover) > 0.01f) ShapeCookie(cover);
        float a = 0.6f + 0.25f * Mathf.Sin(Time.time * 0.01f);
        drift += new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (DriftSpeed * Time.deltaTime);
        // Moving the light along the ground slides the cookie pattern by the same ground distance.
        sun.transform.position = anchor + new Vector3(drift.x, 0f, drift.y);

        Shader.SetGlobalMatrix(CloudMatId, sun.transform.worldToLocalMatrix);
        Shader.SetGlobalVector(CloudParamsId, new Vector4(1f / CookieSize, 0f, 0f, 0f));
    }

    private void OnDisable()
    {
        if (sun != null) sun.cookie = null;
        if (baseFog != default) RenderSettings.fogColor = baseFog;
        if (cookie != null) Destroy(cookie);
    }
}
