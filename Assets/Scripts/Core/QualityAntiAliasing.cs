using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

/// <summary>
/// Per-quality post-processing: picks the AA mode and switches the costly PP_Global effects off on low tiers.
/// MSAA (QualitySettings.antiAliasing) and a PPv2 AA mode never run together, so MSAA gets None here.
/// </summary>
[RequireComponent(typeof(PostProcessLayer))]
public class QualityAntiAliasing : MonoBehaviour
{
    // G3: ambient occlusion from High up, bloom from Low up; below that the override volume turns them off.
    private const int MinAoTier = 3, MinBloomTier = 1;

    private PostProcessVolume tierVolume;
    private AmbientOcclusion aoOff;
    private Bloom bloomOff;

    private void OnEnable() => Apply();

    private void OnDestroy()
    {
        if (tierVolume != null) RuntimeUtilities.DestroyVolume(tierVolume, true, true);
    }

    public void Apply()
    {
        var layer = GetComponent<PostProcessLayer>();
        int level = QualitySettings.GetQualityLevel();
        var previous = layer.antialiasingMode;
        layer.antialiasingMode = QualitySettings.antiAliasing > 0 ? PostProcessLayer.Antialiasing.None
            : GameSettings.PostAa() ?? GameSettings.TierAa(level);
        layer.subpixelMorphologicalAntialiasing.quality = level >= 3
            ? SubpixelMorphologicalAntialiasing.Quality.High : SubpixelMorphologicalAntialiasing.Quality.Medium;
        ApplyTierEffects(layer, level);
        if (isActiveAndEnabled && previous == PostProcessLayer.Antialiasing.TemporalAntialiasing &&
            layer.antialiasingMode != previous)
            StartCoroutine(ClearStaleMotionVectors(layer));
    }

    private void ApplyTierEffects(PostProcessLayer layer, int level)
    {
        if (tierVolume == null)
        {
            aoOff = ScriptableObject.CreateInstance<AmbientOcclusion>();
            aoOff.enabled.Override(false);
            bloomOff = ScriptableObject.CreateInstance<Bloom>();
            bloomOff.enabled.Override(false);
            // Lowest set bit of the layer's volume mask, so the camera sees it; above PP_Global and the weather grade.
            int mask = layer.volumeLayer.value, bit = 0;
            while (mask > 1 && (mask & 1) == 0) { mask >>= 1; bit++; }
            tierVolume = PostProcessManager.instance.QuickVolume(bit, 100f, aoOff, bloomOff);
        }
        aoOff.enabled.overrideState = level < MinAoTier;
        bloomOff.enabled.overrideState = level < MinBloomTier;
    }

    private IEnumerator ClearStaleMotionVectors(PostProcessLayer layer)
    {
        yield return new WaitForEndOfFrame(); // PPv2 updates cameraDepthFlags while rendering.
        if (layer.antialiasingMode == PostProcessLayer.Antialiasing.TemporalAntialiasing ||
            (layer.enabled && (layer.cameraDepthFlags & DepthTextureMode.MotionVectors) != 0)) yield break;
        var cam = GetComponent<Camera>();
        // shortcut: PPv2 is the only MotionVectors requester here; track owners if another camera effect is added.
        if (cam != null) cam.depthTextureMode &= ~DepthTextureMode.MotionVectors;
    }
}
