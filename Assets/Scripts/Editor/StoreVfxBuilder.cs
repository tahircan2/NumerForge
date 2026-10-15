using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// R9-01: rebuilds the fire/smoke/explosion VFX prefabs from Free Fire VFX (Built-in CG shaders, used as is) and Unity
/// Particle Pack (URP materials swapped for Legacy particle materials, textures kept). Prefab names are unchanged, so
/// every <c>VfxPool.Play</c> caller stays as it is. Menu: Tools/CSE377/Art/Build R9-01 Store VFX.
/// </summary>
public static class StoreVfxBuilder
{
    private const string Out = "Assets/Art/Resources/VFX/";
    private const string Fire = "Assets/Vefects/Free Fire VFX/Particles/";
    private const string Pack = "Assets/UnityTechnologies/ParticlePack/EffectExamples/Fire & Explosion Effects/Prefabs/";
    private static readonly Dictionary<Material, Material> Converted = new Dictionary<Material, Material>();

    [MenuItem("Tools/CSE377/Art/Build R9-01 Store VFX")]
    public static void Build()
    {
        Converted.Clear();
        // Looping stage effects: used as authored (Free Fire), smoke variant = fire layers removed.
        Looping("Building_Fire", Fire + "VFX_Fire_01_Medium_Smoke.prefab");
        Looping("Building_Smoke", Fire + "VFX_Fire_01_Medium_Smoke.prefab", "Flames", "Flames Secondary", "Burning", "Burning Dark", "Sparkles", "Sparkles Handler", "Lights", "Heat Distortion");

        // One-shots (VfxPool): non-looping, scaled by the caller on top of the baked scale.
        // OV-30 edited the saved Siege_Impact prefab directly (the Particle Pack is no longer in the project): this smoke plus
        // the collapse's DustExplosion at 0.75 (life 0.7-1.4 s, 26 puffs) and its SandParticle as 40 falling clods.
        OneShot("Siege_Impact", Pack + "SmallExplosion.prefab", 0.7f, "Shockwave");
        OneShot("Building_Collapse", Pack + "DustExplosion.prefab", 1f, "Embers", "Shockwave");
        LingerDust("Building_Collapse");
        OneShot("Death_Dust", Pack + "DustExplosion.prefab", 0.6f, "Embers", "Shockwave", "SmallExplosion", "SandParticle");

        AssetDatabase.SaveAssets();
        Debug.Log("[StoreVfxBuilder] R9-01 prefabs built in " + Out);
    }

    private static void Looping(string name, string src, params string[] drop)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(src));
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Drop(go.transform, drop);
        Save(go, name);
    }

    private static void OneShot(string name, string src, float scale, params string[] drop)
    {
        var inner = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(src));
        PrefabUtility.UnpackPrefabInstance(inner, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Drop(inner.transform, drop);
        inner.transform.localScale = Vector3.one * scale;

        // VfxPool needs a ParticleSystem on the root; this one emits nothing and just parents the pack effect.
        var root = new GameObject();
        var rootPs = root.AddComponent<ParticleSystem>();
        rootPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = rootPs.main; main.loop = false; main.playOnAwake = false; main.duration = 1f; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var em = rootPs.emission; em.enabled = false;
        root.GetComponent<ParticleSystemRenderer>().enabled = false;
        inner.transform.SetParent(root.transform, false);
        inner.transform.localPosition = Vector3.zero; // pack prefabs sit at their demo-scene position

        foreach (var ps in inner.GetComponentsInChildren<ParticleSystem>(true))
        {
            var m = ps.main;
            m.loop = false; m.playOnAwake = false; m.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        foreach (var r in inner.GetComponentsInChildren<ParticleSystemRenderer>(true)) r.sharedMaterial = Builtin(r.sharedMaterial);
        Save(root, name);
    }

    // OV-30: the destroyed model sinks for ~1.6 s (BuildingFeedbackTween.Sink); the pack's 0.5-1 s puff was gone before it
    // started to fall. Slower, larger, longer-lived dust with two follow-up bursts keeps the cloud over the whole sink.
    private static void LingerDust(string name)
    {
        string path = Out + "PF_VFX_" + name + ".prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        var ps = root.transform.Find("DustExplosion").GetComponent<ParticleSystem>();
        var m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
        m.startSize = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
        m.gravityModifier = -0.03f;
        var e = ps.emission;
        e.SetBursts(new[] { new ParticleSystem.Burst(0f, 30), new ParticleSystem.Burst(0.3f, 18), new ParticleSystem.Burst(0.7f, 12) });
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
    }

    private static void Drop(Transform root, string[] names)
    {
        var set = new HashSet<string>(names);
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t != null && t != root && set.Contains(t.name)) Object.DestroyImmediate(t.gameObject);
    }

    // URP particle material -> Legacy particle material with the same texture; additive when its destination blend is One.
    private static Material Builtin(Material src)
    {
        if (src == null || !src.shader.name.StartsWith("Universal Render Pipeline")) return src;
        if (Converted.TryGetValue(src, out var done)) return done;
        bool additive = src.HasProperty("_DstBlend") && Mathf.Approximately(src.GetFloat("_DstBlend"), 1f);
        var tex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : null;
        var color = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white;
        string path = "Assets/Art/Materials/M_R9_" + src.name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Legacy Shaders/Particles/Additive")), path);
        m.shader = Shader.Find(additive ? "Legacy Shaders/Particles/Additive" : "Legacy Shaders/Particles/Alpha Blended");
        m.mainTexture = tex;
        m.SetColor("_TintColor", new Color(color.r * 0.5f, color.g * 0.5f, color.b * 0.5f, color.a * 0.5f)); // legacy neutral tint is 0.5
        m.SetFloat("_InvFade", 1f);
        EditorUtility.SetDirty(m);
        return Converted[src] = m;
    }

    private static void Save(GameObject go, string name)
    {
        go.name = "PF_VFX_" + name;
        Directory.CreateDirectory(Out);
        PrefabUtility.SaveAsPrefabAsset(go, Out + go.name + ".prefab");
        Object.DestroyImmediate(go);
    }
}
