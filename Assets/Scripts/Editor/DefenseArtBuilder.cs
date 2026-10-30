using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>OV-05 defense art: tools/blender/ov05_defenses.py → PF_BLD_{Wall,Tower}_{Blue,Red}. Flat-colour parts; the pennant carries the team colour.</summary>
public static class DefenseArtBuilder
{
    private const string MatDir = "Assets/Art/Materials/";
    private const string OutDir = "Assets/Art/Resources/Buildings/";

    private static readonly (string name, Color color)[] WallSlots = { ("wood", new Color(0.80f, 0.58f, 0.34f)), ("wood_dark", new Color(0.52f, 0.36f, 0.22f)) };
    private static readonly (string name, Color color)[] TowerSlots =
    {
        ("stone", new Color(0.62f, 0.60f, 0.56f)), ("stone_dark", new Color(0.46f, 0.45f, 0.43f)), ("wood", new Color(0.80f, 0.58f, 0.34f)),
        ("wood_dark", new Color(0.52f, 0.36f, 0.22f)), ("roof", new Color(0.52f, 0.24f, 0.16f)),
    };

    [MenuItem("Tools/CSE377/Art/Build Defenses")]
    public static string Build()
    {
        Directory.CreateDirectory(OutDir);
        Make("Wall", "Assets/Art/Source/OV05/OV_wall.fbx", "Palisade", WallSlots);
        Make("Tower", "Assets/Art/Source/OV05/OV_tower.fbx", "Tower", TowerSlots);
        BuildBanner();
        AssetDatabase.SaveAssets();
        return "defense prefabs built";
    }

    /// <summary>The rally banner (ov41 OV_banner.fbx): Resources/Props/PF_PROP_Rally_Banner, cloth in a white-tinted material the marker colours per team.</summary>
    public static void BuildBanner()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Source/OV41/OV_banner.fbx") ?? throw new FileNotFoundException("OV_banner.fbx");
        Directory.CreateDirectory("Assets/Art/Resources/Props/");
        var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        root.name = "PF_PROP_Rally_Banner";
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            r.sharedMaterial = r.name == "Banner_Team" ? Flat("M_OV_banner_cloth", Color.white) : BuildingMaterials.Textured("M_OV_def_wood_dark", new Color(0.52f, 0.36f, 0.22f), BuildingMaterials.Region.Wood);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        var cloth = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "M_OV_banner_cloth.mat");
        cloth.SetInt("_Cull", 0); // seen from both sides
        EditorUtility.SetDirty(cloth);
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Art/Resources/Props/PF_PROP_Rally_Banner.prefab");
        Object.DestroyImmediate(root);
    }

    private static void Make(string type, string fbx, string bodyName, (string name, Color color)[] slots)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx) ?? throw new FileNotFoundException(fbx);
        foreach (string team in new[] { "Blue", "Red" })
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = $"PF_BLD_{type}_{team}";
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = r.name == "Banner_Team" ? Flat("M_OV_def_team_" + team, TeamColors.Of(team == "Red" ? "Player2" : "Player1"))
                        : BuildingMaterials.Textured("M_OV_def_" + slots[i].name, slots[i].color, RegionOf(slots[i].name));
                r.sharedMaterials = mats;
                r.receiveShadows = true;
            }
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(0.01f, root.GetComponentsInChildren<Renderer>()) });
            group.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(root, OutDir + root.name + ".prefab");
            Object.DestroyImmediate(root);
        }
    }

    private static BuildingMaterials.Region RegionOf(string slot) =>
        slot.StartsWith("stone") ? BuildingMaterials.Region.Stone : slot.StartsWith("wood") ? BuildingMaterials.Region.Wood : slot == "roof" ? BuildingMaterials.Region.Roof : BuildingMaterials.Region.None;

    private static Material Flat(string name, Color color)
    {
        string path = MatDir + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(mat, path); }
        mat.color = color;
        mat.SetFloat("_Glossiness", 0.1f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
