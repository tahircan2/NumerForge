using PrimeTween;
using UnityEngine;

// Presentation only: selection pop (1.35 -> 1) for a ring; the owner multiplies it into its own geometry.
public class SelectionTween : MonoBehaviour
{
    public float Scale { get; private set; } = 1f;

    void OnEnable()
    {
        Tween.StopAll(onTarget: this);
        if (GameSettings.ReducedMotion) { Scale = 1f; return; }
        Scale = 1.35f;
        Tween.Custom(this, new TweenSettings<float>(1.35f, 1f, PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiSlow, Ease.OutBack)), (s, v) => s.Scale = v);
    }

    void OnDisable() => Tween.StopAll(onTarget: this);
}
