using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// V10 TMP fonts: UI_Font_Body (Spectral SemiBold) and UI_Font_Heading (Cinzel, regular instance of the variable font; headings get TMP bold; falls back to body). Static
/// atlases so play mode never rewrites them; the charset is ASCII, Latin-1, Turkish and common punctuation.
/// <see cref="UiTheme"/> drops any other glyph (emoji, arrows) before TMP renders it.
/// </summary>
public static class UiArtBuilder
{
    private const string Out = "Assets/Art/Resources/UI/";
    private const string Essentials = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";

    [MenuItem("Tools/CSE377/Art/Build V10 UI Fonts")]
    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder("Assets/TextMesh Pro"))
        {
            UnityEditor.AssetPackage.Package.Import(Essentials, false);
            Debug.Log("[UiArtBuilder] Imported TMP Essential Resources; run the menu item again once the import finishes.");
            return;
        }
        var body = Make("Assets/Art/UI/Fonts/Spectral-SemiBold.ttf", "UI_Font_Body", 2048);
        var heading = Make("Assets/Art/UI/Fonts/Cinzel-Variable.ttf", "UI_Font_Heading", 2048);
        heading.fallbackFontAssetTable = new List<TMP_FontAsset> { body };
        EditorUtility.SetDirty(heading);
        AssetDatabase.SaveAssets();
        Debug.Log("[UiArtBuilder] Built UI_Font_Body and UI_Font_Heading");
    }

    private static TMP_FontAsset Make(string ttf, string name, int atlas)
    {
        string path = Out + name + ".asset";
        AssetDatabase.DeleteAsset(path);
        var fa = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>(ttf), 90, 9, GlyphRenderMode.SDFAA,
            atlas, atlas, AtlasPopulationMode.Dynamic, false);
        fa.name = name;
        if (!fa.TryAddCharacters(Charset(), out string missing))
            Debug.LogWarning($"[UiArtBuilder] {name} lacks: {missing}");
        fa.material.shader = Shader.Find("TextMeshPro/Distance Field");
        fa.material.SetFloat(ShaderUtilities.ID_Sharpness, 0.15f);
        fa.atlasPopulationMode = AtlasPopulationMode.Static;
        AssetDatabase.CreateAsset(fa, path);
        foreach (var t in fa.atlasTextures)
        {
            t.name = name + " Atlas";
            AssetDatabase.AddObjectToAsset(t, fa);
        }
        fa.material.name = name + " Material";
        AssetDatabase.AddObjectToAsset(fa.material, fa);
        return fa;
    }

    private static string Charset()
    {
        var sb = new StringBuilder();
        for (char c = ' '; c <= '~'; c++) sb.Append(c);
        for (char c = ' '; c <= 'ÿ'; c++) sb.Append(c);
        sb.Append("ĞğİıŞş–—‘’“”•…‰−"); // the body font has no arrows or ≤≥√; those are filtered at runtime

        return sb.ToString();
    }
}
