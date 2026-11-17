using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Presentation-only fog of war on the main camera: one full-screen pass after opaque + transparent geometry grades each
/// pixel by the V/E mask at its own depth world XZ (see FogOfWarManager _FowMask: R unexplored, G not visible).
/// Same pass at every quality level; a calm analytic haze (plus storm zone) is applied independent of the mask.
/// </summary>
[RequireComponent(typeof(Camera))]
public class FogComposite : MonoBehaviour
{
    public static bool Active { get; private set; }

    public static float BaseHaze = 0.0022f; // haze extinction (1/m) below the haze top: far aerial depth only; 0.009 veiled the whole screen in milky grey
    private const float ReducedHaze = 0.4f;
    private const float ExploredDesaturation = 0.7f;
    public static readonly Color32 ShroudOnScreen = new Color32(33, 32, 38, 255); // mean displayed colour of the world cloud shroud
    private const float ShroudFloor = 0.010f; // linear buffer level of the deepest shroud
    private const float MistLevel = 0.020f;    // cloud body brightness above the floor
    private const float RimLevel = 0.04f;      // soft glow where the shroud meets the visible world
    private const float CloudWarp = 0.3f;     // domain warp of the cloud noise: low = soft billows, high = marbled swirls
    private const float LayerHeight = 3f;   // m: thin fog layer the edge rises into
    private const float WallStrength = 0.6f; // how much of the layer's own mask covers what is seen through it
    private const float EdgeWarp = 1.8f;     // m: noise displacement of the mask edge
    private static readonly int SrcId = Shader.PropertyToID("_FogSrc");

    private Camera cam;
    private Material mat;
    private CommandBuffer cmd;
    private Light sun;
    private readonly Vector3[] corners = new Vector3[4];
    private readonly Vector3[] ambientDirections = { Vector3.up };
    private readonly Color[] ambient = new Color[1];

    private static bool Linear => QualitySettings.activeColorSpace == ColorSpace.Linear;
    // Display-space luminance ratio vs. visible (GameSettings.FogExplored) as a buffer-space gain.
    public static float ExploredGain => Linear ? Mathf.Pow(GameSettings.FogExplored, 2.2f) : GameSettings.FogExplored;

    public static void ApplyLook(Material m)
    {
        m.SetVector("_FogGrade", new Vector4(ExploredGain, ExploredDesaturation));
        m.SetVector("_FogLook", new Vector4(ShroudFloor, MistLevel, RimLevel, CloudWarp));
        m.SetColor("_FogMistTint", new Color(1f, 0.92f, 0.82f));
        m.SetVector("_FogWall", new Vector4(LayerHeight, WallStrength, EdgeWarp, GameSettings.ReducedMotion ? 0f : 1f));
    }

    /// <summary>CPU twin of the shader's explored grade for an sRGB colour (minimap), so both views share one tone.</summary>
    public static Color32 GradeExplored(Color32 srgb) => GradeExplored(srgb, ExploredGain);

    // Lookup tables replace per-channel Pow: the minimap grades every terrain pixel at match start (G4).
    private static readonly float[] ToLinear = BuildToLinear();
    private static readonly byte[] ToSrgb = BuildToSrgb();
    private static float[] BuildToLinear() { var t = new float[256]; for (int i = 0; i < 256; i++) t[i] = Mathf.GammaToLinearSpace(i / 255f); return t; }
    private static byte[] BuildToSrgb() { var t = new byte[4096]; for (int i = 0; i < 4096; i++) t[i] = (byte)Mathf.RoundToInt(Mathf.LinearToGammaSpace(i / 4095f) * 255f); return t; }

    /// <param name="gain">ExploredGain read once by the caller; it reads PlayerPrefs, too slow per pixel.</param>
    public static Color32 GradeExplored(Color32 srgb, float gain)
    {
        bool linear = Linear;
        float r = linear ? ToLinear[srgb.r] : srgb.r / 255f, g = linear ? ToLinear[srgb.g] : srgb.g / 255f, b = linear ? ToLinear[srgb.b] : srgb.b / 255f;
        float l = 0.2126f * r + 0.7152f * g + 0.0722f * b;
        r = (r + (l - r) * ExploredDesaturation) * gain; g = (g + (l - g) * ExploredDesaturation) * gain; b = (b + (l - b) * ExploredDesaturation) * gain;
        return linear ? new Color32(ToSrgb[(int)(Mathf.Clamp01(r) * 4095f + .5f)], ToSrgb[(int)(Mathf.Clamp01(g) * 4095f + .5f)], ToSrgb[(int)(Mathf.Clamp01(b) * 4095f + .5f)], 255)
                      : new Color32((byte)(Mathf.Clamp01(r) * 255f + .5f), (byte)(Mathf.Clamp01(g) * 255f + .5f), (byte)(Mathf.Clamp01(b) * 255f + .5f), 255);
    }

    private void Restyle() { if (mat != null) ApplyLook(mat); }

    private void OnEnable()
    {
        cam = GetComponent<Camera>();
        Shader sh = Shader.Find("Hidden/FogComposite");
        if (sh == null || !sh.isSupported) return;
        mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        ApplyLook(mat);
        cmd = new CommandBuffer { name = "FogComposite" };
        cam.AddCommandBuffer(CameraEvent.AfterForwardAlpha, cmd);
        cam.depthTextureMode |= DepthTextureMode.Depth;
        Active = true;
        GameSettings.Changed += Restyle;
    }

    private void OnDisable()
    {
        Active = false;
        GameSettings.Changed -= Restyle;
        if (cmd != null) { cam.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, cmd); cmd.Release(); cmd = null; }
        if (mat != null) Destroy(mat);
    }

    private void LateUpdate()
    {
        if (cmd == null) return;
        cmd.Clear();

        if (sun == null) sun = RenderSettings.sun != null ? RenderSettings.sun : FindAnyObjectByType<Light>();
        Transform t = cam.transform;
        cam.CalculateFrustumCorners(new Rect(0, 0, 1, 1), 1f, Camera.MonoOrStereoscopicEye.Mono, corners);
        mat.SetVector("_FogRayBL", t.TransformVector(corners[0]));
        mat.SetVector("_FogRayTL", t.TransformVector(corners[1]));
        mat.SetVector("_FogRayTR", t.TransformVector(corners[2]));
        mat.SetVector("_FogRayBR", t.TransformVector(corners[3]));

        var probe = RenderSettings.ambientProbe;
        probe.Evaluate(ambientDirections, ambient);
        mat.SetColor("_FogSunColor", sun != null ? sun.color * sun.intensity : Color.white);
        mat.SetColor("_FogAmbient", ambient[0] * RenderSettings.ambientIntensity);
        mat.SetColor("_FogAlbedo", new Color(0.62f, 0.68f, 0.78f));
        mat.SetVector("_FogParams", new Vector4(BaseHaze * (GameSettings.ReducedAtmosphere ? ReducedHaze : 1f), 12f, 250f, 0f));

        cmd.GetTemporaryRT(SrcId, -1, -1, 0, FilterMode.Point, cam.allowHDR ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default);
        cmd.Blit(BuiltinRenderTextureType.CameraTarget, SrcId);
        cmd.Blit(SrcId, BuiltinRenderTextureType.CameraTarget, mat, 0);
        cmd.ReleaseTemporaryRT(SrcId);
    }
}
