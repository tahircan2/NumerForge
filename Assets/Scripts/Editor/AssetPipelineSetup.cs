using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// AssetPipelineSetup — Creates and configures PBR Materials and wrapper Prefabs
/// for Highlands buildings, KayKit characters, Quaternius RTS gap-fills, and Nature assets.
/// Conforms to Master Plan v2.0 Section 14, 15, and Hard Rules §1-§15.
/// </summary>
public static class AssetPipelineSetup
{
    private const string MAT_DIR = "Assets/Art/Materials";
    private const string BLD_PREFAB_DIR = "Assets/Art/Buildings";
    private const string CHR_PREFAB_DIR = "Assets/Art/Characters";
    private const string ENV_PREFAB_DIR = "Assets/Art/Environment";
    private const string PROP_PREFAB_DIR = "Assets/Art/Props";

    private const string RES_BLD_DIR = "Assets/Resources/Art/Buildings";
    private const string RES_CHR_DIR = "Assets/Resources/Art/Characters";
    private const string RES_ENV_DIR = "Assets/Resources/Art/Environment";
    private const string RES_PROP_DIR = "Assets/Resources/Art/Props";

    [MenuItem("Tools/CSE377/Build Asset Pipeline (Materials & Prefabs)")]
    public static void BuildAssetPipeline()
    {
        EnsureDirectories();
        ConfigureNormalMaps();
        CreateMaterials();
        CreatePrefabs();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[AssetPipelineSetup] Successfully built all Materials and Prefabs for Highlands, KayKit, Quaternius, and Nature!");
    }

    private static void EnsureDirectories()
    {
        string[] dirs = {
            MAT_DIR, BLD_PREFAB_DIR, CHR_PREFAB_DIR, ENV_PREFAB_DIR, PROP_PREFAB_DIR,
            "Assets/Resources", "Assets/Resources/Art",
            RES_BLD_DIR, RES_CHR_DIR, RES_ENV_DIR, RES_PROP_DIR
        };
        foreach (var d in dirs)
        {
            if (!Directory.Exists(d))
            {
                Directory.CreateDirectory(d);
            }
        }
        AssetDatabase.Refresh();
    }

