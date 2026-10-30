using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Materials for the Blender-made props that share the town's look: the StylizedBuilding shader (AmbientCG stone/wood/roof/plaster,
/// triplanar in world space, grime from the ground up) with a one-pixel colour and a one-pixel region mask, so the tower, palisade,
/// farm and tools read as the same material family as the Town Center instead of flat toys.
/// </summary>
public static class BuildingMaterials
{
    public enum Region { None, Stone, Wood, Roof, Plaster }

    private const string Dir = "Assets/Art/Materials/";
    private const string Atlas = Dir + "M_KayKit_Hexagon_Atlas.mat";

    public static Material Textured(string name, Color color, Region region, float smooth = 0.1f)
    {
        var atlas = AssetDatabase.LoadAssetAtPath<Material>(Atlas) ?? throw new FileNotFoundException(Atlas);
        string path = Dir + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(atlas.shader); AssetDatabase.CreateAsset(mat, path); }
        mat.shader = atlas.shader;
        mat.CopyPropertiesFromMaterial(atlas);
        mat.SetTexture("_MainTex", Pixel("T_OV_c_" + Hex(color), color, true));
        mat.SetTexture("_MaskTex", Pixel("T_OV_mask_" + region, region switch
        {
            Region.Stone => new Color(1, 0, 0, 0), Region.Wood => new Color(0, 1, 0, 0), Region.Roof => new Color(0, 0, 1, 0),
            Region.Plaster => new Color(0, 0, 0, 1), _ => new Color(0, 0, 0, 0),
        }, false));
        mat.SetFloat("_Glossiness", smooth);
        mat.SetFloat("_GrimeStrength", 0.35f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

    private static Texture2D Pixel(string name, Color c, bool srgb)
    {
        string path = Dir + name + ".png";
        if (!File.Exists(path))
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color[16];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            t.SetPixels(px);
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.sRGBTexture = srgb; imp.mipmapEnabled = false; imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.filterMode = FilterMode.Point;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
