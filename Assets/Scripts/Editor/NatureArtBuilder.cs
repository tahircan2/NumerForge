using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// V5 nature and resource art (docs/assets/ART_PIPELINE.md §6): visual-only prefabs. Resource nodes have three stages
/// (Full/Medium/Low; a depleted node is switched off by gameplay), nature is scattered by WorldDecorator, carry props
/// ride on the worker's back. Piece scale is baked into the child because runtime scatter overwrites the root scale.
/// </summary>
public static class NatureArtBuilder
{
    private const string Src = "Assets/Art/Source/";
    private const string MatDir = "Assets/Art/Materials/";
    private const string ResDir = "Assets/Art/Resources/";

    private const string Forest = "KayKit_Forest/", Bits = "KayKit_ResourceBits/", Mega = "Quaternius_NatureMegaKit/", Crops = "Quaternius_Crops/";

    private const string PtRoot = "Assets/Polytope Studio/Lowpoly_Environments/Prefabs/";
    private const string PtTag = "PT/";

    private readonly struct Piece
    {
        public readonly string File; public readonly Vector3 Pos; public readonly float Yaw; public readonly float Scale;
        public readonly bool ByExtent; public readonly Material Mat;
        public Piece(string file, float x = 0f, float z = 0f, float yaw = 0f, float scale = 1f, bool byExtent = false, Material mat = null)
        { File = file; Pos = new Vector3(x, 0f, z); Yaw = yaw; Scale = scale; ByExtent = byExtent; Mat = mat; }
    }

    // MegaKit FBX material name -> texture; leaf-like sheets need alpha cutout.
    private static readonly Dictionary<string, (string tex, bool cutout)> MegaMats = new Dictionary<string, (string, bool)>
    {
        ["Bark_NormalTree"] = ("Bark_NormalTree", false), ["Leaves_NormalTree"] = ("Leaves_NormalTree", true),
        ["Leaves_Pine"] = ("Leaf_Pine", true), ["Leaves_TwistedTree"] = ("Leaves_TwistedTree", true),
        ["Material"] = ("Leaves_TwistedTree", true), ["Rocks"] = ("Rocks_Diffuse", false),
        ["Flowers"] = ("Flowers", true), ["Leaves"] = ("Leaves", true), ["Grass"] = ("Grass", true),
        ["Mushrooms"] = ("Mushrooms", true),
    };

    private static Material forestAtlas, bitsAtlas;
    private static readonly Dictionary<string, Material> megaMats = new Dictionary<string, Material>();

    private static readonly string[] RingTrees = { "PF_NAT_TreeCommon", "PF_NAT_Pine", "PF_NAT_TreeStylized" };

    public static void ConfigureRingTreeLods(GameObject root)
    {
        if (System.Array.IndexOf(RingTrees, root.name) < 0) return;
        foreach (var group in root.GetComponentsInChildren<LODGroup>())
        {
            var lods = group.GetLODs();
            if (lods.Length != 3) throw new System.InvalidOperationException("Ring tree must retain its three authored meshes.");
            lods[0].screenRelativeTransitionHeight = .3f;
            lods[1].screenRelativeTransitionHeight = .12f;
            lods[2].screenRelativeTransitionHeight = .005f;
            for (int i = 0; i < lods.Length; i++) lods[i].fadeTransitionWidth = .15f;
            group.SetLODs(lods);
            group.fadeMode = LODFadeMode.CrossFade;
            group.animateCrossFading = true;
        }
    }

