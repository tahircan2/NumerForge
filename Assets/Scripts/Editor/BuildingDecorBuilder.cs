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
        var flame = ParticleMat("M_R7_Flame", "Legacy Shaders/Particles/Additive", Fx + "TinyFlame.tif");
        var smoke = ParticleMat("M_R7_Smoke", "Legacy Shaders/Particles/Alpha Blended", Fx + "SmokePuff.png");
        foreach (var type in Torched.Union(Chimneys))
        {
            string path = $"Assets/Art/Resources/Props/PF_DECOR_{type}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            if (Torched.Contains(type)) { Torch(root.transform, flame, 2.3f, 2.3f); Torch(root.transform, flame, -2.3f, 2.3f); }
            if (Chimneys.Contains(type)) Chimney(root.transform, smoke, type);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }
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

    private static void Torch(Transform root, Material flame, float x, float z)
    {
        var torch = new GameObject("Torch").transform;
        torch.SetParent(root, false); torch.localPosition = new Vector3(x, 0f, z);
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(pole.GetComponent<Collider>());
        pole.transform.SetParent(torch, false); pole.transform.localScale = new Vector3(0.14f, 0.45f, 0.14f); pole.transform.localPosition = Vector3.up * 0.45f;
        pole.GetComponent<Renderer>().sharedMaterial = Mat("M_KayKit_Hexagon_Atlas");

        var ps = Particles(torch, "Flame", flame, Vector3.up * 1.15f);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.8f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(1.0f, 1.4f); main.startColor = Color.white;
        var em = ps.emission; em.rateOverTime = 6f;
        // TinyFlame.tif is an 11x11 flipbook: without a sheet module the particle shows all 121 frames at once (an invisible smudge).
        var sheet = ps.textureSheetAnimation; sheet.enabled = true; sheet.mode = ParticleSystemAnimationMode.Grid;
        sheet.numTilesX = 11; sheet.numTilesY = 11; sheet.animation = ParticleSystemAnimationType.WholeSheet;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f)); sheet.cycleCount = 1;

        var lightGo = new GameObject("Light");
        lightGo.transform.SetParent(torch, false); lightGo.transform.localPosition = Vector3.up * 1.2f;
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point; l.range = 5f; l.color = new Color(1f, 0.62f, 0.28f); l.shadows = LightShadows.None;
        var so = new SerializedObject(lightGo.AddComponent<TorchLight>());
        so.FindProperty("flame").objectReferenceValue = ps.GetComponent<Renderer>();
        so.ApplyModifiedPropertiesWithoutUndo();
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
