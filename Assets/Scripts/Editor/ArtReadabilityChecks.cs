#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

public static class ArtReadabilityChecks
{
    public static void RunFogBuffers(FogComposite fog)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var tick = (Action)Delegate.CreateDelegate(typeof(Action), fog, typeof(FogComposite).GetMethod("LateUpdate", flags));
        var directions = typeof(FogComposite).GetField("ambientDirections", flags);
        var colors = typeof(FogComposite).GetField("ambient", flags);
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
                var mat = (Material)typeof(FogComposite).GetField("mat", flags).GetValue(fog);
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
        if (shader == null) shader = Shader.Find("Hidden/FogComposite");
        if (shader == null || !shader.isSupported || UnityEditor.ShaderUtil.ShaderHasError(shader))
            throw new Exception("Fog composite shader is unavailable or has errors.");
        var mat = new Material(shader);
        var src = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
        var mask = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
        var output = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        var pixel = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
        var previous = RenderTexture.active;
        try
        {
            FogComposite.ApplyLook(mat);
            mat.SetTexture("_FowMask", mask);
            mat.SetTexture("_CameraDepthTexture", Texture2D.whiteTexture);
            mat.SetVector("_ZBufferParams", new Vector4(0, 0, 0, .1f)); // any depth sample -> eye depth 10 m
            mat.SetVector("_WorldSpaceCameraPos", Vector4.zero);
            mat.SetVector("_FowMapBounds", new Vector4(-1000, -1000, 2000, 2000));
            foreach (string corner in new[] { "BL", "BR", "TL", "TR" }) mat.SetVector("_FogRay" + corner, Vector3.forward);
            mat.SetVector("_FogParams", new Vector4(0, 12, 250, 0)); // haze off: isolate the V/E grade
            mat.SetFloat("_StormFog", 0);
            Color Shade(Color scene, Color m)
            {
                src.SetPixel(0, 0, scene); src.Apply();
                mask.SetPixel(0, 0, m); mask.Apply();
                Graphics.Blit(src, output, mat, 0);
                RenderTexture.active = output;
                pixel.ReadPixels(new Rect(0, 0, 4, 4), 0, 0); pixel.Apply();
                return pixel.GetPixel(1, 1);
            }
            float Lum(Color c) => .2126f * c.r + .7152f * c.g + .0722f * c.b;
            float Chroma(Color c) => (c.maxColorComponent - Mathf.Min(c.r, Mathf.Min(c.g, c.b))) / Lum(c);
            Color grass = new Color(.18f, .32f, .08f), road = new Color(.45f, .36f, .25f);
            const string exploredPref = "set.fogExplored";
            bool hadPref = PlayerPrefs.HasKey(exploredPref);
            float savedPref = PlayerPrefs.GetFloat(exploredPref);
            try
            {
                foreach (float setting in new[] { GameSettings.FogExploredMin, .52f, GameSettings.FogExploredMax })
                {
                    PlayerPrefs.SetFloat(exploredPref, setting); GameSettings.ReloadPrefs();
                    FogComposite.ApplyLook(mat);
                    foreach (Color scene in new[] { grass, road })
                    {
                        Color visible = Shade(scene, new Color(0, 0, 0, 0)), explored = Shade(scene, new Color(0, 1, 0, 0));
                        float brightness = Mathf.LinearToGammaSpace(Lum(explored)) / Mathf.LinearToGammaSpace(Lum(scene));
                        float saturation = Chroma(explored) / Chroma(scene);
                        if (Mathf.Abs(visible.r - scene.r) + Mathf.Abs(visible.g - scene.g) + Mathf.Abs(visible.b - scene.b) > .002f)
                            throw new Exception("Fog composite changes visible ground: " + visible);
                        if (brightness < .45f || brightness > .60f || saturation > .35f)
                            throw new Exception($"Explored grade off target at {setting}: brightness {brightness:F3}, saturation {saturation:F3}.");
                        // The minimap grades its sRGB terrain on the CPU; it must land on the same displayed colour.
                        Color32 gpu = explored.gamma, cpu = FogComposite.GradeExplored(scene.gamma);
                        if (Mathf.Abs(gpu.r - cpu.r) > 2 || Mathf.Abs(gpu.g - cpu.g) > 2 || Mathf.Abs(gpu.b - cpu.b) > 2)
                            throw new Exception($"Minimap explored tone {cpu} differs from main view {gpu} at {setting}.");
                        Debug.Log($"[ArtReadabilityChecks] explored {setting:F2}: brightness {brightness:F3} saturation {saturation:F3} minimap {cpu} main {gpu}");
                    }
                }
            }
            finally
            {
                if (hadPref) PlayerPrefs.SetFloat(exploredPref, savedPref); else PlayerPrefs.DeleteKey(exploredPref); GameSettings.ReloadPrefs();
                FogComposite.ApplyLook(mat);
            }
            Color a = Shade(grass, Color.white), b = Shade(Color.white * 4, Color.white);
            if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > .0001f)
                throw new Exception("Unexplored shroud leaks scene colour: " + a + " vs " + b);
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
            output.Release();
            UnityEngine.Object.DestroyImmediate(output); UnityEngine.Object.DestroyImmediate(pixel);
            UnityEngine.Object.DestroyImmediate(src); UnityEngine.Object.DestroyImmediate(mask); UnityEngine.Object.DestroyImmediate(mat);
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
        Debug.Log("[ArtReadabilityChecks] PASS actual GPU fog V/E grade + shroud / friendly selection contrast / camera gap / cover parts");
    }
}
#endif
