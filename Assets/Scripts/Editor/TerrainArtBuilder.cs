using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// V6 ground and map dressing (docs/assets/ART_PIPELINE.md): terrain/cliff materials from AmbientCG textures, the
/// Kenney Castle Kit bridge, and the Contested Center obelisk with its rune circle and ruined wall. Visual only.
/// </summary>
public static class TerrainArtBuilder
{
    private const string Src = "Assets/Art/Source/";
    private const string MatDir = "Assets/Art/Resources/Materials/";
    private const string Kit = Src + "Kenney_CastleKit/";

    [MenuItem("Tools/CSE377/Art/Build V6 Terrain")]
    public static void Build()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory("Assets/Art/Resources/Map");

        var terrain = Mat("M_Terrain_Layers", "Custom/TerrainLayers");
        terrain.SetTexture("_GrassTex", Tex("AmbientCG/Grass001_Color.jpg"));
        terrain.SetTexture("_DirtTex", Tex("AmbientCG/Ground037_Color.jpg"));
        terrain.SetTexture("_SandTex", Tex("AmbientCG/Ground054_Color.jpg"));
        terrain.SetTexture("_RockTex", Tex("AmbientCG/Rock030_Color.jpg"));

        var cliff = Mat("M_Terrain_Cliff", "Standard");
        cliff.mainTexture = Tex("AmbientCG/Rock030_Color.jpg");
        cliff.mainTextureScale = new Vector2(6f, 3f);
        cliff.SetFloat("_Glossiness", 0.1f);

        var kit = Mat("M_Kenney_CastleKit", "Standard");
        kit.mainTexture = Tex("Kenney_CastleKit/Textures/variation-a.png");
        kit.SetFloat("_Glossiness", 0.1f);

        var rune = Mat("M_RuneGlow", "Standard");
        rune.color = new Color(0.25f, 0.8f, 0.95f);
        rune.EnableKeyword("_EMISSION");
        rune.SetColor("_EmissionColor", new Color(0.2f, 0.9f, 1.4f));

        // Bridge: the builder fits width to X and length to Z, so the deck must run along Z.
        var bridge = new GameObject("PF_MAP_Bridge");
        var deck = Piece(bridge.transform, "bridge-straight", kit);
        var b = new Bounds(deck.position, Vector3.zero);
        foreach (var r in deck.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
        if (b.size.x > b.size.z) deck.localRotation = Quaternion.Euler(0f, 90f, 0f);
        Save(bridge, "Map/PF_MAP_Bridge");

        // Contested Center: obelisk pillar, glowing rune disc, and a broken ring of half walls.
        var ob = new GameObject("PF_MAP_Obelisk");
        var pillar = Piece(ob.transform, "wall-pillar", kit);
        pillar.localScale = new Vector3(1.6f, 4.5f, 1.6f);
        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "RuneCircle";
        disc.transform.SetParent(ob.transform, false);
        disc.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        disc.transform.localScale = new Vector3(4.4f, 0.02f, 4.4f);
        disc.GetComponent<Renderer>().sharedMaterial = rune;
        for (int i = 0; i < 6; i++)
        {
            float a = i * 60f + 15f;
            var ruin = Piece(ob.transform, i % 2 == 0 ? "wall-half" : "wall-pillar", kit);
            ruin.localPosition = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 3.2f);
            ruin.localRotation = Quaternion.Euler(0f, a + 90f, 0f);
            ruin.localScale = Vector3.one * (i % 2 == 0 ? 1.4f : 0.9f);
        }
        Save(ob, "Map/PF_MAP_Obelisk");

        AssetDatabase.SaveAssets();
        Debug.Log("[TerrainArtBuilder] V6 terrain materials and map prefabs built.");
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

    private static Transform Piece(Transform parent, string file, Material mat)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Kit + file + ".fbx"), parent);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var m = r.sharedMaterials;
            for (int i = 0; i < m.Length; i++) m[i] = mat;
            r.sharedMaterials = m;
        }
        return go.transform;
    }

    private static void Save(GameObject root, string rel)
    {
        foreach (var c in root.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Art/Resources/" + rel + ".prefab");
        Object.DestroyImmediate(root);
    }
}
