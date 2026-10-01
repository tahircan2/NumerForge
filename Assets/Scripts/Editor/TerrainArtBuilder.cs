using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// V6 ground and map dressing (docs/assets/ART_PIPELINE.md): terrain/cliff materials from AmbientCG textures, the
/// Polytope bridge, and the Contested Center rune obelisk with its circle and ruin ring. Visual only.
/// </summary>
public static class TerrainArtBuilder
{
    private const string Src = "Assets/Art/Source/";
    private const string MatDir = "Assets/Art/Resources/Materials/";

    [MenuItem("Tools/CSE377/Art/Build V6 Terrain")]
    public static void Build()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory("Assets/Art/Resources/Map");

        var terrain = Mat("M_Terrain_Layers", "Custom/TerrainLayers");
        terrain.SetTexture("_GrassTex", Tex("AmbientCG/Grass001_Color.jpg"));
        terrain.SetTexture("_DirtTex", Tex("AmbientCG/Ground037_Color.jpg"));
        terrain.SetTexture("_SandTex", Tex("AmbientCG/Ground054_Color.jpg"));
        terrain.SetTexture("_MudTex", Tex("AmbientCG/Ground094C_Color.jpg"));
        terrain.SetTexture("_RockTex", Tex("AmbientCG/Rock030_Color.jpg"));

        var cliff = Mat("M_Terrain_Cliff", "Standard");
        cliff.mainTexture = Tex("AmbientCG/Rock030_Color.jpg");
        cliff.mainTextureScale = new Vector2(6f, 3f);
        cliff.SetFloat("_Glossiness", 0.1f);

        var rune = Mat("M_RuneGlow", "Standard");
        rune.color = new Color(0.25f, 0.8f, 0.95f);
        rune.EnableKeyword("_EMISSION");
        rune.SetColor("_EmissionColor", new Color(0.2f, 0.9f, 1.4f));

        // Bridge (Polytope): the map builder fits width to X and length to Z around the root origin, so the deck runs
        // along Z and is centred on the root. LOD1 carries a duplicate collider, which is dropped.
        var bridge = new GameObject("PF_MAP_Bridge");
        var deck = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Polytope Studio/Lowpoly_Village/Prefabs/Modular/Bridge/PT_Wooden_Bridge_02.prefab"), bridge.transform);
        foreach (var c in deck.GetComponentsInChildren<MeshCollider>()) if (c.name.EndsWith("LOD1")) Object.DestroyImmediate(c);
        var b = LodZeroBounds(deck);
        if (b.size.x > b.size.z) deck.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        b = LodZeroBounds(deck);
        deck.transform.localPosition = new Vector3(-b.center.x, 0f, -b.center.z);
        Save(bridge, "Map/PF_MAP_Bridge");

        // Contested Center: rune menhir (Polytope, emissive rune decals), glowing rune disc, and a broken ring of smaller menhirs and rocks.
        var ob = new GameObject("PF_MAP_Obelisk");
        PtPiece(ob.transform, "Rocks/PT_Menhir_Rock_02", 5.2f, Vector3.zero, 0f);
        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "RuneCircle";
        disc.transform.SetParent(ob.transform, false);
        disc.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        disc.transform.localScale = new Vector3(4.4f, 0.02f, 4.4f);
        disc.GetComponent<Renderer>().sharedMaterial = rune;
        for (int i = 0; i < 6; i++)
        {
            float a = i * 60f + 15f;
            bool menhir = i % 2 == 0;
            PtPiece(ob.transform, menhir ? "Rocks/PT_Menhir_Rock_02" : "Rocks/PT_Generic_Rock_01", menhir ? 1.8f : 1.1f,
                Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 3.2f), a + 90f, !menhir);
        }
        Save(ob, "Map/PF_MAP_Obelisk");

        AssetDatabase.SaveAssets();
        Debug.Log("[TerrainArtBuilder] V6 terrain materials and map prefabs built.");
    }

    // Pack prefab keeps its own materials; sized to target metres (height, or longest side when byExtent).
    private static void PtPiece(Transform parent, string rel, float target, Vector3 pos, float yaw, bool byExtent = false)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Polytope Studio/Lowpoly_Environments/Prefabs/" + rel + ".prefab"), parent);
        var b = new Bounds(); bool first = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r.name.EndsWith("LOD1") || r.name.EndsWith("LOD2")) continue;
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        go.transform.localScale = Vector3.one * (target / Mathf.Max(byExtent ? Mathf.Max(b.size.x, b.size.z) : b.size.y, 0.001f));
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private static Texture2D Tex(string rel) => AssetDatabase.LoadAssetAtPath<Texture2D>(Src + rel);

    private static Material Mat(string name, string shader)
    {
        string path = MatDir + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(mat, path); }
        mat.shader = Shader.Find(shader);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Bounds LodZeroBounds(GameObject go)
    {
        var b = new Bounds(); bool first = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r.name.EndsWith("LOD1") || r.name.EndsWith("LOD2")) continue;
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    private static void Save(GameObject root, string rel)
    {
        foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Art/Resources/" + rel + ".prefab");
        Object.DestroyImmediate(root);
    }
}
