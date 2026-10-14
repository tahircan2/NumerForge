using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>OV-04 farm art: tools/blender/ov04_farm.py → PF_BLD_Farm_{Blue,Red}. Field, fence and scarecrow are flat-colour parts; the scarecrow's banner carries the team colour.</summary>
public static class FarmArtBuilder
{
    private const string Fbx = "Assets/Art/Source/OV04/OV_farm.fbx";
    private const string MatDir = "Assets/Art/Materials/";
    private const string OutDir = "Assets/Art/Resources/Buildings/";

    private static readonly (string name, Color color)[] FieldSlots =
    {
        ("soil", new Color(0.30f, 0.20f, 0.12f)), ("furrow", new Color(0.40f, 0.28f, 0.17f)), ("wheat", new Color(0.83f, 0.68f, 0.27f)),
        ("wheat_green", new Color(0.52f, 0.62f, 0.22f)), ("wood", new Color(0.55f, 0.38f, 0.21f)), ("wood_dark", new Color(0.34f, 0.22f, 0.13f)),
        ("straw", new Color(0.78f, 0.65f, 0.33f)),
    };

    [MenuItem("Tools/CSE377/Art/Build Farm")]
    public static string Build()
    {
        Directory.CreateDirectory(OutDir);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx) ?? throw new FileNotFoundException(Fbx);
        foreach (string team in new[] { "Blue", "Red" })
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = $"PF_BLD_Farm_{team}";
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    if (r.name == "Banner_Team") mats[i] = Flat("M_OV_farm_team_" + team, TeamColors.Of(team == "Red" ? "Player2" : "Player1"));
                    else if (r.name == "Scarecrow") mats[i] = Flat("M_OV_farm_" + FieldSlots[4 + i].name, FieldSlots[4 + i].color);
                    else mats[i] = Flat("M_OV_farm_" + FieldSlots[i].name, FieldSlots[i].color);
                }
                r.sharedMaterials = mats;
                r.receiveShadows = true;
            }
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(0.01f, root.GetComponentsInChildren<Renderer>()) });
            group.RecalculateBounds();
            PrefabUtility.SaveAsPrefabAsset(root, OutDir + root.name + ".prefab");
            Object.DestroyImmediate(root);
        }
        AssetDatabase.SaveAssets();
        return "farm prefabs built";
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
