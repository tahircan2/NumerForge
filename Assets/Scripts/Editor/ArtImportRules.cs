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
        // OV-01: Mixamo clips retarget onto the Polytope Humanoid avatar.
        if (assetPath.Contains("/Mixamo/"))
        {
            m.animationType = ModelImporterAnimationType.Human;
            m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            m.importAnimation = true;
        }
    }

    // Mixamo locomotion and idles loop; strikes, hits and deaths play once. Root motion is baked: the unit moves itself.
    private void OnPreprocessAnimation()
    {
        if (!assetPath.StartsWith(SourceRoot + "Mixamo/") || !assetImporter.importSettingsMissing) return;
        var m = (ModelImporter)assetImporter;
        string n = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        bool loop = n.EndsWith("Idle") || n.Contains("Walk") || n.EndsWith("Run") || n.EndsWith("Aim") || n.EndsWith("Gather");
        var clips = m.defaultClipAnimations;
        foreach (var c in clips)
        {
            c.name = n;
            c.loopTime = loop;
            c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = true;
            c.keepOriginalOrientation = c.keepOriginalPositionY = c.keepOriginalPositionXZ = true;
        }
        m.clipAnimations = clips;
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
            if (n.StartsWith("NF_"))
            {
                ImportNumerForgeUi(s, n);
                return;
            }
            return;
        }
        if (!assetPath.StartsWith(SourceRoot) || !assetImporter.importSettingsMissing) return;
        var t = (TextureImporter)assetImporter;
        t.maxTextureSize = 2048;
        t.textureCompression = TextureImporterCompression.CompressedHQ; // BC7 on desktop
        t.mipmapEnabled = true;
        if (assetPath.Contains("/AmbientCG/")) t.anisoLevel = 8; // ground, seen at grazing angles
    }

    // NF_* sprites come from docs/assets/build_ui_art.py (@2x, white + alpha). Borders are (left, bottom, right, top) pixels.
    private static void ImportNumerForgeUi(TextureImporter s, string n)
    {
        if (n.StartsWith("NF_Tile_"))
        {   // seamless pattern mask sampled by the UiOrnament shader (alpha channel)
            s.textureType = TextureImporterType.Default;
            s.wrapMode = TextureWrapMode.Repeat;
            s.filterMode = FilterMode.Trilinear;
            s.mipmapEnabled = true;
            s.sRGBTexture = false;
            s.alphaIsTransparency = false;
            return;
        }
        if (n.StartsWith("NF_Bg"))
        {   // full-screen backdrops: photo-like, no alpha, compressed
            s.maxTextureSize = 2560;
            s.textureCompression = TextureImporterCompression.CompressedHQ;
            s.alphaIsTransparency = false;
            return;
        }
        s.spriteBorder = n switch
        {
            "NF_Panel" or "NF_Frame" => new Vector4(52f, 52f, 52f, 52f),
            "NF_Card" or "NF_CardFrame" => new Vector4(26f, 26f, 26f, 26f),
            "NF_Button" or "NF_ButtonFrame" => new Vector4(44f, 40f, 44f, 40f),
            "NF_Input" => new Vector4(40f, 36f, 40f, 36f),
            "NF_Bar" or "NF_BarFill" => new Vector4(34f, 30f, 34f, 30f),
            "NF_Pill" => new Vector4(36f, 36f, 36f, 36f),
            "NF_MenuItem" => new Vector4(52f, 0f, 200f, 0f),
            "NF_Divider" => new Vector4(200f, 0f, 200f, 0f),
            "NF_TitlePlate" => new Vector4(80f, 0f, 80f, 0f),
            _ => Vector4.zero,
        };
    }

    // Runtime audio (V9): Vorbis everywhere; long beds stream, short one-shots decode on load. Mono, the 3D voices pan.
    private void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith("Assets/Art/Resources/Audio/") || !assetImporter.importSettingsMissing) return;
        var a = (AudioImporter)assetImporter;
        a.forceToMono = true;
        a.defaultSampleSettings = AudioSettingsFor(assetPath);
    }

    // A one-shot must be decoded before the frame that plays it: without preload, the first Play() of every clip
    // waits for its data to load and the sound lands after the hit it belongs to.
    public static AudioImporterSampleSettings AudioSettingsFor(string path)
    {
        bool longClip = path.Contains("/Music/") || path.Contains("/Ambience/");
        return new AudioImporterSampleSettings
        {
            loadType = longClip ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad,
            compressionFormat = longClip ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM,
            quality = 0.5f,
            sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
            preloadAudioData = !longClip,
        };
    }
}
