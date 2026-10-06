using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Presentation-only volumetric fog on the main camera: ray-marches a world-space fog volume driven by the global
/// _FowMask (see FogOfWarManager) after opaque + transparent geometry. Medium = quarter res / 12 steps,
/// High and up = half res / 24 steps; below Medium the flat FogOfWarOverlay stays.
/// </summary>
[RequireComponent(typeof(Camera))]
public class VolumetricFog : MonoBehaviour
{
    public static bool Active { get; private set; }

    private const int NoiseSize = 64;
    public static float BaseHaze = 0.03f; // share of full fog density laid over the whole map: aerial depth + light shafts
    private static readonly int RtId = Shader.PropertyToID("_VolFogRT");

    private Camera cam;
    private Material mat;
    private CommandBuffer cmd;
    private Texture3D noise;
    private Light sun;
    private readonly Vector3[] corners = new Vector3[4];
    private readonly Vector3[] ambientDirections = { Vector3.up };
    private readonly Color[] ambient = new Color[1];

    private void OnEnable()
    {
        cam = GetComponent<Camera>();
        Shader sh = Shader.Find("Hidden/VolumetricFog");
        if (sh == null || !sh.isSupported) return;
        mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        noise = BuildNoise();
        mat.SetTexture("_FogNoise", noise);
        Shader.SetGlobalTexture("_NfCloudTex", Texture2D.whiteTexture); // WorldLighting replaces it with the cloud map once it exists
        cmd = new CommandBuffer { name = "VolumetricFog" };
        cam.AddCommandBuffer(CameraEvent.AfterForwardAlpha, cmd);
        cam.depthTextureMode |= DepthTextureMode.Depth;
    }

    private void OnDisable()
    {
        Active = false;
        if (cmd != null) { cam.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, cmd); cmd.Release(); cmd = null; }
        if (mat != null) Destroy(mat);
        if (noise != null) Destroy(noise);
    }

    private void LateUpdate()
    {
        if (cmd == null) return;
        int level = QualitySettings.GetQualityLevel();
        int mode = level >= 3 ? 2 : level == 2 ? 1 : 0;
        Active = mode > 0;
        cmd.Clear();
        if (mode == 0) return;

        if (sun == null) sun = RenderSettings.sun != null ? RenderSettings.sun : FindAnyObjectByType<Light>();
        Transform t = cam.transform;
        cam.CalculateFrustumCorners(new Rect(0, 0, 1, 1), 1f, Camera.MonoOrStereoscopicEye.Mono, corners);
        mat.SetVector("_FogRayBL", t.TransformVector(corners[0]));
        mat.SetVector("_FogRayTL", t.TransformVector(corners[1]));
        mat.SetVector("_FogRayTR", t.TransformVector(corners[2]));
        mat.SetVector("_FogRayBR", t.TransformVector(corners[3]));

        Vector3 sunDir = sun != null ? sun.transform.forward : Vector3.down;
        Color sunCol = sun != null ? sun.color * sun.intensity : Color.white;
        var probe = RenderSettings.ambientProbe;
        probe.Evaluate(ambientDirections, ambient);
        mat.SetVector("_FogSunDir", sunDir);
        mat.SetColor("_FogSunColor", sunCol);
        mat.SetColor("_FogAmbient", ambient[0] * RenderSettings.ambientIntensity);
        mat.SetColor("_FogAlbedo", new Color(0.62f, 0.68f, 0.78f));
        mat.SetColor("_FogUnexploredAlbedo", new Color(0.12f, 0.17f, 0.24f));
        mat.SetVector("_FogParams", new Vector4(0.3f, 16f, 8f, 250f));
        mat.SetVector("_FogParams2", new Vector4(0.045f, 0.12f, mode == 2 ? 24 : 12, BaseHaze));
        mat.SetVector("_FogWind", new Vector3(1.5f, 0f, 0.6f));

        int div = mode == 2 ? 2 : 4;
        cmd.GetTemporaryRT(RtId, Mathf.Max(1, cam.pixelWidth / div), Mathf.Max(1, cam.pixelHeight / div), 0,
            FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        cmd.Blit(BuiltinRenderTextureType.None, RtId, mat, 0);
        cmd.Blit(RtId, BuiltinRenderTextureType.CameraTarget, mat, 1);
        cmd.ReleaseTemporaryRT(RtId);
    }

    // Tileable value-noise fbm (3 octaves) so wind scrolling never shows a seam.
    private static Texture3D BuildNoise()
    {
        var data = new byte[NoiseSize * NoiseSize * NoiseSize];
        int[] periods = { 4, 8, 16 };
        float[] weights = { 0.5f, 0.3f, 0.2f };
        for (int z = 0; z < NoiseSize; z++)
        for (int y = 0; y < NoiseSize; y++)
        for (int x = 0; x < NoiseSize; x++)
        {
            float v = 0;
            for (int o = 0; o < 3; o++) v += weights[o] * Lattice(x, y, z, periods[o]);
            data[(z * NoiseSize + y) * NoiseSize + x] = (byte)(Mathf.Clamp01(v) * 255f);
        }
        var tex = new Texture3D(NoiseSize, NoiseSize, NoiseSize, TextureFormat.R8, false)
            { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        tex.SetPixelData(data, 0);
        tex.Apply(false, true);
        return tex;
    }

    private static float Lattice(int x, int y, int z, int period)
    {
        float s = (float)period / NoiseSize;
        float fx = x * s, fy = y * s, fz = z * s;
        int ix = (int)fx, iy = (int)fy, iz = (int)fz;
        float ux = Smooth(fx - ix), uy = Smooth(fy - iy), uz = Smooth(fz - iz);
        float Hash(int a, int b, int c)
        {
            uint h = (uint)((a % period) * 73856093 ^ (b % period) * 19349663 ^ (c % period) * 83492791 ^ period * 2654435);
            h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
            return (h & 0xFFFF) / 65535f;
        }
        float L(int dz, int dy, float tx) =>
            Mathf.Lerp(Hash(ix, iy + dy, iz + dz), Hash(ix + 1, iy + dy, iz + dz), tx);
        float y0 = Mathf.Lerp(L(0, 0, ux), L(0, 1, ux), uy);
        float y1 = Mathf.Lerp(L(1, 0, ux), L(1, 1, ux), uy);
        return Mathf.Lerp(y0, y1, uz);
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);
}
