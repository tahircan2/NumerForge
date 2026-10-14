using PrimeTween;

// Presentation only: tweens never own or write authoritative gameplay state.
// Ownership: the MonoBehaviour that starts a tween on itself calls
// Tween.StopAll(onTarget: this) before restarting it and in OnDisable (covers pooled objects).
// A newer state change stops the previous visual tween; the latest authoritative value wins.
public static class PrimeTweenDefaults
{
    // Sized once before the first tween so the pool never grows (and warns) mid-match.
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot() => PrimeTweenConfig.SetTweensCapacity(512);

    public const float UiFast = 0.12f;
    public const float UiNormal = 0.18f;
    public const float UiSlow = 0.30f;
    public const float Impact = 0.15f;
    public const float Camera = 0.30f;
    public const float Weather = 1.0f;

    // Unscaled: the solo ESC menu pauses with timeScale 0 and UI must still animate.
    public static TweenSettings Ui(float duration = UiNormal, Ease ease = Ease.OutQuad) =>
        new TweenSettings(duration, ease, useUnscaledTime: true);

    public static TweenSettings World(float duration = Impact, Ease ease = Ease.OutQuad) =>
        new TweenSettings(duration, ease);
}
