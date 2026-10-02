using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// R7-03: visual-only prop clusters per building (Resources/Props/PF_DECOR_BuildingType). Positions are metres from
/// the building centre on flat ground, heights are target metres; WorldDecorator hangs the cluster under the stage visual.
/// </summary>
public static class BuildingDecorBuilder
{
    private const string Src = "Assets/Art/Source/";
    private const string Pt = "Assets/Polytope Studio/Lowpoly_Environments/Prefabs/";

    private readonly struct Item
    {
        public readonly string Key; public readonly float Height, X, Z, Yaw;
        public Item(string key, float height, float x, float z, float yaw) { Key = key; Height = height; X = x; Z = z; Yaw = yaw; }
    }

    private static Item I(string key, float h, float x, float z, float yaw = 0f) => new Item(key, h, x, z, yaw);

    [MenuItem("Tools/CSE377/Art/Build R7-03 Building Decor")]
    public static void Build()
    {
        Directory.CreateDirectory("Assets/Art/Resources/Props");
        foreach (var pack in new[] { "Quaternius_RPGPack", "Quaternius_FarmBuildings" })
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { Src + pack }))
            {
                var imp = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g));
                if (imp.materialImportMode == ModelImporterMaterialImportMode.ImportStandard) continue;
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                imp.SaveAndReimport();
            }

        Save("TownCenter",
            I("F/Well", 1.7f, 3.4f, -1.2f), I("R/Barrel", 0.8f, 3.2f, 1.4f), I("R/Barrel", 0.7f, 3.7f, 1.9f, 40f),
            I("K/wheelbarrow", 0.8f, -3.4f, 1.6f, 40f), I("K/crate_A_big", 0.8f, -3.2f, -1.8f), I("K/sack", 0.5f, -3.7f, -1.1f, 20f),
            I("C/Corn_4", 0.8f, -1.6f, -3.9f), I("C/Corn_4", 0.8f, -0.5f, -3.9f, 60f), I("C/Corn_4", 0.8f, 0.6f, -3.9f, 120f), I("C/Corn_4", 0.8f, 1.7f, -3.9f, 20f));
        Save("Barracks",
            I("R/Barrel", 0.8f, 2.7f, 0.6f), I("R/Shield", 1.0f, 2.8f, -0.7f, -90f), I("R/Sword", 1.1f, 2.7f, -1.4f, 30f),
            I("K/crate_A_big", 0.8f, -2.7f, 0.8f), I("PV/PT_Modular_Fence_Wood_01", 1.0f, 0f, -2.8f), I("PV/PT_Modular_Fence_Wood_01", 1.0f, -1.9f, -2.8f));
        Save("ArcheryRange",
            I("R/Barrel", 0.8f, 2.6f, 0.8f), I("B/Wood_Planks_Stack_Small", 0.5f, -2.7f, 0.5f), I("R/Shield", 1.2f, 2.9f, -0.9f, -90f),
            I("R/Shield", 1.2f, 2.9f, -1.9f, -90f), I("PV/PT_Modular_Fence_Wood_01", 1.0f, 0f, -2.8f));
        Save("Stable",
            I("HORSE", 1.6f, 2.7f, 0.9f, 120f), I("HORSE", 1.5f, 2.9f, -0.8f, 70f),
            I("K/sack", 0.5f, -2.7f, 1.0f, 30f), I("K/bucket_water", 0.5f, -2.6f, -0.6f), I("PV/PT_Modular_Fence_Wood_02", 1.0f, 0.5f, 2.8f));
        Save("SiegeWorkshop",
            I("B/Wood_Log_Stack", 0.9f, 2.7f, 0.5f), I("B/Wood_Planks_Stack_Small", 0.5f, -2.7f, 1.0f), I("R/Barrel", 0.8f, 2.5f, -1.4f),
            I("B/Stone_Chunks_Small", 0.5f, -2.6f, -1.2f), I("B/Wood_Log_Stack", 0.8f, 0.5f, -2.9f, 30f));
        Save("Observatory",
            I("R/Staff", 1.6f, 2.1f, 0.4f), I("R/Scroll", 0.7f, -2.1f, 0.5f), I("K/crate_open", 0.6f, 2.0f, -1.1f), I("K/sack", 0.5f, -2.0f, -1.2f));
        Save("Academy",
            I("R/AnimatedChest", 0.8f, 2.7f, 0.7f, -90f), I("R/Book", 0.3f, -2.6f, 0.6f), I("R/Scroll", 0.8f, -2.7f, -0.7f),
            I("PT/Trees/PT_Fruit_Tree_01_green", 3.0f, -3.0f, 2.2f), I("K/bucket_water", 0.5f, 2.6f, -1.2f));
        AssetDatabase.SaveAssets();
    }

    // R7-04: torch pairs and chimney smoke, added to the decor prefabs. Pack textures on Built-in particle shaders
    // (the Particle Pack's own materials are URP-only and render pink here).
    private const string Fx = "Assets/Art/Source/UnityParticlePack/";
    private static readonly string[] Torched = { "TownCenter", "Barracks", "ArcheryRange", "Observatory", "Academy" };
    private static readonly string[] Chimneys = { "TownCenter", "Barracks", "SiegeWorkshop" };

    [MenuItem("Tools/CSE377/Art/Build R7-04 Settlement Life")]
    public static void BuildLife()
    {
        Build();
        var smoke = ParticleMat("M_R7_Smoke", "Legacy Shaders/Particles/Alpha Blended", Fx + "SmokePuff.png");
        var glow = ParticleMat("M_W1_Ember", "Legacy Shaders/Particles/Additive", "Assets/Art/Resources/UI/NF_Glow.png");
        var flames = ParticleMat("M_W1_Flame", "Legacy Shaders/Particles/Additive", "Assets/Art/Resources/VFX/T_W1_FlameSheet.png");
        var torch = BuildTorchPrefab(flames, glow, smoke);
        foreach (var type in Torched.Union(Chimneys))
        {
            string path = $"Assets/Art/Resources/Props/PF_DECOR_{type}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            if (Torched.Contains(type)) { AddTorch(root.transform, torch, 2.3f, 2.3f); AddTorch(root.transform, torch, -2.3f, 2.3f); }
            if (Chimneys.Contains(type)) Chimney(root.transform, smoke, type);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
        BuildFirePrefab();
        AssetDatabase.SaveAssets();
    }

    private static Material ParticleMat(string name, string shader, string texPath)
    {
        string path = "Assets/Art/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find(shader)), path);
        m.shader = Shader.Find(shader);
        m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    private static ParticleSystem Particles(Transform parent, string name, Material m, Vector3 pos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.playOnAwake = true; main.maxParticles = 40; main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 6f; shape.radius = 0.04f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return ps;
    }

    // W-01: a brazier fire: hot coals, a flame flipbook, a soft halo, rising embers and thin smoke, plus a flickering warm
    // light. The flame sheet is procedural (docs/assets/build_fire_art.py): 8x8 frames, flame sits on the bottom edge.
    private static Material Solid(string name, Color albedo, float metallic, float smooth, Color emission)
    {
        string path = "Assets/Art/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Standard")), path);
        m.color = albedo; m.SetFloat("_Metallic", metallic); m.SetFloat("_Glossiness", smooth);
        m.SetColor("_EmissionColor", emission);
        if (emission.maxColorComponent > 0f) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m);
        return m;
    }

    // The torch is one prefab, nested into every decor cluster (the particle YAML is large, and one source keeps the look in sync).
    private static GameObject BuildTorchPrefab(Material flame, Material glow, Material smoke)
    {
        var iron = Solid("M_W1_Iron", new Color(0.13f, 0.12f, 0.12f), 0.7f, 0.35f, Color.black);
        var coals = Solid("M_W1_Coals", new Color(0.12f, 0.04f, 0.02f), 0f, 0.1f, new Color(1f, 0.3f, 0.06f) * 1.1f);
        var rootGo = new GameObject("PF_PROP_Torch");
        var torch = rootGo.transform;
        Part(torch, PrimitiveType.Cylinder, new Vector3(0.12f, 0.45f, 0.12f), Vector3.up * 0.45f, iron);
        Part(torch, PrimitiveType.Cylinder, new Vector3(0.36f, 0.05f, 0.36f), Vector3.up * 0.93f, iron);
        Part(torch, PrimitiveType.Cylinder, new Vector3(0.3f, 0.02f, 0.3f), Vector3.up * 0.965f, coals);

        var fire = Fire(torch, Vector3.up * 0.97f, 1f, 0.34f, flame, glow, smoke);

        var lightGo = new GameObject("Light");
        lightGo.transform.SetParent(torch, false); lightGo.transform.localPosition = Vector3.up * 1.3f;
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point; l.range = 7f; l.color = new Color(1f, 0.6f, 0.26f); l.shadows = LightShadows.None;
        var so = new SerializedObject(lightGo.AddComponent<TorchLight>());
        so.FindProperty("flame").objectReferenceValue = fire.GetComponent<Renderer>();
        so.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(rootGo, "Assets/Art/Resources/Props/PF_PROP_Torch.prefab");
        Object.DestroyImmediate(rootGo);
        return prefab;
    }

    private static void AddTorch(Transform root, GameObject torchPrefab, float x, float z)
    {
        var t = (GameObject)PrefabUtility.InstantiatePrefab(torchPrefab, root);
        t.transform.localPosition = new Vector3(x, 0f, z);
    }

    // One fire: flame flipbook standing on `at`, soft halo, rising embers, thin smoke. `k` scales sizes and heights.
    private static ParticleSystem Fire(Transform parent, Vector3 at, float k, float haloAlpha, Material flame, Material glow, Material smoke)
    {
        var fire = Particles(parent, "Flame", flame, at);
        var main = fire.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.4f); main.startSpeed = 0f;
        main.startSize3D = true; // the flame fills about half of its frame's width, so the card is wider than tall
        main.startSizeX = new ParticleSystem.MinMaxCurve(1.5f * k, 1.95f * k);
        main.startSizeY = new ParticleSystem.MinMaxCurve(1.15f * k, 1.5f * k);
        main.startSizeZ = new ParticleSystem.MinMaxCurve(1f);
        main.startColor = Color.white;
        var em = fire.emission; em.rateOverTime = 4.2f;
        var fshape = fire.shape; fshape.enabled = false;
        fire.GetComponent<ParticleSystemRenderer>().pivot = new Vector3(0f, 0.46f, 0f); // flame stands on its base, not centred on it
        var sheet = fire.textureSheetAnimation; sheet.enabled = true; sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = 8; sheet.numTilesY = 8; sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f)); sheet.cycleCount = 1;
        sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 1f);
        Fade(fire, Color.white, Color.white, new Color(1f, 0.85f, 0.7f), 0.9f);
        Size(fire, 0.9f, 1.05f, 0.8f);

        var halo = Particles(parent, "Halo", glow, at + Vector3.up * 0.45f * k);
        main = halo.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.4f); main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(2.4f * k, 3.2f * k); main.startColor = Color.white;
        em = halo.emission; em.rateOverTime = 1.4f;
        var hshape = halo.shape; hshape.enabled = false;
        Fade(halo, new Color(1f, 0.6f, 0.25f), new Color(1f, 0.55f, 0.2f), new Color(1f, 0.4f, 0.12f), haloAlpha);
        Size(halo, 0.8f, 1f, 0.85f);

        var embers = Particles(parent, "Embers", glow, at + Vector3.up * 0.1f * k);
        main = embers.main;
        main.maxParticles = 30; main.gravityModifier = -0.1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f * k, 1.4f * k);
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f * k, 0.15f * k); main.startColor = Color.white;
        em = embers.emission; em.rateOverTime = 6f;
        var eshape = embers.shape; eshape.angle = 22f; eshape.radius = 0.1f * k;
        Fade(embers, new Color(1f, 0.85f, 0.45f), new Color(1f, 0.45f, 0.1f), new Color(0.4f, 0.05f, 0f), 1f);
        Size(embers, 1f, 0.8f, 0.2f);
        Sway(embers, 0.55f);

        var wisp = Particles(parent, "Smoke", smoke, at + Vector3.up * 0.55f * k);
        main = wisp.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.4f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f * k, 0.8f * k);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f * k, 0.75f * k); main.startColor = new Color(0.36f, 0.34f, 0.33f, 0.22f);
        em = wisp.emission; em.rateOverTime = 1.6f;
        Fade(wisp, Color.white, Color.white, Color.white, 1f);
        Size(wisp, 0.6f, 1.2f, 2.1f);
        Sway(wisp, 0.3f);
        return fire;
    }

    // Burning-building flame (WorldDecorator, heavy damage): the same fire, about twice the size, no pole.
    [MenuItem("Tools/CSE377/Art/Build W-01 Fire Prefab")]
    public static void BuildFirePrefab()
    {
        var root = new GameObject("PF_VFX_Fire_Flame");
        Fire(root.transform, Vector3.zero, 2f, 0.16f, ParticleMat("M_W1_Flame", "Legacy Shaders/Particles/Additive", "Assets/Art/Resources/VFX/T_W1_FlameSheet.png"),
            ParticleMat("M_W1_Ember", "Legacy Shaders/Particles/Additive", "Assets/Art/Resources/UI/NF_Glow.png"),
            ParticleMat("M_R7_Smoke", "Legacy Shaders/Particles/Alpha Blended", Fx + "SmokePuff.png"));
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Art/Resources/VFX/PF_VFX_Fire_Flame.prefab");
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
    }

    private static void Part(Transform parent, PrimitiveType type, Vector3 scale, Vector3 pos, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false); go.transform.localScale = scale; go.transform.localPosition = pos;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // Colour over life: a, b, c across the lifetime; alpha ramps in fast and out to nothing.
    private static void Fade(ParticleSystem ps, Color a, Color b, Color c, float peak)
    {
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 0.45f), new GradientColorKey(c, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, 0.12f), new GradientAlphaKey(peak * 0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
    }

    private static void Size(ParticleSystem ps, float start, float mid, float end)
    {
        var size = ps.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, start), new Keyframe(0.3f, mid), new Keyframe(1f, end)));
    }

    private static void Sway(ParticleSystem ps, float strength)
    {
        var n = ps.noise; n.enabled = true; n.strength = strength; n.frequency = 1.2f; n.scrollSpeed = 0.8f; n.quality = ParticleSystemNoiseQuality.Low;
    }

    private static void Chimney(Transform root, Material smoke, string type)
    {
        var b = BoundsOf(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/Resources/Buildings/PF_BLD_{type}_Blue.prefab"));
        var ps = Particles(root, "ChimneySmoke", smoke, new Vector3(b.extents.x * 0.35f, b.size.y * 0.95f, -b.extents.z * 0.2f));
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 4.5f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.6f); main.startColor = new Color(0.8f, 0.8f, 0.8f, 0.35f);
        var em = ps.emission; em.rateOverTime = 3f;
        var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.2f));
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0.3f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0f);
    }

    private static GameObject Load(string key, out Material forced)
    {
        forced = null;
        string path;
        if (key.StartsWith("K/")) { path = Src + "KayKit_MedievalHexagon/Props/" + key.Substring(2) + ".fbx"; forced = Mat("M_KayKit_Hexagon_Atlas"); }
        else if (key.StartsWith("B/")) { path = Src + "KayKit_ResourceBits/" + key.Substring(2) + ".fbx"; forced = Mat("M_KayKit_ResourceBits_Atlas"); }
        else if (key.StartsWith("R/")) path = Src + "Quaternius_RPGPack/" + key.Substring(2) + ".fbx";
        else if (key.StartsWith("F/")) path = Src + "Quaternius_FarmBuildings/" + key.Substring(2) + ".fbx";
        else if (key.StartsWith("C/")) path = Src + "Quaternius_Crops/" + key.Substring(2) + ".fbx";
        else if (key.StartsWith("PV/")) path = "Assets/Polytope Studio/Lowpoly_Village/Prefabs/Modular/Fence/" + key.Substring(3) + ".prefab";
        else if (key.StartsWith("PT/")) path = Pt + key.Substring(3) + ".prefab";
        else if (key == "HORSE") path = "Assets/Art/Resources/Units/PF_UNIT_Cavalry.prefab";
        else throw new FileNotFoundException(key);
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null) throw new FileNotFoundException(path);
        return go;
    }

    private static Material Mat(string n) => AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/" + n + ".mat");

    private static void Save(string type, params Item[] items)
    {
        var root = new GameObject("PF_DECOR_" + type);
        foreach (var it in items)
        {
            var src = Load(it.Key, out var forced);
            GameObject go;
            if (it.Key == "HORSE")
            {
                // The cavalry's seated-horse rig (Animator on "Mount"), copied out of the unit prefab so it idles.
                go = Object.Instantiate(src.transform.Find("Mount").gameObject, root.transform);
                go.name = "Horse";
            }
            else go = (GameObject)PrefabUtility.InstantiatePrefab(src, root.transform);

            if (forced != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    var m = r.sharedMaterials;
                    for (int i = 0; i < m.Length; i++) m[i] = forced;
                    r.sharedMaterials = m;
                }
            // Fit by target height, stand on y = 0, centre on (X, Z): independent of each FBX's import scale and pivot.
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0f, it.Yaw, 0f) * go.transform.localRotation;
            var b = BoundsOf(go);
            go.transform.localScale *= it.Height / Mathf.Max(b.size.y, 0.001f);
            b = BoundsOf(go);
            go.transform.position += new Vector3(it.X - b.center.x, -b.min.y, it.Z - b.center.z);
        }
        foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        PrefabUtility.SaveAsPrefabAsset(root, $"Assets/Art/Resources/Props/PF_DECOR_{type}.prefab");
        Object.DestroyImmediate(root);
    }

    private static Bounds BoundsOf(GameObject go)
    {
        var b = new Bounds(); bool first = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r.name.EndsWith("LOD1") || r.name.EndsWith("LOD2")) continue;
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        return b;
    }
}
