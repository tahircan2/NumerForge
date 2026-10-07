using UnityEngine;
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
        layer.antialiasingMode = QualitySettings.antiAliasing > 0 ? PostProcessLayer.Antialiasing.None
            : GameSettings.PostAa() ?? level switch
        {
            1 => PostProcessLayer.Antialiasing.FastApproximateAntialiasing,
            2 or 3 => PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing, // P01: High dropped MSAA 4x (-4 ms GPU at 200 units)
            5 => PostProcessLayer.Antialiasing.TemporalAntialiasing,
            _ => PostProcessLayer.Antialiasing.None,
        };
    }
}
