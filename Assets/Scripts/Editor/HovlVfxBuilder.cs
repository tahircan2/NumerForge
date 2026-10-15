using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// R9-02: the 7 Number Essence operations, Age_Up, Tech_Done and Unit_Spawn rebuilt from Hovl Magic Effects (Built-in
/// "Particles/Standard Unlit"). Same prefab names as before. Hovl keeps its colour in each system's start colour, so
/// every effect is re-hued per operation (§11 table). Menu: Tools/CSE377/Art/Build R9-02 Hovl VFX.
/// </summary>
public static class HovlVfxBuilder
{
    private const string Out = "Assets/Art/Resources/VFX/";
    private const string Hovl = "Assets/Hovl Studio/Magic effects pack/Prefabs/";
    private const float MaxEmitSeconds = 1.5f;

    private static readonly Color Green = new Color(0.4f, 1f, 0.5f), Red = new Color(1f, 0.25f, 0.25f), Gold = new Color(1f, 0.8f, 0.25f),
        Blue = new Color(0.35f, 0.6f, 1f), Purple = new Color(0.75f, 0.35f, 1f), Cyan = new Color(0.4f, 0.95f, 1f);

    [MenuItem("Tools/CSE377/Art/Build R9-02 Hovl VFX")]
    public static void Build()
    {
        // (name, Hovl source, tint or null = as authored, target width in metres at scale 1; Hovl source widths measured at 0.8 s)
        Make("Op_Add", "Character auras/Healing", Green, 3f, 4.8f);
        Make("Op_Subtract", "Character auras/Debuff", Red, 3f, 15.4f);
        Make("Op_Multiply", "Character auras/Buff", Gold, 4f, 6.4f);
        Make("Op_Divide", "AoE effects/AoE slash blue", Blue, 4f, 15.4f);
        Make("Op_Power", "Character auras/Lightning aura", Purple, 3.5f, 4.8f);
        Make("Op_Derivative", "Character auras/Star aura", Blue, 3f, 4.8f);
        Make("Op_Measure", "Magic circles/Magic circle 2", Cyan, 7f, 14.4f);
        Make("Unit_Spawn", "Environment/Teleport", null, 2.5f, 4.3f);
        Make("Age_Up", "Hits and explosions/Holy hit", null, 8f, 5.4f);
        Make("Tech_Done", "Hits and explosions/Star hit", null, 4f, 5.4f);
        BuildNf04();
        SelectionMaterial();
        AssetDatabase.SaveAssets();
        Debug.Log("[HovlVfxBuilder] R9-02 + NF-04 prefabs built in " + Out);
    }

    // NF-04: persistent selection effects (looping, released by VfxPool when stopped) and the Hovl one-shots for hits,
    // sparks, dust, pings and gathering. `scale` is applied directly (Hovl authored sizes: circle 3 m, healing circle 8 m).
    private static void BuildNf04()
    {
        BuildSelection();
        Make("Building_Complete", null, 1.6f, 1f, false, "Hits and explosions/Holy hit", "Sparks/Sparks explode yellow");
        Make("Hit_Flash", null, 0.6f, 1f, false, "Hits and explosions/Stones hit");
        Make("Block_Spark", null, 0.6f, 1f, false, "Sparks/Sparks explode white");
        Make("Hammer_Spark", null, 0.5f, 1f, false, "Sparks/Sparks explode yellow");
        Make("Death_Dust", null, 0.35f, 1f, false, "Smoke effects/Dust puff");   // a puff at the feet, not a smoke screen over the squad
        Make("Construction_Dust", null, 1f, 1f, false, "Smoke effects/Dust ground");
        Make("Gather_Gold", null, 0.5f, 1f, false, "Sparks/Sparks explode yellow");
        Make("Gather_Food", null, 0.5f, 1f, false, "Sparks/Sparks explode green");
        Make("Deposit_Gold", null, 0.8f, 1f, false, "Sparks/Sparks flashing yellow");
        Make("Deposit_Food", null, 0.8f, 1f, false, "Sparks/Sparks flashing green");
        Make("Arrow_Impact", null, 0.5f, 1f, false, "Hits and explosions/Stones hit");
        Make("Bolt_Impact", null, 1f, 1f, false, "Hits and explosions/Electro hit");
        Make("Ping_Move", Green, 0.5f, 1f, false, "Magic circles/Magic circle");
        Make("Ping_Attack", Red, 0.5f, 1f, false, "Magic circles/Magic circle");
        Make("Ping_Gather", Gold, 0.5f, 1f, false, "Magic circles/Magic circle");
        Make("Ping_Obelisk", Cyan, 0.7f, 1f, false, "Magic circles/Magic circle 2");
    }

