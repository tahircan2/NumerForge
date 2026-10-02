using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// NumerForge UI materials (UiOrnament shader) in Resources/UI so UiTheme can Resources.Load them and the shader ships in
/// builds. Menu: Tools/CSE377/Art/Build NF UI Materials.
/// </summary>
public static class UiMaterialBuilder
{
    private const string Out = "Assets/Art/Resources/UI/";

    [MenuItem("Tools/CSE377/Art/Build NF UI Materials")]
    public static void Build()
    {
        var shader = Shader.Find("NumerForge/UI Ornament");
        if (shader == null) { Debug.LogError("[UiMaterialBuilder] shader NumerForge/UI Ornament not found"); return; }
        var rune = AssetDatabase.LoadAssetAtPath<Texture2D>(Out + "NF_Tile_Rune.png");
        var lattice = AssetDatabase.LoadAssetAtPath<Texture2D>(Out + "NF_Tile_Lattice.png");

        // Big glass panels: slow rune drift in arcane blue.
        Make("M_NF_Panel", shader, m =>
        {
            m.SetTexture("_PatternTex", rune);
            m.SetColor("_PatternColor", new Color(0.55f, 0.70f, 1f));
            m.SetFloat("_PatternTile", 512f);
            m.SetFloat("_PatternStrength", 0.06f);
            m.SetVector("_PatternDrift", new Vector4(6f, 3.5f, 0f, 0f));
        });
        // HUD plates: finer lattice, quieter.
        Make("M_NF_Lattice", shader, m =>
        {
            m.SetTexture("_PatternTex", lattice);
            m.SetColor("_PatternColor", new Color(0.6f, 0.74f, 1f));
            m.SetFloat("_PatternTile", 256f);
            m.SetFloat("_PatternStrength", 0.045f);
            m.SetVector("_PatternDrift", new Vector4(4f, 2.5f, 0f, 0f));
        });
        // Gold frames: the screen-wide light sweep.
        Make("M_NF_Frame", shader, m =>
        {
            m.SetFloat("_SheenStrength", 1.5f);
            m.SetColor("_SheenColor", new Color(1f, 0.93f, 0.66f));
            m.SetFloat("_SheenPeriod", 9f);
            m.SetFloat("_SheenWidth", 0.06f);
        });
        // Additive light: embers, halos, rays, rune rings.
        Make("M_NF_Glow", shader, m =>
        {
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
        });
        AssetDatabase.SaveAssets();
        Debug.Log("[UiMaterialBuilder] built NF UI materials in " + Out);
    }

    private static void Make(string name, Shader shader, System.Action<Material> setup)
    {
        string path = Out + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        setup(m);
        EditorUtility.SetDirty(m);
    }
}
