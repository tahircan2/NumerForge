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
        if (assetPath.Contains("/Quaternius_NatureMegaKit/") || assetPath.Contains("/Quaternius_Crops/"))
            m.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        bool rigged = assetPath.Contains("/Characters/") || assetPath.Contains("/Animations/");
        m.animationType = rigged ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
        m.importAnimation = rigged;
    }

    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(SourceRoot) || !assetImporter.importSettingsMissing) return;
        var t = (TextureImporter)assetImporter;
        t.maxTextureSize = 2048;
        t.textureCompression = TextureImporterCompression.Compressed;
        t.mipmapEnabled = true;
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