    [MenuItem("Tools/CSE377/Art/Tune Ring Tree LODs")]
    public static void TuneRingTreeLods()
    {
        foreach (var name in RingTrees)
        {
            string path = ResDir + "Nature/" + name + ".prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try { ConfigureRingTreeLods(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        VerifyRingTreeLods();
    }

    public static void VerifyRingTreeLods()
    {
        foreach (var name in RingTrees)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(ResDir + "Nature/" + name + ".prefab");
            var groups = root.GetComponentsInChildren<LODGroup>();
            if (groups.Length != 1) throw new System.Exception("Missing authored tree LOD group: " + name);
            var group = groups[0]; var lods = group.GetLODs();
            long previous = long.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                long triangles = 0;
                foreach (var renderer in lods[i].renderers)
                {
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    for (int s = 0; s < mesh.subMeshCount; s++) triangles += mesh.GetIndexCount(s) / 3;
                    foreach (var material in renderer.sharedMaterials)
                        if (!material.enableInstancing || ShaderUtil.ShaderHasError(material.shader)) throw new System.Exception("Tree material cannot instance/render.");
                }
                if (triangles <= 0 || triangles >= previous) throw new System.Exception("Tree LOD does not reduce geometry.");
                previous = triangles;
            }
            if (lods[0].screenRelativeTransitionHeight != .3f || lods[1].screenRelativeTransitionHeight != .12f ||
                lods[2].screenRelativeTransitionHeight != .005f || group.fadeMode != LODFadeMode.CrossFade || !group.animateCrossFading)
                throw new System.Exception("Tree LOD thresholds/fade changed.");
        }
        Debug.Log("[NatureArtBuilder] PASS ring tree authored LOD geometry / screen thresholds / crossfade / instancing");
    }

    [MenuItem("Tools/CSE377/Art/Build V5 Nature")]
    public static void Build()
    {
        Directory.CreateDirectory(MatDir);
        foreach (var d in new[] { "Nodes", "Nature", "Props" }) Directory.CreateDirectory(ResDir + d);
        UseImportedMaterials(Mega); UseImportedMaterials(Crops);

        forestAtlas = SaveMaterial("M_KayKit_Forest_Atlas", Tex(Forest + "forest_texture.png"), false);
        bitsAtlas = SaveMaterial("M_KayKit_ResourceBits_Atlas", Tex(Bits + "resource_bits_texture.png"), false);
        megaMats.Clear();
        foreach (var kv in MegaMats)
            megaMats[kv.Key] = SaveMaterial("M_Nature_" + kv.Key, Tex(Mega + "Textures/" + kv.Value.tex + ".png"), kv.Value.cutout);

        gold = GoldMaterial();

        // Resource nodes: ~2.2 m footprint (the gameplay box), stages by remaining share. PT pieces are sized by target metres.
        Save("Nodes/PF_NODE_Wood_Full", Pt("Trees/PT_Pine_Tree_03_green", 2.8f), Pt("Trees/PT_Pine_Tree_03_green", 2.3f, 0.9f, 0.6f, 60f), Pt("Trees/PT_Pine_Tree_03_green", 2.5f, -0.8f, 0.7f, 130f));
        Save("Nodes/PF_NODE_Wood_Medium", Pt("Trees/PT_Pine_Tree_03_green", 2.8f), Pt("Trees/PT_Pine_Tree_03_stump", 0.9f, 0.9f, 0.6f, 60f), Pt("Trees/PT_Pine_Tree_03_logs", 2.2f, -0.8f, 0.5f, 40f, true));
        Save("Nodes/PF_NODE_Wood_Low", Pt("Trees/PT_Pine_Tree_03_stump", 0.9f), Pt("Trees/PT_Pine_Tree_03_logs", 2.0f, 0.8f, 0.4f, 25f, true));

        Save("Nodes/PF_NODE_Gold_Full", Pt("Rocks/PT_Ore_Rock_01", 1.9f, 0f, 0f, 0f, false, gold), Pt("Rocks/PT_Ore_Rock_01", 1.1f, 0.9f, 0.5f, 20f, false, gold), Pt("Rocks/PT_Ore_Rock_01", 1.2f, -0.8f, -0.3f, 110f, false, gold));
        Save("Nodes/PF_NODE_Gold_Medium", Pt("Rocks/PT_Ore_Rock_01", 1.4f, 0f, 0f, 0f, false, gold), Pt("Rocks/PT_Ore_Rock_01", 0.9f, 0.7f, 0.4f, 20f, false, gold));
        Save("Nodes/PF_NODE_Gold_Low", Pt("Rocks/PT_Ore_Rock_01", 0.9f, 0f, 0f, 70f, false, gold));

        // Food = a small orchard, so it reads as fruit and not as wood.
        Save("Nodes/PF_NODE_Food_Full", Pt("Trees/PT_Fruit_Tree_01_apples", 2.6f), Pt("Trees/PT_Fruit_Tree_01_pears", 2.2f, 0.9f, 0.6f, 60f), Pt("Trees/PT_Fruit_Tree_01_plums", 2.3f, -0.8f, 0.7f, 130f));
        Save("Nodes/PF_NODE_Food_Medium", Pt("Trees/PT_Fruit_Tree_01_apples", 2.6f), Pt("Trees/PT_Fruit_Tree_01_green", 2.0f, 0.9f, 0.6f, 60f));
        Save("Nodes/PF_NODE_Food_Low", Pt("Trees/PT_Fruit_Tree_01_green", 1.5f), Pt("Trees/PT_Fruit_Tree_01_stump", 0.7f, 0.8f, 0.5f, 25f));

        // Scatter and edge nature: Polytope pieces at the old prefab sizes.
        Save("Nature/PF_NAT_Grass_Tall", Pt("Plants/PT_Grass_02", 0.9f));
        Save("Nature/PF_NAT_Flower_A", Pt("Flowers/PT_Poppy_02", 0.8f));
        Save("Nature/PF_NAT_Flower_B", Pt("Flowers/PT_Poppy_02", 0.55f, 0f, 0f, 140f));
        Save("Nature/PF_NAT_Bush", Pt("Shrubs/PT_Generic_Shrub_01_green", 1.0f));
        Save("Nature/PF_NAT_Bush_Flowers", Pt("Shrubs/PT_Generic_Shrub_01_green", 1.0f), Pt("Flowers/PT_Poppy_02", 0.5f, 0.45f, 0.2f), Pt("Flowers/PT_Poppy_02", 0.4f, -0.35f, 0.4f, 70f));
        Save("Nature/PF_NAT_Pebble", Pt("Rocks/PT_River_Rock_Pile_02", 0.9f, 0f, 0f, 0f, true));
        Save("Nature/PF_NAT_RockSmall", Pt("Rocks/PT_Generic_Rock_01", 0.7f, 0f, 0f, 0f, true));
        Save("Nature/PF_NAT_TreeCommon", Pt("Trees/PT_Fruit_Tree_01_green", 3.6f));
        Save("Nature/PF_NAT_Pine", Pt("Trees/PT_Pine_Tree_03_green", 4.4f));
        Save("Nature/PF_NAT_TreeStylized", Pt("Trees/PT_Fruit_Tree_01_dead", 3.3f));
        Save("Nature/PF_NAT_RockMedium", Pt("Rocks/PT_Generic_Rock_01", 1.9f, 0f, 0f, 0f, true));
        Save("Nature/PF_NAT_Mushroom", Pt("Mushrooms/PT_Caesars_Mushroom_01", 0.8f), Pt("Mushrooms/PT_Caesars_Mushroom_01", 0.55f, 0.35f, 0.2f, 80f), Pt("Mushrooms/PT_Caesars_Mushroom_01", 0.45f, -0.3f, 0.3f, 200f));
        Save("Nature/PF_NAT_Fern", P(Mega + "Fern_1", 0f, 0f, 0f, 0.12f));
        Save("Nature/PF_NAT_Clover", P(Mega + "Clover_1", 0f, 0f, 0f, 0.6f), P(Mega + "Clover_2", 0.25f, 0.15f, 90f, 0.5f), P(Mega + "Clover_1", -0.22f, 0.2f, 200f, 0.45f));
        Save("Nature/PF_NAT_DeadTree", Pt("Trees/PT_Pine_Tree_03_dead", 3.6f));
        Save("Nature/PF_NAT_Stump", Pt("Trees/PT_Pine_Tree_03_stump", 0.9f));

        // Carry props on the worker's back.
        Save("Props/PF_PROP_Carry_Wood", P(Bits + "Wood_Log_Stack", 0f, 0f, 0f, 0.3f));
        Save("Props/PF_PROP_Carry_Gold", P(Bits + "Gold_Bars_Stack_Small", 0f, 0f, 0f, 0.4f));
        Save("Props/PF_PROP_Carry_Food", P(Crops + "Pumpkin_Crop", 0f, 0f, 0f, 0.7f));

        AssetDatabase.SaveAssets();
        Debug.Log("[NatureArtBuilder] V5 nature prefabs built.");
    }

    private static Piece P(string file, float x, float z, float yaw, float scale) => new Piece(file, x, z, yaw, scale);

    private static Material gold;

    private static Piece Pt(string rel, float target, float x = 0f, float z = 0f, float yaw = 0f, bool byExtent = false, Material mat = null)
        => new Piece(PtTag + rel, x, z, yaw, target, byExtent, mat);

    // Gold ore: the pack's rock material with the ore tint and glow turned up and the rune decals off.
    private static Material GoldMaterial()
    {
        const string path = MatDir + "M_PT_Gold.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/Polytope Studio/Lowpoly_Environments/Sources/Materials/PT_Rocks_mat.mat");
            mat = new Material(src);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetFloat("_DECALSONOFF", 0f); mat.DisableKeyword("_DECALSONOFF_ON");
        mat.SetColor("_OreColor", new Color(1.9f, 1.25f, 0.18f));
        mat.SetFloat("_OREEMISSIONONOFF", 1f); mat.EnableKeyword("_OREEMISSIONONOFF_ON");
        mat.SetColor("_OreEmissionColor", new Color(2.5f, 1.4f, 0.1f));
        mat.SetFloat("_OreEmissionIntensity", 1.0f);
        mat.SetFloat("_ANIMATEOREEMISSIONONOFF", 0f);
        mat.SetFloat("_GRADIENTONOFF", 1f); mat.EnableKeyword("_GRADIENTONOFF_ON");
        mat.SetColor("_TopColor", new Color(1.25f, 0.9f, 0.3f)); mat.SetColor("_GroundColor", new Color(0.45f, 0.27f, 0.06f));
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // Keeps the pack's own materials; Scale is the target height (or longest side) in metres, measured on LOD0.
    private static void AddPt(Transform parent, Piece p)
    {
        string path = PtRoot + p.File.Substring(PtTag.Length) + ".prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) throw new FileNotFoundException(path);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
        var b = new Bounds(); bool first = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r.name.EndsWith("LOD1") || r.name.EndsWith("LOD2")) continue;
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        float size = p.ByExtent ? Mathf.Max(b.size.x, b.size.z) : b.size.y;
        go.transform.localScale = Vector3.one * (p.Scale / Mathf.Max(size, 0.001f));
        go.transform.localRotation = Quaternion.Euler(0f, p.Yaw, 0f);
        go.transform.localPosition = p.Pos;
        if (p.Mat == null) return;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = p.Mat;
            r.sharedMaterials = mats;
        }
    }

    private static Texture2D Tex(string rel) => AssetDatabase.LoadAssetAtPath<Texture2D>(Src + rel);

    // Slots are mapped by material name, so these packs must import their FBX materials.
    private static void UseImportedMaterials(string pack)
    {
        foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { Src.TrimEnd('/') + "/" + pack.TrimEnd('/') }))
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g));
            if (imp.materialImportMode == ModelImporterMaterialImportMode.ImportStandard) continue;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.SaveAndReimport();
        }
    }

    private static Material SaveMaterial(string name, Texture2D tex, bool cutout)
    {
        string path = MatDir + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, path); }
        mat.shader = Shader.Find(cutout ? "Custom/FoliageCutout" : "Standard");
        mat.mainTexture = tex;
        mat.color = Color.white;
        mat.SetFloat("_Glossiness", 0.1f);
        mat.SetFloat("_Metallic", 0f);
        if (cutout)
        {
            mat.SetFloat("_Mode", 1f);
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.SetFloat("_SrcBlend", 1f); mat.SetFloat("_DstBlend", 0f); mat.SetFloat("_ZWrite", 1f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = 2450;
        }
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material Resolve(string file, Material src)
    {
        if (file.StartsWith(Forest)) return forestAtlas;
        if (file.StartsWith(Bits)) return bitsAtlas;
        if (file.StartsWith(Mega) && src != null && megaMats.TryGetValue(src.name, out var m)) return m;
        return src; // Crops keep their flat FBX colours
    }

    private static void Save(string relPath, params Piece[] pieces)
    {
        var root = new GameObject(Path.GetFileName(relPath));
        // Tiny scatter casts no shadow: thousands of instances turn into radial dark streaks at the RTS pitch.
        bool noShadow = relPath.StartsWith("Nature/PF_NAT_Grass") || relPath.StartsWith("Nature/PF_NAT_Flower") || relPath == "Nature/PF_NAT_Pebble";
        foreach (var p in pieces)
        {
            if (p.File.StartsWith(PtTag)) { AddPt(root.transform, p); continue; }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Src + p.File + ".fbx");
            if (model == null) { Object.DestroyImmediate(root); throw new FileNotFoundException(Src + p.File + ".fbx"); }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            go.transform.localPosition = p.Pos;
            // Compose with the FBX root: Blender-exported packs (Quaternius Crops) carry a x100 scale and -90 X there.
            go.transform.localRotation = Quaternion.Euler(0f, p.Yaw, 0f) * model.transform.localRotation;
            go.transform.localScale = model.transform.localScale * p.Scale;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = Resolve(p.File, mats[i]);
                r.sharedMaterials = mats;
                if (noShadow) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
        if (noShadow)
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        foreach (var col in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
        ConfigureRingTreeLods(root);
        PrefabUtility.SaveAsPrefabAsset(root, ResDir + relPath + ".prefab");
        Object.DestroyImmediate(root);
    }
}