    private static void ConfigureNormalMaps()
    {
        string[] normalMapPaths = AssetDatabase.FindAssets("t:Texture2D _normal", new[] { "Assets/Art/Source" });
        foreach (var guid in normalMapPaths)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.EndsWith("_normal.png", System.StringComparison.OrdinalIgnoreCase))
            {
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer != null && importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    importer.SaveAndReimport();
                }
            }
        }
    }

    private static Material GetOrCreateMaterial(string name, string diffusePath, string normalPath = null, Color? defaultColor = null)
    {
        string matPath = $"{MAT_DIR}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Shader standardShader = Shader.Find("Standard");
            mat = new Material(standardShader);
            AssetDatabase.CreateAsset(mat, matPath);
        }

        if (!string.IsNullOrEmpty(diffusePath))
        {
            Texture2D diff = AssetDatabase.LoadAssetAtPath<Texture2D>(diffusePath);
            if (diff != null) mat.mainTexture = diff;
        }

        if (!string.IsNullOrEmpty(normalPath))
        {
            Texture2D norm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            if (norm != null)
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", norm);
            }
        }

        if (defaultColor.HasValue)
        {
            mat.color = defaultColor.Value;
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void CreateMaterials()
    {
        // Highlands Buildings & Props
        GetOrCreateMaterial("M_Highlands_TownCenter",
            "Assets/Art/Source/Highlands/TownCenter/TextureMaps/T_TownCenter_diffuse.png",
            "Assets/Art/Source/Highlands/TownCenter/TextureMaps/T_TownCenter_normal.png");

        GetOrCreateMaterial("M_Highlands_Barracks",
            "Assets/Art/Source/Highlands/Barracks/TextureMaps/T_Barracks_diffuse.png",
            "Assets/Art/Source/Highlands/Barracks/TextureMaps/T_Barracks_normal.png");

        GetOrCreateMaterial("M_Highlands_WatchTower",
            "Assets/Art/Source/Highlands/WatchTower/TextureMaps/T_WatchTower_diffuse.png",
            "Assets/Art/Source/Highlands/WatchTower/TextureMaps/T_WatchTower_normal.png");

        GetOrCreateMaterial("M_Highlands_WallMid",
            "Assets/Art/Source/Highlands/Walls/WallMid/TextureMaps/T_WallMid_diffuse.png",
            "Assets/Art/Source/Highlands/Walls/WallMid/TextureMaps/T_WallMid_normal.png");

        GetOrCreateMaterial("M_Highlands_WallTower",
            "Assets/Art/Source/Highlands/Walls/Tower/TextureMaps/T_Tower_diffuse.png",
            "Assets/Art/Source/Highlands/Walls/Tower/TextureMaps/T_Tower_normal.png");

        GetOrCreateMaterial("M_Highlands_Windmill",
            "Assets/Art/Source/Highlands/Windmill/TextureMaps/T_Windmill_diffuse.png",
            "Assets/Art/Source/Highlands/Windmill/TextureMaps/T_Windmill_normal.png");

        GetOrCreateMaterial("M_Highlands_Hut",
            "Assets/Art/Source/Highlands/Hut/TextureMaps/T_Hut_diffuse.png",
            "Assets/Art/Source/Highlands/Hut/TextureMaps/T_Hut_normal.png");

        GetOrCreateMaterial("M_Highlands_Props",
            "Assets/Art/Source/Highlands/Props/TextureMaps/T_Props_diffuse.png",
            "Assets/Art/Source/Highlands/Props/TextureMaps/T_Props_normal.png");

        // Quaternius RTS
        GetOrCreateMaterial("M_Quaternius_Archery",
            "Assets/Art/Source/QuaterniusRTS/Textures/Archery_FirstAge_Level1.png");

        GetOrCreateMaterial("M_Quaternius_Storage",
            "Assets/Art/Source/QuaterniusRTS/Textures/Storage_FirstAge_Level1.png");

        GetOrCreateMaterial("M_Quaternius_Temple",
            "Assets/Art/Source/QuaterniusRTS/Textures/Temple_FirstAge_Level1.png");

        GetOrCreateMaterial("M_Quaternius_Gold",
            "Assets/Art/Source/QuaterniusRTS/Textures/Resource_Gold_1.png");

        GetOrCreateMaterial("M_Quaternius_PineTree",
            "Assets/Art/Source/QuaterniusRTS/Textures/Resource_PineTree.png");

        // Nature MegaKit
        GetOrCreateMaterial("M_Nature_CommonTree",
            "Assets/Art/Source/NatureMegaKit/Textures/Bark_NormalTree.png");

        GetOrCreateMaterial("M_Nature_PineTree",
            "Assets/Art/Source/NatureMegaKit/Textures/Leaf_Pine.png");

        GetOrCreateMaterial("M_Nature_Rock",
            "Assets/Art/Source/NatureMegaKit/Textures/Rocks_Diffuse.png");

        GetOrCreateMaterial("M_Nature_Bush",
            "Assets/Art/Source/NatureMegaKit/Textures/Leaves.png");

        // Stylized Grass Terrain Material (Tiled)
        string grassTexPath = "Assets/Art/Source/NatureMegaKit/Textures/Grass.png";
        TextureImporter grassImp = AssetImporter.GetAtPath(grassTexPath) as TextureImporter;
        if (grassImp != null && grassImp.wrapMode != TextureWrapMode.Repeat)
        {
            grassImp.wrapMode = TextureWrapMode.Repeat;
            grassImp.SaveAndReimport();
        }

        Material grassMat = GetOrCreateMaterial("M_Terrain_Grass", grassTexPath);
        grassMat.mainTextureScale = new Vector2(16, 16);
        grassMat.color = new Color(0.9f, 1.0f, 0.9f);

        string resMatDir = "Assets/Resources/Art/Materials";
        if (!Directory.Exists(resMatDir)) Directory.CreateDirectory(resMatDir);
        AssetDatabase.CopyAsset("Assets/Art/Materials/M_Terrain_Grass.mat", $"{resMatDir}/M_Terrain_Grass.mat");
    }

    private static void CreatePrefabs()
    {
        // ── BUILDINGS ──
        BuildWrapperPrefab("PF_BLD_TownCenter", "Assets/Art/Source/Highlands/TownCenter/SM_TownCenter.fbx", "M_Highlands_TownCenter", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.45f, 0.45f, 0.45f));
        BuildWrapperPrefab("PF_BLD_Barracks", "Assets/Art/Source/Highlands/Barracks/SM_Barracks.fbx", "M_Highlands_Barracks", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.5f, 0.5f, 0.5f));
        BuildWrapperPrefab("PF_BLD_WatchTower", "Assets/Art/Source/Highlands/WatchTower/SM_WatchTower.fbx", "M_Highlands_WatchTower", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.6f, 0.6f, 0.6f));
        BuildWrapperPrefab("PF_BLD_WallMid", "Assets/Art/Source/Highlands/Walls/WallMid/SM_WallMid.fbx", "M_Highlands_WallMid", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.6f, 0.6f, 0.6f));
        BuildWrapperPrefab("PF_BLD_WallTower", "Assets/Art/Source/Highlands/Walls/Tower/SM_Tower.fbx", "M_Highlands_WallTower", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.6f, 0.6f, 0.6f));
        BuildWrapperPrefab("PF_BLD_Windmill", "Assets/Art/Source/Highlands/Windmill/SM_Windmill.fbx", "M_Highlands_Windmill", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.5f, 0.5f, 0.5f));
        BuildWrapperPrefab("PF_BLD_ArcheryRange", "Assets/Art/Source/QuaterniusRTS/Archery_FirstAge_Level1.fbx", "M_Quaternius_Archery", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.8f, 0.8f, 0.8f));
        BuildWrapperPrefab("PF_BLD_SiegeWorkshop", "Assets/Art/Source/QuaterniusRTS/Storage_FirstAge_Level1.fbx", "M_Quaternius_Storage", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.8f, 0.8f, 0.8f));
        BuildWrapperPrefab("PF_BLD_Academy", "Assets/Art/Source/QuaterniusRTS/Temple_FirstAge_Level1.fbx", "M_Quaternius_Temple", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.8f, 0.8f, 0.8f));

        // ── UNITS (KayKit) ──
        BuildUnitWrapperPrefab("PF_Unit_Worker", "Assets/Art/Source/KayKit/Characters/Rogue.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.7f, 0.7f, 0.7f));
        BuildUnitWrapperPrefab("PF_Unit_Spearman", "Assets/Art/Source/KayKit/Characters/Barbarian.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.7f, 0.7f, 0.7f));
        BuildUnitWrapperPrefab("PF_Unit_Archer", "Assets/Art/Source/KayKit/Characters/Ranger.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.7f, 0.7f, 0.7f));
        BuildUnitWrapperPrefab("PF_Unit_Cavalry", "Assets/Art/Source/KayKit/Characters/Knight.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.75f, 0.75f, 0.75f));
        BuildUnitWrapperPrefab("PF_Unit_NumericAdept", "Assets/Art/Source/KayKit/Characters/Mage.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.7f, 0.7f, 0.7f));

        // ── RESOURCES & ENVIRONMENT ──
        BuildWrapperPrefab("PF_RES_Gold", "Assets/Art/Source/QuaterniusRTS/Resource_Gold_1.fbx", "M_Quaternius_Gold", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.6f, 1.6f, 1.6f));
        BuildWrapperPrefab("PF_RES_Wood", "Assets/Art/Source/QuaterniusRTS/Resource_PineTree.fbx", "M_Quaternius_PineTree", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.2f, 1.2f, 1.2f));
        BuildWrapperPrefab("PF_RES_Food", "Assets/Art/Source/Highlands/Props/SM_CropField.fbx", "M_Highlands_Props", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(0.8f, 0.8f, 0.8f));

        BuildWrapperPrefab("PF_ENV_TreeCommon", "Assets/Art/Source/NatureMegaKit/Trees/CommonTree_1.fbx", "M_Nature_CommonTree", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.0f, 1.0f, 1.0f));
        BuildWrapperPrefab("PF_ENV_PineTree", "Assets/Art/Source/NatureMegaKit/Trees/Pine_1.fbx", "M_Nature_PineTree", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.0f, 1.0f, 1.0f));
        BuildWrapperPrefab("PF_ENV_RockMedium", "Assets/Art/Source/NatureMegaKit/Rocks/Rock_Medium_1.fbx", "M_Nature_Rock", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.2f, 1.2f, 1.2f));
        BuildWrapperPrefab("PF_ENV_Bush", "Assets/Art/Source/NatureMegaKit/Vegetation/Bush_Common.fbx", "M_Nature_Bush", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.0f, 1.0f, 1.0f));

        // ── PROPS ──
        BuildWrapperPrefab("PF_PROP_Crate", "Assets/Art/Source/Highlands/Props/SM_WoodCrate.fbx", "M_Highlands_Props", PROP_PREFAB_DIR, RES_PROP_DIR, new Vector3(0.5f, 0.5f, 0.5f));
        BuildWrapperPrefab("PF_PROP_Barrel", "Assets/Art/Source/Highlands/Props/SM_Barrel.fbx", "M_Highlands_Props", PROP_PREFAB_DIR, RES_PROP_DIR, new Vector3(0.5f, 0.5f, 0.5f));
    }

    private static void BuildWrapperPrefab(string prefabName, string fbxPath, string matName, string primaryDir, string resourceDir, Vector3 scale)
    {
        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null)
        {
            Debug.LogWarning($"[AssetPipelineSetup] Missing FBX source: {fbxPath}");
            return;
        }

        Material mat = null;
        if (!string.IsNullOrEmpty(matName))
        {
            mat = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_DIR}/{matName}.mat");
        }

        GameObject root = new GameObject(prefabName);
        GameObject model = Object.Instantiate(fbxAsset, root.transform);
        model.name = "Model";
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = scale;

        // Clean up: hide UCX collision meshes and remove physics colliders on the visual model
        foreach (var rend in model.GetComponentsInChildren<Renderer>())
        {
            if (rend.gameObject.name.StartsWith("UCX_"))
            {
                rend.enabled = false;
            }
            else if (mat != null)
            {
                rend.sharedMaterial = mat;
            }
        }

        foreach (var col in model.GetComponentsInChildren<Collider>())
        {
            Object.DestroyImmediate(col);
        }

        // Add standard anchors (Master Plan Section 14)
        CreateChildAnchor(root.transform, "HealthBarAnchor", new Vector3(0, 3.5f, 0));
        CreateChildAnchor(root.transform, "SelectionAnchor", Vector3.zero);
        CreateChildAnchor(root.transform, "VFXAnchor", new Vector3(0, 0.5f, 0));

        // Save to primary directory
        string primaryPath = $"{primaryDir}/{prefabName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, primaryPath);

        // Also save to Resources directory for dynamic runtime loading
        string resPath = $"{resourceDir}/{prefabName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, resPath);

        Object.DestroyImmediate(root);
    }

    private static void BuildUnitWrapperPrefab(string prefabName, string fbxPath, string primaryDir, string resourceDir, Vector3 scale)
    {
        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null)
        {
            Debug.LogWarning($"[AssetPipelineSetup] Missing FBX source: {fbxPath}");
            return;
        }

        GameObject root = new GameObject(prefabName);
        GameObject model = Object.Instantiate(fbxAsset, root.transform);
        model.name = "Model";
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = scale;

        // Turn off Root Motion on any Animator if present (A* drives movement)
        Animator anim = model.GetComponentInChildren<Animator>();
        if (anim != null)
        {
            anim.applyRootMotion = false;
        }

        // Clean up colliders on visual model
        foreach (var col in model.GetComponentsInChildren<Collider>())
        {
            Object.DestroyImmediate(col);
        }

        // Add standard unit anchors (Master Plan Section 14)
        CreateChildAnchor(root.transform, "HealthBarAnchor", new Vector3(0, 2.2f, 0));
        CreateChildAnchor(root.transform, "SelectionAnchor", Vector3.zero);
        CreateChildAnchor(root.transform, "VFXAnchor", new Vector3(0, 0.2f, 0));

        string primaryPath = $"{primaryDir}/{prefabName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, primaryPath);

        string resPath = $"{resourceDir}/{prefabName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, resPath);

        Object.DestroyImmediate(root);
    }

    private static void CreateChildAnchor(Transform parent, string name, Vector3 localPos)
    {
        GameObject anchor = new GameObject(name);
        anchor.transform.SetParent(parent, false);
        anchor.transform.localPosition = localPos;
    }
}
