using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// V1 building art (docs/assets/ART_PIPELINE.md §6): visual-only prefabs from KayKit Medieval Hexagon, all on one
/// atlas material. Runtime fits every building model to its data footprint, so piece layouts here are in model units;
/// debris and rubble prefabs are authored for a 1 m footprint and scaled by it.
/// </summary>
public static class BuildingArtBuilder
{
    private const string Src = "Assets/Art/Source/KayKit_MedievalHexagon/";
    private const string MatDir = "Assets/Art/Materials/";
    private const string BldDir = "Assets/Art/Resources/Buildings/";
    private const string PropDir = "Assets/Art/Resources/Props/";

    // Buildings are culled below this share of screen height; they are never that small at gameplay zoom.
    private const float CullScreenHeight = 0.01f;

    private readonly struct Piece
    {
        public readonly string File; public readonly Vector3 Pos; public readonly float Yaw; public readonly float Scale;
        public Piece(string file, float x = 0f, float z = 0f, float yaw = 0f, float scale = 1f)
        { File = file; Pos = new Vector3(x, 0f, z); Yaw = yaw; Scale = scale; }
    }

    [MenuItem("Tools/CSE377/Art/Build R7-02 Ground Decals")]
    public static void BuildGroundDecals()
    {
        const string dir = "Assets/Art/Source/AmbientCG/";
        Directory.CreateDirectory("Assets/Art/Resources/Materials");
        MakeDecal("M_Decal_Footprint", dir + "Ground108_Color.jpg", new Color(0.78f, 0.7f, 0.6f, 0.9f));
        MakeDecal("M_Decal_Site", dir + "Ground094C_Color.jpg", new Color(0.7f, 0.6f, 0.5f, 0.95f));
        MakeDecal("M_Decal_Soot", dir + "Ground094C_Color.jpg", new Color(0.12f, 0.1f, 0.09f, 0.85f));
        AssetDatabase.SaveAssets();
    }

