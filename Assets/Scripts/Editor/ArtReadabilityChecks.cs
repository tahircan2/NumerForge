#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

public static class ArtReadabilityChecks
{
    public static void RunFogBuffers(VolumetricFog fog)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var tick = (Action)Delegate.CreateDelegate(typeof(Action), fog, typeof(VolumetricFog).GetMethod("LateUpdate", flags));
        var directions = typeof(VolumetricFog).GetField("ambientDirections", flags);
        var colors = typeof(VolumetricFog).GetField("ambient", flags);
        object originalDirections = directions.GetValue(fog), originalColors = colors.GetValue(fog);
        var previous = RenderSettings.ambientProbe;
        try
        {
            foreach (float strength in new[] { .2f, .8f })
            {
                var probe = new UnityEngine.Rendering.SphericalHarmonicsL2();
                probe.AddAmbientLight(Color.white * strength);
                RenderSettings.ambientProbe = probe;
                var expected = new Color[1];
                probe = RenderSettings.ambientProbe;
                probe.Evaluate(new[] { Vector3.up }, expected);
                tick(); tick();
                var mat = (Material)typeof(VolumetricFog).GetField("mat", flags).GetValue(fog);
                if (!ReferenceEquals(originalDirections, directions.GetValue(fog)) ||
                    !ReferenceEquals(originalColors, colors.GetValue(fog)) ||
                    (mat.GetColor("_FogAmbient") - expected[0] * RenderSettings.ambientIntensity).maxColorComponent > .0001f ||
                    (expected[0] * RenderSettings.ambientIntensity - mat.GetColor("_FogAmbient")).maxColorComponent > .0001f)
                    throw new Exception("Fog ambient buffers changed or stale probe lighting reached the material.");
            }
        }
        finally { RenderSettings.ambientProbe = previous; tick(); }
        Debug.Log("[ArtReadabilityChecks] PASS reused fog buffers / changing ambient probe");
    }

    public static void Run(Shader shader = null)
    {
        if (shader == null) shader = Shader.Find("Hidden/VolumetricFog");
        if (shader == null || !shader.isSupported || UnityEditor.ShaderUtil.ShaderHasError(shader))
            throw new Exception("Volumetric fog shader is unavailable or has errors.");
        var mat = new Material(shader);
        var noise = new Texture3D(1, 1, 1, TextureFormat.RGBA32, false);
        var output = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGBFloat);
        var pixel = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
        var previous = RenderTexture.active;
        Vector4 previousCamera = Shader.GetGlobalVector("_WorldSpaceCameraPos");
        try
        {
            noise.SetPixels(new[] { Color.white }); noise.Apply();
            mat.SetTexture("_FogNoise", noise);
            mat.SetTexture("_FowMask", Texture2D.whiteTexture);
            mat.SetTexture("_CameraDepthTexture", Texture2D.whiteTexture);
            mat.SetTexture("_NfCloudTex", Texture2D.whiteTexture);
            mat.SetVector("_FowMapBounds", new Vector4(-100, -100, 200, 200));
            foreach (string corner in new[] { "BL", "BR", "TL", "TR" })
                mat.SetVector("_FogRay" + corner, Vector3.forward);
            mat.SetVector("_FogSunDir", Vector3.down);
            mat.SetColor("_FogSunColor", Color.black);
            mat.SetColor("_FogAmbient", Color.white);
            mat.SetColor("_FogAlbedo", Color.white);
            mat.SetColor("_FogUnexploredAlbedo", Color.white);
            // Deliberately optically thick, even if the Editor supplies a near-plane depth texture.
            mat.SetVector("_FogParams", new Vector4(30, 16, 8, 10));
            Shader.SetGlobalVector("_WorldSpaceCameraPos", Vector4.zero);
            foreach (int steps in new[] { 12, 24 })
            {
                mat.SetVector("_FogParams2", new Vector4(.045f, .12f, steps, .03f));
                Graphics.Blit(Texture2D.blackTexture, output, mat, 0);
                RenderTexture.active = output;
                pixel.ReadPixels(new Rect(0, 0, 4, 4), 0, 0); pixel.Apply();
                Color result = pixel.GetPixel(1, 1);
                if (!float.IsFinite(result.r) || result.a >= .99f || result.a < 0 ||
                    Mathf.Abs(result.r + result.a - 1) > .002f ||
                    Mathf.Abs(result.g + result.a - 1) > .002f || Mathf.Abs(result.b + result.a - 1) > .002f)
                    throw new Exception("GPU fog fails energy conservation at " + steps + " steps: " + result);
            }
            foreach (string team in new[] { "Player1", "Player2" })
            {
                Color quiet = UnitSilhouette.CoverColor(team, false), emphasis = UnitSilhouette.CoverColor(team, true);
                if (quiet.a <= 0 || emphasis.a <= quiet.a || emphasis.a > 1 ||
                    (team == "Player1" ? quiet.b <= quiet.r : quiet.r <= quiet.b))
                    throw new Exception("Cover emphasis loses visibility or team identity.");
            }
        }
        finally
        {
            RenderTexture.active = previous;
            Shader.SetGlobalVector("_WorldSpaceCameraPos", previousCamera);
            output.Release();
            UnityEngine.Object.DestroyImmediate(output); UnityEngine.Object.DestroyImmediate(pixel);
            UnityEngine.Object.DestroyImmediate(noise); UnityEngine.Object.DestroyImmediate(mat);
        }
        if (!Application.isPlaying)
        {
            var cameras = UnityEngine.Object.FindObjectsByType<Camera>().Where(x => x.CompareTag("MainCamera")).ToArray();
            var cover = new GameObject("CoverCameraGapCheck").AddComponent<UnitSilhouette>();
            try
            {
                foreach (var camera in cameras) camera.tag = "Untagged";
                typeof(UnitSilhouette).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(cover, null);
            }
            finally
            {
                foreach (var camera in cameras) if (camera != null) camera.tag = "MainCamera";
                UnityEngine.Object.DestroyImmediate(cover.gameObject);
            }
        }
        foreach (string type in new[] { "Worker", "Spearman", "Archer", "Cavalry", "NumericAdept", "Siege" })
        {
            var unit = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Units/PF_UNIT_" + type));
            try
            {
                var kept = UnitSilhouette.MainRenderers(unit).Select(r => r.name).ToArray();
                if (kept.Length == 0 || kept.Any(n => n.Contains("Cape")) || (type == "Cavalry" && !kept.Contains("Horse")))
                    throw new Exception($"Cover silhouette of {type} keeps [{string.Join(", ", kept)}].");
            }
            finally { UnityEngine.Object.DestroyImmediate(unit); }
        }
        Debug.Log("[ArtReadabilityChecks] PASS actual GPU fog energy / friendly selection contrast / camera gap / cover parts");
    }
}
#endif
