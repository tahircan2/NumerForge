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

    private readonly struct Piece
    {
        public readonly string File; public readonly Vector3 Pos; public readonly float Yaw; public readonly float Scale;
        public Piece(string file, float x = 0f, float z = 0f, float yaw = 0f, float scale = 1f)
        { File = file; Pos = new Vector3(x, 0f, z); Yaw = yaw; Scale = scale; }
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

        // Resource nodes: ~2.2 m footprint (the gameplay box), stages by remaining share.
        Save("Nodes/PF_NODE_Wood_Full", P(Forest + "Tree_1_A_Color1", 0f, 0f, 0f, 0.55f), P(Forest + "Tree_2_A_Color1", 0.9f, 0.6f, 60f, 0.55f), P(Forest + "Tree_3_A_Color1", -0.8f, 0.7f, 130f, 0.55f));
        Save("Nodes/PF_NODE_Wood_Medium", P(Forest + "Tree_1_A_Color1", 0f, 0f, 0f, 0.55f), P(Forest + "Tree_2_A_Color1", 0.9f, 0.6f, 60f, 0.55f), P(Bits + "Wood_Log_A", -0.8f, 0.5f, 40f, 0.6f));
        Save("Nodes/PF_NODE_Wood_Low", P(Forest + "Tree_3_A_Color1", 0f, 0f, 0f, 0.4f), P(Bits + "Wood_Log_Stack", 0.8f, 0.4f, 25f, 0.5f));

        Save("Nodes/PF_NODE_Gold_Full", P(Forest + "Rock_1_E_Color1", 0f, 0f, 0f, 1.5f), P(Bits + "Gold_Nuggets", 0.8f, 0.5f, 20f, 1f), P(Bits + "Gold_Nugget_Large", -0.8f, -0.3f, 0f, 1.2f), P(Bits + "Gold_Nugget_Large", 0.1f, -0.9f, 70f, 1f));
        Save("Nodes/PF_NODE_Gold_Medium", P(Forest + "Rock_1_E_Color1", 0f, 0f, 0f, 1.1f), P(Bits + "Gold_Nuggets", 0.7f, 0.4f, 20f, 0.8f), P(Bits + "Gold_Nugget_Medium", -0.7f, -0.2f, 0f, 1f));
        Save("Nodes/PF_NODE_Gold_Low", P(Forest + "Rock_1_A_Color1", 0f, 0f, 0f, 1.3f), P(Bits + "Gold_Nugget_Medium", 0.6f, 0.2f, 0f, 1f));

        Save("Nodes/PF_NODE_Food_Full", P(Crops + "Corn_4", 0f, 0f, 0f, 0.6f), P(Crops + "Corn_4", 0.7f, 0.2f, 70f, 0.6f), P(Crops + "Corn_4", -0.3f, 0.7f, 140f, 0.6f), P(Crops + "Corn_4", -0.7f, -0.4f, 210f, 0.6f));
        Save("Nodes/PF_NODE_Food_Medium", P(Crops + "Corn_4", 0f, 0f, 0f, 0.6f), P(Crops + "Corn_4", 0.7f, 0.2f, 70f, 0.6f), P(Crops + "Corn_2", -0.5f, 0.6f, 140f, 0.6f));
        Save("Nodes/PF_NODE_Food_Low", P(Crops + "Corn_1", 0f, 0f, 0f, 0.6f), P(Crops + "Corn_1", 0.7f, 0.3f, 90f, 0.6f));

        // Scatter and edge nature.
        Save("Nature/PF_NAT_Grass_Tall", P(Mega + "Grass_Common_Tall", 0f, 0f, 0f, 0.5f));
        Save("Nature/PF_NAT_Grass_Wispy", P(Mega + "Grass_Wispy_Short", 0f, 0f, 0f, 0.6f));
        Save("Nature/PF_NAT_Grass_Blade", P(Forest + "Grass_2_A_Color1", 0f, 0f, 0f, 0.7f));
        Save("Nature/PF_NAT_Flower_A", P(Mega + "Flower_3_Group", 0f, 0f, 0f, 0.45f));
        Save("Nature/PF_NAT_Flower_B", P(Mega + "Flower_4_Group", 0f, 0f, 0f, 0.45f));
        Save("Nature/PF_NAT_Bush", P(Mega + "Bush_Common", 0f, 0f, 0f, 0.6f));
        Save("Nature/PF_NAT_Bush_Flowers", P(Mega + "Bush_Common_Flowers", 0f, 0f, 0f, 0.6f));
        Save("Nature/PF_NAT_Pebble", P(Mega + "Pebble_Round_1", 0f, 0f, 0f, 1.6f));
        Save("Nature/PF_NAT_RockSmall", P(Forest + "Rock_1_A_Color1", 0f, 0f, 0f, 1.2f));
        Save("Nature/PF_NAT_TreeCommon", P(Mega + "CommonTree_1", 0f, 0f, 0f, 0.5f));
        Save("Nature/PF_NAT_Pine", P(Mega + "Pine_2", 0f, 0f, 0f, 0.5f));
        Save("Nature/PF_NAT_TreeStylized", P(Forest + "Tree_2_A_Color1", 0f, 0f, 0f, 0.7f));
        Save("Nature/PF_NAT_RockMedium", P(Mega + "Rock_Medium_1", 0f, 0f, 0f, 0.6f));

        // Carry props on the worker's back.
        Save("Props/PF_PROP_Carry_Wood", P(Bits + "Wood_Log_Stack", 0f, 0f, 0f, 0.3f));
        Save("Props/PF_PROP_Carry_Gold", P(Bits + "Gold_Bars_Stack_Small", 0f, 0f, 0f, 0.4f));
        Save("Props/PF_PROP_Carry_Food", P(Crops + "Pumpkin_Crop", 0f, 0f, 0f, 0.7f));

        AssetDatabase.SaveAssets();
        Debug.Log("[NatureArtBuilder] V5 nature prefabs built.");
    }

    private static Piece P(string file, float x, float z, float yaw, float scale) => new Piece(file, x, z, yaw, scale);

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
        foreach (var col in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
        PrefabUtility.SaveAsPrefabAsset(root, ResDir + relPath + ".prefab");
        Object.DestroyImmediate(root);
    }
}
