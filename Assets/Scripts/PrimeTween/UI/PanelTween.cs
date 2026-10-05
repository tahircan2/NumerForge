using PrimeTween;
using UnityEngine;

// Presentation only: fades a panel in whenever it is activated. Closing stays an instant SetActive(false) owned by the caller.
[RequireComponent(typeof(CanvasGroup))]
public class PanelTween : MonoBehaviour
{
    CanvasGroup group;

    void OnEnable() => Play(0f);

    // Restarts the fade; a list row calls Play(index * step) right after AddComponent to stagger.
    public void Play(float delay)
    {
        group = GetComponent<CanvasGroup>();
        Tween.StopAll(onTarget: this);
        if (GameSettings.ReducedMotion) { group.alpha = 1f; return; }
        group.alpha = 0f;
        var settings = PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiNormal);
        settings.startDelay = delay;
        Tween.Custom(this, new TweenSettings<float>(0f, 1f, settings), (p, a) => p.group.alpha = a);
    }

    void OnDisable()
    {
        Tween.StopAll(onTarget: this);
        if (group != null) group.alpha = 1f;
    }
}