    private static void MakeDecal(string name, string texPath, Color tint)
    {
        string path = $"Assets/Art/Resources/Materials/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Custom/GroundDecal")); AssetDatabase.CreateAsset(mat, path); }
        mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        mat.color = tint;
        EditorUtility.SetDirty(mat);
    }

    [MenuItem("Tools/CSE377/Art/Build V1 Buildings")]
    public static void Build()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(BldDir);
        Directory.CreateDirectory(PropDir);

        var atlasTex = AssetDatabase.LoadAssetAtPath<Texture2D>(Src + "hexagons_medieval.png");
        Material atlas = SaveMaterial("M_KayKit_Hexagon_Atlas", atlasTex, Color.white);
        atlas.shader = Shader.Find("Custom/StylizedBuilding");
        atlas.SetTexture("_MaskTex", BuildRegionMask(atlasTex));
        // The RTS camera sits 8-45 m up and views at a slant, so detail must hold well past 40 m.
        atlas.SetVector("_Tiling", new Vector4(0.5f, 0.7f, 0.7f, 0.6f));
        atlas.SetVector("_DetailFade", new Vector4(70f, 80f, 0f, 0f));
        atlas.SetFloat("_DetailStrength", 0.85f);
        atlas.SetFloat("_NormalStrength", 0.7f);
        SetDetail(atlas, "_StoneTex", "_StoneNrm", "Bricks076C");
        SetDetail(atlas, "_WoodTex", "_WoodNrm", "WoodSiding012");
        SetDetail(atlas, "_RoofTex", "_RoofNrm", "RoofingTiles012C");
        SetDetail(atlas, "_PlasterTex", "_PlasterNrm", "PaintedPlaster010");
        Material flagMat = SaveMaterial("M_KayKit_Flag", atlasTex, Color.white);
        flagMat.shader = Shader.Find("Custom/FlagWave");

        foreach (string team in new[] { "Blue", "Red" })
        {
            string c = team.ToLowerInvariant();
            SaveBuilding($"PF_BLD_TownCenter_{team}", atlas, new Piece($"Buildings/building_castle_{c}"));
            SaveBuilding($"PF_BLD_Barracks_{team}", atlas, new Piece($"Buildings/building_barracks_{c}"));
            SaveBuilding($"PF_BLD_ArcheryRange_{team}", atlas, new Piece($"Buildings/building_archeryrange_{c}"));
            SaveBuilding($"PF_BLD_Observatory_{team}", atlas, new Piece($"Buildings/building_tower_B_{c}"));
            SaveBuilding($"PF_BLD_Academy_{team}", atlas, new Piece($"Buildings/building_church_{c}"));
            SaveBuilding($"PF_BLD_Academy_Age2_{team}", atlas,
                new Piece($"Buildings/building_church_{c}", -0.22f),
                new Piece($"Buildings/building_tower_A_{c}", 0.5f, 0.25f, 0f, 0.55f));
            SaveBuilding($"PF_BLD_SiegeWorkshop_{team}", atlas,
                new Piece($"Buildings/building_lumbermill_{c}"),
                new Piece("Props/wheelbarrow", 0.6f, -0.45f, 30f),
                new Piece("Props/resource_lumber", -0.55f, -0.6f, 10f, 0.7f));
            // No stable model in the packs: team house + fenced paddock with trough and feed.
            SaveBuilding($"PF_BLD_Stable_{team}", atlas,
                new Piece($"Buildings/building_home_B_{c}", -0.4f, 0.3f, 0f, 1.25f),
                Fence("fence_wood_straight", 0.35f, -0.8f, 90f),
                Fence("fence_wood_straight_gate", -0.45f, -0.8f, 90f),
                Fence("fence_wood_straight", 0.8f, -0.35f, 0f),
                new Piece("Props/bucket_water", 0.4f, -0.4f, 0f, 2.2f),
                new Piece("Props/sack", 0.55f, 0.35f, 40f, 2f),
                new Piece("Props/crate_A_big", 0.55f, 0.05f, 15f, 1.4f));
            SaveBuilding($"PF_BLD_House_{team}", atlas,
                new Piece($"Buildings/building_home_B_{c}"),
                new Piece("Props/sack", 0.55f, -0.5f, 30f, 1.6f),
                new Piece("Props/bucket_water", -0.55f, -0.5f, 0f, 1.6f));
            // Open drop-off yard: stacked crates, sacks, timber and stone around a wheelbarrow; the team flag marks it.
            SaveBuilding($"PF_BLD_GatheringCamp_{team}", atlas,
                new Piece($"Buildings/building_lumbermill_{c}", 0f, 0.55f, 0f, 0.8f),
                new Piece("Props/crate_A_big", -0.75f, -0.5f, 15f, 2.2f),
                new Piece("Props/crate_open", -0.15f, -0.65f, -20f, 1.8f),
                new Piece("Props/sack", 0.5f, -0.5f, 40f, 2.2f),
                new Piece("Props/sack", 0.7f, -0.8f, 80f, 2f),
                new Piece("Props/resource_lumber", 1.0f, -0.35f, 100f, 1.8f),
                new Piece("Props/resource_stone", -1.05f, 0.2f, 20f, 1.8f),
                new Piece("Props/wheelbarrow", 0.2f, -1.0f, 160f, 1.5f));
            SavePrefab(PropDir + $"PF_PROP_Flag_{team}", flagMat, false, new Piece($"Props/flag_{c}", 0f, 0f, 0f, 4f));
        }

        // Construction steps and rubble are shared by every building type.
        SaveBuilding("PF_BLD_Construction_1", atlas, new Piece("Buildings/building_stage_A"));
        SaveBuilding("PF_BLD_Construction_2", atlas, new Piece("Buildings/building_stage_B"));
        SaveBuilding("PF_BLD_Construction_3", atlas, new Piece("Buildings/building_stage_C"));
        SavePrefab(BldDir + "PF_BLD_Destroyed", atlas, true, new Piece("Buildings/building_destroyed", 0f, 0f, 0f, 0.7f));

        // Damage overlays, 1 m footprint; placed on the footprint edge so they never sit inside the model.
        SavePrefab(BldDir + "PF_BLD_Debris_Light", atlas, false,
            new Piece("Props/resource_stone", 0.42f, -0.46f, 20f, 0.55f),
            new Piece("Props/resource_lumber", -0.38f, -0.5f, -15f, 0.45f));
        SavePrefab(BldDir + "PF_BLD_Debris_Heavy", atlas, false,
            new Piece("Props/resource_stone", 0.42f, -0.46f, 20f, 0.65f),
            new Piece("Props/resource_lumber", -0.38f, -0.5f, -15f, 0.55f),
            new Piece("Props/resource_stone", -0.48f, 0.35f, 110f, 0.55f),
            new Piece("Props/crate_open", 0.5f, 0.4f, 70f, 0.8f),
            new Piece("Props/resource_lumber", 0.1f, 0.52f, 80f, 0.4f));

        AssetDatabase.SaveAssets();
        Debug.Log("[BuildingArtBuilder] V1 building prefabs built.");
    }

    private static void SetDetail(Material mat, string colorProp, string normalProp, string set)
    {
        const string dir = "Assets/Art/Source/AmbientCG/";
        string nrmPath = dir + set + "_NormalGL.jpg";
        var imp = (TextureImporter)AssetImporter.GetAtPath(nrmPath);
        if (imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; imp.SaveAndReimport(); }
        mat.SetTexture(colorProp, AssetDatabase.LoadAssetAtPath<Texture2D>(dir + set + "_Color.jpg"));
        mat.SetTexture(normalProp, AssetDatabase.LoadAssetAtPath<Texture2D>(nrmPath));
    }

    /// <summary>Classifies each atlas colour by hue/saturation/value into R stone, G wood, B roof (saturated team/terracotta), A plaster (light grey); the rest stays 0.</summary>
    private static Texture2D BuildRegionMask(Texture2D atlas)
    {
        var src = new Texture2D(2, 2);
        src.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(atlas)));
        var px = src.GetPixels32();
        var mask = new Color32[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            Color.RGBToHSV(px[i], out float h, out float sat, out float v);
            h *= 360f;
            if (v < 0.12f || v > 0.95f && sat < 0.1f) continue;
            if (sat < 0.22f) mask[i] = v >= 0.6f ? new Color32(0, 0, 0, 255) : new Color32(255, 0, 0, 0);
            else if (h >= 15f && h <= 50f && sat < 0.7f && v < 0.75f) mask[i] = new Color32(0, 255, 0, 0);
            else if (sat >= 0.5f) mask[i] = new Color32(0, 0, 255, 0);
        }
        var maskTex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
        maskTex.SetPixels32(mask);
        string path = MatDir + "hexagons_medieval_mask.png";
        File.WriteAllBytes(path, maskTex.EncodeToPNG());
        Object.DestroyImmediate(src);
        Object.DestroyImmediate(maskTex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.sRGBTexture = false;
        imp.mipmapEnabled = false;
        imp.filterMode = FilterMode.Point;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // KayKit fences are hex-edge pieces: the mesh sits 1 unit along +X from its pivot. Place by the fence's centre.
    private static Piece Fence(string file, float x, float z, float yaw, float scale = 0.7f)
    {
        Vector3 pivot = new Vector3(x, 0f, z) - Quaternion.Euler(0f, yaw, 0f) * new Vector3(scale, 0f, 0f);
        return new Piece("Buildings/" + file, pivot.x, pivot.z, yaw, scale);
    }

    private static Material SaveMaterial(string name, Texture2D tex, Color color)
    {
        string path = MatDir + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, path); }
        mat.mainTexture = tex;
        mat.color = color;
        mat.SetFloat("_Glossiness", 0.1f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void SaveBuilding(string name, Material mat, params Piece[] pieces) => SavePrefab(BldDir + name, mat, true, pieces);

    private static void SavePrefab(string path, Material mat, bool lod, params Piece[] pieces)
    {
        var root = new GameObject(Path.GetFileName(path));
        foreach (var p in pieces)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Src + p.File + ".fbx");
            if (model == null) { Object.DestroyImmediate(root); throw new FileNotFoundException(Src + p.File + ".fbx"); }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            go.transform.localPosition = p.Pos;
            go.transform.localRotation = Quaternion.Euler(0f, p.Yaw, 0f);
            go.transform.localScale = Vector3.one * p.Scale;
        }
        var renderers = root.GetComponentsInChildren<Renderer>();
        foreach (var r in renderers)
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
        }
        foreach (var col in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
        if (lod)
        {
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(CullScreenHeight, renderers) });
            group.RecalculateBounds();
        }
        PrefabUtility.SaveAsPrefabAsset(root, path + ".prefab");
        Object.DestroyImmediate(root);
    }
}
