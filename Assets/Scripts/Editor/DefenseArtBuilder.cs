using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>OV-05 defense art: tools/blender/ov05_defenses.py → PF_BLD_{Wall,Tower}_{Blue,Red}. Flat-colour parts; the pennant carries the team colour.</summary>
public static class DefenseArtBuilder
{
    private const string MatDir = "Assets/Art/Materials/";
    private const string OutDir = "Assets/Art/Resources/Buildings/";

    private static readonly (string name, Color color)[] WallSlots = { ("wood", new Color(0.55f, 0.38f, 0.21f)), ("wood_dark", new Color(0.34f, 0.22f, 0.13f)) };
    private static readonly (string name, Color color)[] TowerSlots =
    {
        ("stone", new Color(0.52f, 0.50f, 0.46f)), ("stone_dark", new Color(0.36f, 0.35f, 0.33f)), ("wood", new Color(0.55f, 0.38f, 0.21f)),
        ("wood_dark", new Color(0.34f, 0.22f, 0.13f)), ("roof", new Color(0.42f, 0.18f, 0.12f)),
    };

    [MenuItem("Tools/CSE377/Art/Build Defenses")]
    public static string Build()
    {
        Directory.CreateDirectory(OutDir);
        Make("Wall", "Assets/Art/Source/OV05/OV_wall.fbx", "Palisade", WallSlots);
        Make("Tower", "Assets/Art/Source/OV05/OV_tower.fbx", "Tower", TowerSlots);
        AssetDatabase.SaveAssets();
        return "defense prefabs built";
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
                        : Flat("M_OV_def_" + slots[i].name, slots[i].color);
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