    // OV-31 edited the saved Select_* prefabs directly (the Hovl pack is no longer in the project): the rising "Sides" ring
    // is removed, rim sparks are 0.5× speed, 0.6× size and 0.4× count of what this build made.
    [MenuItem("Tools/CSE377/Art/Rebuild Selection VFX")]
    public static void BuildSelection()
    {
        Make("Select_Friendly", new Color(0.25f, 0.65f, 1f), 1f, 1f, true, "Magic circles/Magic circle");
        Make("Select_Enemy", new Color(1f, 0.2f, 0.2f), 1f, 1f, true, "Magic circles/Magic circle");
        Make("Select_Resource", Gold, 1f, 1f, true, "Magic circles/Healing circle");
        Make("Select_Pop", null, 1f, 1f, false, "Sparks/Sparks explode white");
        AssetDatabase.SaveAssets();
    }

    // Ground selection circle (SelectionVisualizer tints a copy per team colour).
    private static void SelectionMaterial()
    {
        string path = Out + "M_R9_SelectCircle.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Legacy Shaders/Particles/Additive")), path);
        m.shader = Shader.Find("Legacy Shaders/Particles/Additive");
        m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture>("Assets/Hovl Studio/Magic effects pack/Textures/MagicCircle2.png");
        m.renderQueue = 3050; // above the fog overlay, like the line ring
        EditorUtility.SetDirty(m);
    }

    private static void Make(string name, string src, Color? tint, float width, float sourceWidth) =>
        Make(name, tint, width, sourceWidth, false, src);

    private static void Make(string name, Color? tint, float width, float sourceWidth, bool persistent, params string[] srcs)
    {
        var inner = new GameObject("Hovl");
        foreach (var src in srcs)
        {
            var part = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Hovl + src + ".prefab"));
            PrefabUtility.UnpackPrefabInstance(part, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            part.transform.SetParent(inner.transform, false);
        }
        inner.transform.localScale = Vector3.one * (width / sourceWidth);

        // Pooled one-shots: no real Lights (one per pooled instance would pile up), no looping.
        foreach (var l in inner.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l);
        foreach (var ps in inner.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main;
            m.playOnAwake = false;
            if (!persistent) { m.duration = Mathf.Min(m.duration, MaxEmitSeconds); m.loop = false; }
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            if (name.StartsWith("Select_")) m.simulationSpeed *= 0.5f;
            if (name.StartsWith("Select_") && (name == "Select_Pop" || ps.GetComponent<ParticleSystemRenderer>().renderMode == ParticleSystemRenderMode.Stretch))
            {   // Hovl sparks fly 5-7 m/s and the effect scales with the unit/building: slow, short puffs that stay by the circle
                m.startSpeedMultiplier *= 0.06f;
                m.startSizeMultiplier *= 0.5f;
                m.startLifetimeMultiplier *= 0.6f;
            }
            var lights = ps.lights; lights.enabled = false;
            if (tint.HasValue && m.startColor.mode == ParticleSystemGradientMode.Color)
            {
                Color c = m.startColor.color;
                float v = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); // keep brightness, replace hue
                m.startColor = new Color(tint.Value.r * v, tint.Value.g * v, tint.Value.b * v, c.a);
            }
        }

        // VfxPool needs a ParticleSystem on the root; this one emits nothing.
        var root = new GameObject();
        var rootPs = root.AddComponent<ParticleSystem>();
        rootPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var rm = rootPs.main; rm.loop = false; rm.playOnAwake = false; rm.duration = 1f; if (name.StartsWith("Select_")) rm.simulationSpeed = .5f; rm.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var em = rootPs.emission; em.enabled = false;
        root.GetComponent<ParticleSystemRenderer>().enabled = false;
        inner.transform.SetParent(root.transform, false);

        if (persistent) root.AddComponent<SelectionTween>();
        root.name = "PF_VFX_" + name;
        Directory.CreateDirectory(Out);
        PrefabUtility.SaveAsPrefabAsset(root, Out + root.name + ".prefab");
        Object.DestroyImmediate(root);
    }
}
