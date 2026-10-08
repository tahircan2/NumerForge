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

    public static float BaseHaze = 0.009f; // haze extinction (1/m) below the haze top: aerial depth
    private const float ExploredBrightness = 0.52f; // display-space luminance ratio vs. visible (plan §4.1: 0.45–0.60)
    private const float ExploredDesaturation = 0.7f;
    private static readonly Color Shroud = new Color(0.17f, 0.155f, 0.11f); // sRGB, unlit; warm so PP_Global's cool lift lands neutral (~30,29,33)
    private static readonly int SrcId = Shader.PropertyToID("_FogSrc");

    private Camera cam;
    private Material mat;
    private CommandBuffer cmd;
    private Light sun;
    private readonly Vector3[] corners = new Vector3[4];
    private readonly Vector3[] ambientDirections = { Vector3.up };
    private readonly Color[] ambient = new Color[1];

    public static void ApplyLook(Material m)
    {
        bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        m.SetVector("_FogGrade", new Vector4(linear ? Mathf.Pow(ExploredBrightness, 2.2f) : ExploredBrightness, ExploredDesaturation));
        m.SetColor("_FogShroud", linear ? Shroud.linear : Shroud);
    }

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
    }

    private void OnDisable()
    {
        Active = false;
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
        mat.SetVector("_FogParams", new Vector4(BaseHaze, 12f, 250f, 0f));

        cmd.GetTemporaryRT(SrcId, -1, -1, 0, FilterMode.Point, cam.allowHDR ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.Default);
        cmd.Blit(BuiltinRenderTextureType.CameraTarget, SrcId);
        cmd.Blit(SrcId, BuiltinRenderTextureType.CameraTarget, mat, 0);
        cmd.ReleaseTemporaryRT(SrcId);
    }
}
