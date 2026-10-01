using UnityEngine;
using UnityEditor;

/// <summary>
/// Import defaults for raw pack files under Assets/Art/Source (docs/assets/ART_PIPELINE.md §3). Applied only on a
/// file's first import, so a deliberate per-file change in the Inspector is kept.
/// </summary>
public class ArtImportRules : AssetPostprocessor
{
    private const string SourceRoot = "Assets/Art/Source/";

    private void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(SourceRoot) || !assetImporter.importSettingsMissing) return;
        var m = (ModelImporter)assetImporter;
        m.useFileScale = true;
        m.globalScale = 1f;
        m.importCameras = false;
        m.importLights = false;
        m.importVisibility = false;
        m.importBlendShapes = false;
        m.isReadable = false;
        // Prefabs use the shared M_* materials in Assets/Art/Materials; per-model material copies break batching.
        m.materialImportMode = ModelImporterMaterialImportMode.None;
        // Multi-material packs: slots are mapped by imported material name (NatureArtBuilder); Crops keep their flat colours.
        if (assetPath.Contains("/Quaternius_NatureMegaKit/") || assetPath.Contains("/Quaternius_Crops/")
            || assetPath.Contains("/Quaternius_RPGPack/") || assetPath.Contains("/Quaternius_FarmBuildings/"))
            m.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        bool rigged = assetPath.Contains("/Characters/") || assetPath.Contains("/Animations/");
        m.animationType = rigged ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
        m.importAnimation = rigged;
    }

    private void OnPreprocessTexture()
    {
        if (assetPath.StartsWith("Assets/Art/Resources/UI/") && assetImporter.importSettingsMissing)
        {
            // V10 Kenney @2x sprites, white so UiTheme tints them; 9-slice borders measured from each file's alpha.
            var s = (TextureImporter)assetImporter;
            s.textureType = TextureImporterType.Sprite;
            s.spriteImportMode = SpriteImportMode.Single;
            s.mipmapEnabled = false;
            s.alphaIsTransparency = true;
            s.textureCompression = TextureImporterCompression.Uncompressed;
            s.filterMode = FilterMode.Bilinear;
            if (assetPath.Contains("/UI/Icons/")) return; // V11 icons: plain sprites, no 9-slice border
            string n = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            float b = n is "UI_Panel" or "UI_Frame" ? 28f : n is "UI_Card" or "UI_CardFrame" ? 20f : 0f;
            s.spriteBorder = b > 0f ? new Vector4(b, b, b, b) : new Vector4(12f, 10f, 12f, 10f);
            return;
        }
        if (!assetPath.StartsWith(SourceRoot) || !assetImporter.importSettingsMissing) return;
        var t = (TextureImporter)assetImporter;
        t.maxTextureSize = 2048;
        t.textureCompression = TextureImporterCompression.CompressedHQ; // BC7 on desktop
        t.mipmapEnabled = true;
        if (assetPath.Contains("/AmbientCG/")) t.anisoLevel = 8; // ground, seen at grazing angles
    }

    // Runtime audio (V9): Vorbis everywhere; long beds stream, short one-shots decode on load. Mono, the 3D voices pan.
    private void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith("Assets/Art/Resources/Audio/") || !assetImporter.importSettingsMissing) return;
        var a = (AudioImporter)assetImporter;
        bool longClip = assetPath.Contains("/Music/") || assetPath.Contains("/Ambience/");
        a.forceToMono = true;
        a.defaultSampleSettings = new AudioImporterSampleSettings
        {
            loadType = longClip ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad,
            compressionFormat = AudioCompressionFormat.Vorbis,
            quality = 0.5f,
            sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
        };
    }
}
