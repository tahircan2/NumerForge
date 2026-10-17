using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

/// <summary>
/// Picks the post-processing AA for the current quality level. MSAA (QualitySettings.antiAliasing, set per tier)
/// and a PPv2 AA mode never run together, so any tier with MSAA gets None here.
/// </summary>
[RequireComponent(typeof(PostProcessLayer))]
public class QualityAntiAliasing : MonoBehaviour
{
    private void OnEnable() => Apply();

    public void Apply()
    {
        var layer = GetComponent<PostProcessLayer>();
        int level = QualitySettings.GetQualityLevel();
        var previous = layer.antialiasingMode;
        layer.antialiasingMode = QualitySettings.antiAliasing > 0 ? PostProcessLayer.Antialiasing.None
            : GameSettings.PostAa() ?? level switch
        {
            1 => PostProcessLayer.Antialiasing.FastApproximateAntialiasing,
            2 or 3 => PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing, // P01: High dropped MSAA 4x (-4 ms GPU at 200 units)
            5 => PostProcessLayer.Antialiasing.TemporalAntialiasing,
            _ => PostProcessLayer.Antialiasing.None,
        };
        if (isActiveAndEnabled && previous == PostProcessLayer.Antialiasing.TemporalAntialiasing &&
            layer.antialiasingMode != previous)
            StartCoroutine(ClearStaleMotionVectors(layer));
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
