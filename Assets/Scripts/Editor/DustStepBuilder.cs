using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Soft ground dust for hooves and wheels: Resources/VFX/PF_VFX_Dust_Step (a one-shot puff that VfxPool plays) with its own
/// soft-circle texture and a Legacy alpha-blended particle material, so it needs no asset pack.
/// </summary>
public static class DustStepBuilder
{
    private const string Dir = "Assets/Art/Resources/VFX/";
    private const string TexPath = "Assets/Art/Textures/T_Dust_Soft.png";
    private const string MatPath = "Assets/Art/Materials/M_Dust_Soft.mat";

    [MenuItem("Tools/CSE377/Art/Build Dust Step VFX")]
    public static void Build()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TexPath));
        Directory.CreateDirectory(Path.GetDirectoryName(MatPath));
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                // irregular puff: a few lobes keep it from reading as a perfect disc
                float lobe = 0.93f + 0.07f * Mathf.Sin(Mathf.Atan2(y - n * 0.5f, x - n * 0.5f) * 5f);
                float a = Mathf.Clamp01(1f - d / lobe);
                a = a * a * (3f - 2f * a);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        File.WriteAllBytes(TexPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(TexPath);
        var imp = (TextureImporter)AssetImporter.GetAtPath(TexPath);
        imp.alphaIsTransparency = true; imp.mipmapEnabled = false; imp.wrapMode = TextureWrapMode.Clamp;
        imp.SaveAndReimport();

        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null) { mat = new Material(Shader.Find("Legacy Shaders/Particles/Alpha Blended")); AssetDatabase.CreateAsset(mat, MatPath); }
        mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
        mat.SetColor("_TintColor", new Color(0.62f, 0.54f, 0.42f, 0.5f)); // dry-earth tan; alpha 0.5 is the shader's neutral tint
        EditorUtility.SetDirty(mat);

        var glow = AssetDatabase.LoadAssetAtPath<Material>(Dir + "M_Ambient_Glow.mat");
        if (glow == null) { glow = new Material(Shader.Find("Legacy Shaders/Particles/Additive")); AssetDatabase.CreateAsset(glow, Dir + "M_Ambient_Glow.mat"); }
        glow.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
        glow.SetColor("_TintColor", new Color(0.7f, 0.7f, 0.7f, 0.7f));
        EditorUtility.SetDirty(glow);

        var go = new GameObject("PF_VFX_Dust_Step");
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false; main.playOnAwake = false; main.duration = 0.3f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(1f, 1f, 1f, 0.85f);
        main.gravityModifier = -0.04f; // dust drifts up a little
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 12;
        var em = ps.emission; em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 4, 6) });
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = 0.18f; shape.rotation = new Vector3(-90f, 0f, 0f);
        var size = ps.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(1f, 1.6f)));
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.1f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        string path = Dir + "PF_VFX_Dust_Step.prefab";
        AssetDatabase.DeleteAsset(path);
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        Debug.Log("[DustStepBuilder] built " + path);
    }
}
