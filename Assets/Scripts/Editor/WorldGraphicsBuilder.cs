using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

/// <summary>
/// W-01: the grade of the world. Rewrites the global post-processing profile (<c>PP_Global</c>) with the look tuned against
/// the low gold sun of <see cref="WorldLighting"/>: a little more contrast and colour, warm highlights over cool shadows,
/// fire that blooms, a firmer vignette and ambient occlusion. Menu: Tools/CSE377/Art/Build W-01 Post FX.
/// </summary>
public static class WorldGraphicsBuilder
{
    private const string ProfilePath = "Assets/Art/Resources/PostFx/PP_Global.asset";

    [MenuItem("Tools/CSE377/Art/Build W-01 Post FX")]
    public static void BuildPostFx()
    {
        var profile = AssetDatabase.LoadAssetAtPath<PostProcessProfile>(ProfilePath);
        if (profile == null) { Debug.LogError("[WorldGraphicsBuilder] Missing " + ProfilePath); return; }

        if (profile.TryGetSettings(out ColorGrading grade))
        {
            grade.saturation.Override(12f);
            grade.contrast.Override(18f);
            grade.temperature.Override(10f);
            grade.tint.Override(4f);
            grade.postExposure.Override(0.15f);
            grade.lift.Override(new Vector4(0.97f, 0.99f, 1.04f, 0f));   // cool shadows
            grade.gain.Override(new Vector4(1.05f, 1f, 0.92f, 0f));      // warm highlights
        }
        if (profile.TryGetSettings(out Bloom bloom))
        {
            bloom.intensity.Override(0.45f);
            bloom.threshold.Override(0.95f);
            bloom.softKnee.Override(0.6f);
        }
        if (profile.TryGetSettings(out Vignette vignette)) vignette.intensity.Override(0.2f);
        if (profile.TryGetSettings(out AmbientOcclusion ao))
        {
            // OPT-01: SAO makes Forward render a DepthNormals pass (whole opaque scene again); MSVO only reads the depth
            // texture the shadows already need.
            ao.mode.Override(AmbientOcclusionMode.MultiScaleVolumetricObscurance);
            ao.intensity.Override(0.9f);
        }

        foreach (var setting in profile.settings) EditorUtility.SetDirty(setting); // the effects are sub-assets
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        Debug.Log("[WorldGraphicsBuilder] PP_Global graded.");
    }
}
