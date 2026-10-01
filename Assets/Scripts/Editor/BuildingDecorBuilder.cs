using System.IO;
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
