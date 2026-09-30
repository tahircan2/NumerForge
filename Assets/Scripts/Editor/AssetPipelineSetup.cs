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
    private const string MAT_DIR = "Assets/Art/_Legacy/Materials";
    private const string BLD_PREFAB_DIR = "Assets/Art/_Legacy/Buildings";
    private const string CHR_PREFAB_DIR = "Assets/Art/_Legacy/Characters";
    private const string ENV_PREFAB_DIR = "Assets/Art/_Legacy/Environment";
    private const string PROP_PREFAB_DIR = "Assets/Art/_Legacy/Props";

    private const string RES_BLD_DIR = "Assets/Art/_Legacy/Resources/Art/Buildings";
    private const string RES_CHR_DIR = "Assets/Art/_Legacy/Resources/Art/Characters";
    private const string RES_ENV_DIR = "Assets/Art/_Legacy/Resources/Art/Environment";
    private const string RES_PROP_DIR = "Assets/Art/_Legacy/Resources/Art/Props";

    [MenuItem("Tools/CSE377/Build Asset Pipeline (Materials & Prefabs)")]
    public static void BuildAssetPipeline()
    {
        EnsureDirectories();
        ConfigureNormalMaps();
        CreateMaterials();
        CreatePrefabs();
        ConfigureDecorBatching();
        ConfigureUnitAnimator();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[AssetPipelineSetup] Successfully built all Materials and Prefabs for Highlands, KayKit, Quaternius, and Nature!");
    }

    private static void EnsureDirectories()
    {
        string[] dirs = {
            MAT_DIR, BLD_PREFAB_DIR, CHR_PREFAB_DIR, ENV_PREFAB_DIR, PROP_PREFAB_DIR,
            "Assets/Resources", "Assets/Art/_Legacy/Resources/Art",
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
        string[] normalMapPaths = AssetDatabase.FindAssets("t:Texture2D _normal", new[] { "Assets/Art/_Legacy/Source" });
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
            "Assets/Art/_Legacy/Source/Highlands/TownCenter/TextureMaps/T_TownCenter_diffuse.png",
            "Assets/Art/_Legacy/Source/Highlands/TownCenter/TextureMaps/T_TownCenter_normal.png");

        GetOrCreateMaterial("M_Highlands_Barracks",
            "Assets/Art/_Legacy/Source/Highlands/Barracks/TextureMaps/T_Barracks_diffuse.png",
            "Assets/Art/_Legacy/Source/Highlands/Barracks/TextureMaps/T_Barracks_normal.png");

        GetOrCreateMaterial("M_Highlands_WatchTower",
            "Assets/Art/_Legacy/Source/Highlands/WatchTower/TextureMaps/T_WatchTower_diffuse.png",
            "Assets/Art/_Legacy/Source/Highlands/WatchTower/TextureMaps/T_WatchTower_normal.png");

        GetOrCreateMaterial("M_Highlands_WallMid",
            "Assets/Art/_Legacy/Source/Highlands/Walls/WallMid/TextureMaps/T_WallMid_diffuse.png",
            "Assets/Art/_Legacy/Source/Highlands/Walls/WallMid/TextureMaps/T_WallMid_normal.png");

        GetOrCreateMaterial("M_Highlands_WallTower",
            "Assets/Art/_Legacy/Source/Highlands/Walls/Tower/TextureMaps/T_Tower_diffuse.png",
            "Assets/Art/_Legacy/Source/Highlands/Walls/Tower/TextureMaps/T_Tower_normal.png");

        GetOrCreateMaterial("M_Highlands_Windmill",
            "Assets/Art/_Legacy/Source/Highlands/Windmill/TextureMaps/T_Windmill_diffuse.png",
            "Assets/Art/_Legacy/Source/Highlands/Windmill/TextureMaps/T_Windmill_normal.png");

        GetOrCreateMaterial("M_Highlands_Hut",
            "Assets/Art/_Legacy/Source/Highlands/Hut/TextureMaps/T_Hut_diffuse.png",
            "Assets/Art/_Legacy/Source/Highlands/Hut/TextureMaps/T_Hut_normal.png");

        GetOrCreateMaterial("M_Highlands_Props",
            "Assets/Art/_Legacy/Source/Highlands/Props/TextureMaps/T_Props_diffuse.png",
            "Assets/Art/_Legacy/Source/Highlands/Props/TextureMaps/T_Props_normal.png");

        // Quaternius RTS
        GetOrCreateMaterial("M_Quaternius_Archery",
            "Assets/Art/_Legacy/Source/QuaterniusRTS/Textures/Archery_FirstAge_Level1.png");

        GetOrCreateMaterial("M_Quaternius_Storage",
            "Assets/Art/_Legacy/Source/QuaterniusRTS/Textures/Storage_FirstAge_Level1.png");

        GetOrCreateMaterial("M_Quaternius_Temple",
            "Assets/Art/_Legacy/Source/QuaterniusRTS/Textures/Temple_FirstAge_Level1.png");

        GetOrCreateMaterial("M_Quaternius_Temple_Age2",
            "Assets/Art/_Legacy/Source/QuaterniusRTS/Textures/Temple_SecondAge_Level1.png");

        GetOrCreateMaterial("M_KayKit_Hexagons",
            "Assets/Art/_Legacy/Source/KayKit/Buildings/hexagons_medieval.png");

        GetOrCreateMaterial("M_Quaternius_Gold",
            "Assets/Art/_Legacy/Source/QuaterniusRTS/Textures/Resource_Gold_1.png");

        GetOrCreateMaterial("M_Quaternius_PineTree",
            "Assets/Art/_Legacy/Source/QuaterniusRTS/Textures/Resource_PineTree.png");

        // Nature MegaKit
        GetOrCreateMaterial("M_Nature_CommonTree",
            "Assets/Art/_Legacy/Source/NatureMegaKit/Textures/Bark_NormalTree.png");

        GetOrCreateMaterial("M_Nature_PineTree",
            "Assets/Art/_Legacy/Source/NatureMegaKit/Textures/Leaf_Pine.png");

        GetOrCreateMaterial("M_Nature_Rock",
            "Assets/Art/_Legacy/Source/NatureMegaKit/Textures/Rocks_Diffuse.png");

        GetOrCreateMaterial("M_Nature_Bush",
            "Assets/Art/_Legacy/Source/NatureMegaKit/Textures/Leaves.png");

        // Stylized Grass Terrain Material (Tiled)
        string grassTexPath = "Assets/Art/_Legacy/Source/NatureMegaKit/Textures/Grass.png";
        TextureImporter grassImp = AssetImporter.GetAtPath(grassTexPath) as TextureImporter;
        if (grassImp != null && grassImp.wrapMode != TextureWrapMode.Repeat)
        {
            grassImp.wrapMode = TextureWrapMode.Repeat;
            grassImp.SaveAndReimport();
        }

        Material grassMat = GetOrCreateMaterial("M_Terrain_Grass", grassTexPath);
        grassMat.mainTextureScale = new Vector2(16, 16);
        grassMat.color = new Color(0.9f, 1.0f, 0.9f);

        string resMatDir = "Assets/Art/_Legacy/Resources/Art/Materials";
        if (!Directory.Exists(resMatDir)) Directory.CreateDirectory(resMatDir);
        AssetDatabase.CopyAsset("Assets/Art/_Legacy/Materials/M_Terrain_Grass.mat", $"{resMatDir}/M_Terrain_Grass.mat");
    }

    private static void CreatePrefabs()
    {
        // ── BUILDINGS ──
        BuildWrapperPrefab("PF_BLD_TownCenter", "Assets/Art/_Legacy/Source/Highlands/TownCenter/SM_TownCenter.fbx", "M_Highlands_TownCenter", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.45f, 0.45f, 0.45f));
        BuildWrapperPrefab("PF_BLD_Barracks", "Assets/Art/_Legacy/Source/Highlands/Barracks/SM_Barracks.fbx", "M_Highlands_Barracks", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.5f, 0.5f, 0.5f));
        BuildWrapperPrefab("PF_BLD_WatchTower", "Assets/Art/_Legacy/Source/Highlands/WatchTower/SM_WatchTower.fbx", "M_Highlands_WatchTower", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.6f, 0.6f, 0.6f));
        BuildWrapperPrefab("PF_BLD_WallMid", "Assets/Art/_Legacy/Source/Highlands/Walls/WallMid/SM_WallMid.fbx", "M_Highlands_WallMid", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.6f, 0.6f, 0.6f));
        BuildWrapperPrefab("PF_BLD_WallTower", "Assets/Art/_Legacy/Source/Highlands/Walls/Tower/SM_Tower.fbx", "M_Highlands_WallTower", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.6f, 0.6f, 0.6f));
        BuildWrapperPrefab("PF_BLD_Windmill", "Assets/Art/_Legacy/Source/Highlands/Windmill/SM_Windmill.fbx", "M_Highlands_Windmill", BLD_PREFAB_DIR, RES_BLD_DIR, new Vector3(0.5f, 0.5f, 0.5f));
        // F3 3.9: these three Quaternius source FBX files import at a wildly different natural
        // scale than the Highlands set — a fixed 0.8x multiplier left them at ~1cm bounds
        // (effectively invisible). Auto-fit measures the real imported bounds and scales to a
        // target footprint size instead of assuming a magic-number multiplier.
        BuildWrapperPrefabAutoFit("PF_BLD_ArcheryRange", "Assets/Art/_Legacy/Source/QuaterniusRTS/Archery_FirstAge_Level1.fbx", "M_Quaternius_Archery", BLD_PREFAB_DIR, RES_BLD_DIR, 3.6f);
        BuildWrapperPrefabAutoFit("PF_BLD_SiegeWorkshop", "Assets/Art/_Legacy/Source/QuaterniusRTS/Storage_FirstAge_Level1.fbx", "M_Quaternius_Storage", BLD_PREFAB_DIR, RES_BLD_DIR, 3.6f);
        BuildWrapperPrefabAutoFit("PF_BLD_Academy", "Assets/Art/_Legacy/Source/QuaterniusRTS/Temple_FirstAge_Level1.fbx", "M_Quaternius_Temple", BLD_PREFAB_DIR, RES_BLD_DIR, 3.6f);
        BuildWrapperPrefabAutoFit("PF_BLD_Academy_Age2", "Assets/Art/_Legacy/Source/QuaterniusRTS/Temple_SecondAge_Level1.fbx", "M_Quaternius_Temple_Age2", BLD_PREFAB_DIR, RES_BLD_DIR, 3.6f);
        // Unit-sized; Building.DestroyBuilding scales it to the destroyed footprint.
        BuildWrapperPrefabAutoFit("PF_BLD_Rubble", "Assets/Art/_Legacy/Source/KayKit/Buildings/building_destroyed.fbx", "M_KayKit_Hexagons", BLD_PREFAB_DIR, RES_BLD_DIR, 1f);
        BuildWrapperPrefabAutoFit("PF_PROP_Flag_Blue", "Assets/Art/_Legacy/Source/KayKit/Buildings/flag_blue.fbx", "M_KayKit_Hexagons", PROP_PREFAB_DIR, RES_PROP_DIR, 1.9f);
        BuildWrapperPrefabAutoFit("PF_PROP_Flag_Red", "Assets/Art/_Legacy/Source/KayKit/Buildings/flag_red.fbx", "M_KayKit_Hexagons", PROP_PREFAB_DIR, RES_PROP_DIR, 1.9f);

        // F3 3.10: Stable has no dedicated horse/stable model in either pack (DECISIONS.md) — a
        // Highlands Hut (groom's quarters) ringed with a wood-fence paddock reads as a stable
        // without needing a new external asset, and stops it rendering as a duplicate Barracks.
        BuildStablePrefab("PF_BLD_Stable", BLD_PREFAB_DIR, RES_BLD_DIR);

        // F3 3.11: Observatory gets its own prefab identity (was falling back to the shared
        // WallTower/WatchTower prefab with no visual distinction) — same WatchTower base per
        // DECISIONS.md, with a small emissive crystal accessory as the "mathematical dressing".
        BuildObservatoryPrefab("PF_BLD_Observatory", BLD_PREFAB_DIR, RES_BLD_DIR);

        // ── UNITS (KayKit) ──
        BuildUnitWrapperPrefab("PF_Unit_Worker", "Assets/Art/_Legacy/Source/KayKit/Characters/Rogue.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.7f, 0.7f, 0.7f));
        BuildUnitWrapperPrefab("PF_Unit_Spearman", "Assets/Art/_Legacy/Source/KayKit/Characters/Barbarian.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.7f, 0.7f, 0.7f));
        BuildUnitWrapperPrefab("PF_Unit_Archer", "Assets/Art/_Legacy/Source/KayKit/Characters/Ranger.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.7f, 0.7f, 0.7f));
        BuildUnitWrapperPrefab("PF_Unit_Cavalry", "Assets/Art/_Legacy/Source/KayKit/Characters/Knight.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.75f, 0.75f, 0.75f));
        BuildUnitWrapperPrefab("PF_Unit_NumericAdept", "Assets/Art/_Legacy/Source/KayKit/Characters/Mage.fbx", CHR_PREFAB_DIR, RES_CHR_DIR, new Vector3(0.7f, 0.7f, 0.7f));

        // ── RESOURCES & ENVIRONMENT ──
        BuildWrapperPrefab("PF_RES_Gold", "Assets/Art/_Legacy/Source/QuaterniusRTS/Resource_Gold_1.fbx", "M_Quaternius_Gold", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.6f, 1.6f, 1.6f));
        BuildWrapperPrefab("PF_RES_Wood", "Assets/Art/_Legacy/Source/QuaterniusRTS/Resource_PineTree.fbx", "M_Quaternius_PineTree", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.2f, 1.2f, 1.2f));
        BuildWrapperPrefab("PF_RES_Food", "Assets/Art/_Legacy/Source/Highlands/Props/SM_CropField.fbx", "M_Highlands_Props", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(0.8f, 0.8f, 0.8f));

        BuildWrapperPrefab("PF_ENV_TreeCommon", "Assets/Art/_Legacy/Source/NatureMegaKit/Trees/CommonTree_1.fbx", "M_Nature_CommonTree", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.0f, 1.0f, 1.0f));
        BuildWrapperPrefab("PF_ENV_PineTree", "Assets/Art/_Legacy/Source/NatureMegaKit/Trees/Pine_1.fbx", "M_Nature_PineTree", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.0f, 1.0f, 1.0f));
        BuildWrapperPrefab("PF_ENV_RockMedium", "Assets/Art/_Legacy/Source/NatureMegaKit/Rocks/Rock_Medium_1.fbx", "M_Nature_Rock", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.2f, 1.2f, 1.2f));
        BuildWrapperPrefab("PF_ENV_Bush", "Assets/Art/_Legacy/Source/NatureMegaKit/Vegetation/Bush_Common.fbx", "M_Nature_Bush", ENV_PREFAB_DIR, RES_ENV_DIR, new Vector3(1.0f, 1.0f, 1.0f));

        // ── PROPS ──
        BuildWrapperPrefab("PF_PROP_Crate", "Assets/Art/_Legacy/Source/Highlands/Props/SM_WoodCrate.fbx", "M_Highlands_Props", PROP_PREFAB_DIR, RES_PROP_DIR, new Vector3(0.5f, 0.5f, 0.5f));
        BuildWrapperPrefab("PF_PROP_Barrel", "Assets/Art/_Legacy/Source/Highlands/Props/SM_Barrel.fbx", "M_Highlands_Props", PROP_PREFAB_DIR, RES_PROP_DIR, new Vector3(0.5f, 0.5f, 0.5f));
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
        // Keep the FBX root's axis-conversion rotation (Highlands/Quaternius import at ±90° X);
        // resetting it to identity lays the model on its side.
        model.transform.localRotation = fbxAsset.transform.localRotation;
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

    /// <summary>
    /// Same as BuildWrapperPrefab, but measures the FBX's own natural bounds at scale 1 and
    /// computes the scale needed to reach targetHorizontalSize (meters) on its largest XZ axis,
    /// instead of assuming a fixed multiplier — robust to whatever a given source pack's import
    /// scale turns out to be (see the 3.9 fix in CreatePrefabs).
    /// </summary>
    private static void BuildWrapperPrefabAutoFit(string prefabName, string fbxPath, string matName, string primaryDir, string resourceDir, float targetHorizontalSize)
    {
        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null)
        {
            Debug.LogWarning($"[AssetPipelineSetup] Missing FBX source: {fbxPath}");
            return;
        }

        GameObject probe = Object.Instantiate(fbxAsset);
        probe.transform.localScale = Vector3.one;
        Bounds natural = new Bounds();
        bool init = false;
        foreach (var r in probe.GetComponentsInChildren<Renderer>())
        {
            if (!init) { natural = r.bounds; init = true; }
            else natural.Encapsulate(r.bounds);
        }
        float naturalHorizontal = init ? Mathf.Max(natural.size.x, natural.size.z) : 1f;
        Object.DestroyImmediate(probe);

        float uniformScale = naturalHorizontal > 0.0001f ? targetHorizontalSize / naturalHorizontal : 1f;
        BuildWrapperPrefab(prefabName, fbxPath, matName, primaryDir, resourceDir, Vector3.one * uniformScale);
    }

    /// <summary>F3 3.10: Highlands Hut + a ring of Highlands wood-fence segments, standing in for
    /// a dedicated stable model neither source pack has (DECISIONS.md).</summary>
    private static void BuildStablePrefab(string prefabName, string primaryDir, string resourceDir)
    {
        GameObject hutFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/Highlands/Hut/SM_Hut.fbx");
        GameObject fenceFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/Highlands/Props/SM_WoodFence.fbx");
        if (hutFbx == null)
        {
            Debug.LogWarning("[AssetPipelineSetup] Missing FBX source: SM_Hut.fbx");
            return;
        }

        Material hutMat = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_DIR}/M_Highlands_Hut.mat");
        Material fenceMat = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_DIR}/M_Highlands_Props.mat");

        GameObject root = new GameObject(prefabName);

        // Measure the hut's own natural size and fit it to the same ~3.6m footprint as the other
        // 4-tile production buildings (Barracks/ArcheryRange/SiegeWorkshop/Academy).
        GameObject hutProbe = Object.Instantiate(hutFbx);
        hutProbe.transform.localScale = Vector3.one;
        Bounds hutBounds = new Bounds();
        bool hutInit = false;
        foreach (var r in hutProbe.GetComponentsInChildren<Renderer>())
        {
            if (!hutInit) { hutBounds = r.bounds; hutInit = true; }
            else hutBounds.Encapsulate(r.bounds);
        }
        float hutNaturalHorizontal = hutInit ? Mathf.Max(hutBounds.size.x, hutBounds.size.z) : 1f;
        Object.DestroyImmediate(hutProbe);
        const float targetHutSize = 2.6f; // smaller than the fenced paddock around it
        float hutScale = hutNaturalHorizontal > 0.0001f ? targetHutSize / hutNaturalHorizontal : 1f;

        GameObject hut = Object.Instantiate(hutFbx, root.transform);
        hut.name = "Model";
        hut.transform.localPosition = new Vector3(-0.6f, 0, -0.6f);
        hut.transform.localRotation = hutFbx.transform.localRotation;
        hut.transform.localScale = Vector3.one * hutScale;
        foreach (var rend in hut.GetComponentsInChildren<Renderer>())
        {
            if (hutMat != null) rend.sharedMaterial = hutMat;
        }
        foreach (var col in hut.GetComponentsInChildren<Collider>())
        {
            Object.DestroyImmediate(col);
        }

        // Paddock: a partial ring of fence segments behind/beside the hut (not fully enclosing the
        // approach side, so the footprint still reads as a single walkable-adjacent building).
        if (fenceFbx != null)
        {
            float radius = 2.1f;
            int[] ringDegrees = { 40, 90, 140, 220, 270, 320 };
            for (int i = 0; i < ringDegrees.Length; i++)
            {
                float rad = ringDegrees[i] * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
                GameObject fence = Object.Instantiate(fenceFbx, root.transform);
                fence.name = $"Fence_{i}";
                fence.transform.localPosition = pos;
                fence.transform.localRotation = Quaternion.Euler(0, -ringDegrees[i] + 90, 0) * fenceFbx.transform.localRotation;
                fence.transform.localScale = Vector3.one;
                foreach (var rend in fence.GetComponentsInChildren<Renderer>())
                {
                    if (fenceMat != null) rend.sharedMaterial = fenceMat;
                }
                foreach (var col in fence.GetComponentsInChildren<Collider>())
                {
                    Object.DestroyImmediate(col);
                }
            }
        }

        CreateChildAnchor(root.transform, "HealthBarAnchor", new Vector3(0, 3.0f, 0));
        CreateChildAnchor(root.transform, "SelectionAnchor", Vector3.zero);
        CreateChildAnchor(root.transform, "VFXAnchor", new Vector3(0, 0.5f, 0));

        PrefabUtility.SaveAsPrefabAsset(root, $"{primaryDir}/{prefabName}.prefab");
        PrefabUtility.SaveAsPrefabAsset(root, $"{resourceDir}/{prefabName}.prefab");
        Object.DestroyImmediate(root);
    }

    /// <summary>F3 3.11: Highlands WatchTower (DECISIONS.md: tower silhouette fits Observatory)
    /// plus a small emissive crystal as the "mathematical dressing" accessory, given its own
    /// prefab identity instead of sharing the plain WallTower/WatchTower asset unmodified.</summary>
    private static void BuildObservatoryPrefab(string prefabName, string primaryDir, string resourceDir)
    {
        GameObject towerFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/_Legacy/Source/Highlands/WatchTower/SM_WatchTower.fbx");
        if (towerFbx == null)
        {
            Debug.LogWarning("[AssetPipelineSetup] Missing FBX source: SM_WatchTower.fbx");
            return;
        }
        Material towerMat = AssetDatabase.LoadAssetAtPath<Material>($"{MAT_DIR}/M_Highlands_WatchTower.mat");

        GameObject root = new GameObject(prefabName);
        GameObject tower = Object.Instantiate(towerFbx, root.transform);
        tower.name = "Model";
        tower.transform.localPosition = Vector3.zero;
        tower.transform.localRotation = towerFbx.transform.localRotation;
        tower.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
        foreach (var rend in tower.GetComponentsInChildren<Renderer>())
        {
            if (towerMat != null) rend.sharedMaterial = towerMat;
        }
        foreach (var col in tower.GetComponentsInChildren<Collider>())
        {
            Object.DestroyImmediate(col);
        }

        // Simple procedural crystal accessory (no matching prop exists in either imported pack)
        GameObject crystal = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        crystal.name = "CrystalAccessory";
        crystal.transform.SetParent(root.transform, false);
        crystal.transform.localPosition = new Vector3(0, 4.4f, 0);
        crystal.transform.localScale = new Vector3(0.45f, 0.6f, 0.45f);
        Object.DestroyImmediate(crystal.GetComponent<Collider>());
        Material crystalMat = GetOrCreateMaterial("M_ObservatoryCrystal", null, null, new Color(0.35f, 0.55f, 0.95f));
        crystalMat.EnableKeyword("_EMISSION");
        crystalMat.SetColor("_EmissionColor", new Color(0.25f, 0.45f, 0.95f) * 1.5f);
        crystal.GetComponent<Renderer>().sharedMaterial = crystalMat;

        CreateChildAnchor(root.transform, "HealthBarAnchor", new Vector3(0, 5.2f, 0));
        CreateChildAnchor(root.transform, "SelectionAnchor", Vector3.zero);
        CreateChildAnchor(root.transform, "VFXAnchor", new Vector3(0, 4.4f, 0));

        PrefabUtility.SaveAsPrefabAsset(root, $"{primaryDir}/{prefabName}.prefab");
        PrefabUtility.SaveAsPrefabAsset(root, $"{resourceDir}/{prefabName}.prefab");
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

    /// <summary>
    /// F9 9.12: decor prefabs are static-batched at runtime (WorldDecorator.DecorateGround), which needs readable
    /// meshes in a player build; their editable materials get GPU instancing. Embedded FBX materials are read-only.
    /// </summary>
    public static void ConfigureDecorBatching()
    {
        var prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { RES_ENV_DIR, RES_PROP_DIR });
        int meshes = 0, mats = 0;
        foreach (var guid in prefabGuids)
        {
            foreach (var dep in AssetDatabase.GetDependencies(AssetDatabase.GUIDToAssetPath(guid), true))
            {
                if (AssetImporter.GetAtPath(dep) is ModelImporter mi && !mi.isReadable)
                {
                    mi.isReadable = true;
                    mi.SaveAndReimport();
                    meshes++;
                }
                else if (dep.EndsWith(".mat"))
                {
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(dep);
                    if (mat != null && !mat.enableInstancing) { mat.enableInstancing = true; EditorUtility.SetDirty(mat); mats++; }
                }
            }
        }
        Debug.Log($"[AssetPipelineSetup] Decor batching: {meshes} model(s) made readable, {mats} material(s) instanced.");
    }

    /// <summary>
    /// F9 9.9: the FREE KayKit pack has no attack or carry clip. Melee Attack = Use_Item, ranged units get an
    /// override controller with Throw; Carry = Walking_B while IsCarrying (Worker). Death = Death_A.
    /// </summary>
    public static void ConfigureUnitAnimator()
    {
        const string acPath = RES_CHR_DIR + "/AC_Unit_Humanoid.controller";
        const string general = "Assets/Art/_Legacy/Source/KayKit/Animations/Rig_Medium_General.fbx";
        const string movement = "Assets/Art/_Legacy/Source/KayKit/Animations/Rig_Medium_MovementBasic.fbx";
        var ac = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(acPath);
        var useItem = LoadClip(general, "Use_Item");
        var throwClip = LoadClip(general, "Throw");
        var carryClip = LoadClip(movement, "Walking_B");
        if (ac == null || useItem == null || throwClip == null || carryClip == null)
        {
            Debug.LogError("[AssetPipelineSetup] Unit animator: controller or KayKit clips missing.");
            return;
        }

        var sm = ac.layers[0].stateMachine;
        UnityEditor.Animations.AnimatorState State(string name)
        {
            foreach (var s in sm.states) if (s.state.name == name) return s.state;
            return null;
        }
        State("Attack").motion = useItem;

        if (System.Array.TrueForAll(ac.parameters, p => p.name != "IsCarrying"))
            ac.AddParameter("IsCarrying", AnimatorControllerParameterType.Bool);
        if (State("Carry") == null)
        {
            var walk = State("Walk");
            var carry = sm.AddState("Carry");
            carry.motion = carryClip;
            var ts = new[] { walk.AddTransition(carry), carry.AddTransition(walk), carry.AddTransition(State("Idle")), carry.AddTransition(State("Gather")) };
            ts[0].AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "IsCarrying");
            ts[1].AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0, "IsCarrying");
            ts[2].AddCondition(UnityEditor.Animations.AnimatorConditionMode.Less, 0.1f, "Speed");
            ts[3].AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "IsGathering");
            foreach (var t in ts) { t.hasExitTime = false; t.duration = 0.1f; }
        }
        EditorUtility.SetDirty(ac);

        const string aocPath = RES_CHR_DIR + "/AOC_Unit_Ranged.overrideController";
        var aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(aocPath);
        if (aoc == null)
        {
            aoc = new AnimatorOverrideController(ac);
            AssetDatabase.CreateAsset(aoc, aocPath);
        }
        aoc.runtimeAnimatorController = ac;
        aoc[useItem] = throwClip;
        EditorUtility.SetDirty(aoc);
    }

    private static AnimationClip LoadClip(string fbxPath, string name)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            if (o is AnimationClip c && c.name == name) return c;
        return null;
    }

    private static void CreateChildAnchor(Transform parent, string name, Vector3 localPos)
    {
        GameObject anchor = new GameObject(name);
        anchor.transform.SetParent(parent, false);
        anchor.transform.localPosition = localPos;
    }
}
