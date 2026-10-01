using PrimeTween;
using UnityEngine;

// Presentation only: fade/scale-in on enable, fade-out then destroy on Dismiss. Knows nothing about what the message says.
[RequireComponent(typeof(CanvasGroup))]
public class NotificationTween : MonoBehaviour
{
    CanvasGroup group;

    void OnEnable()
    {
        group = GetComponent<CanvasGroup>();
        Tween.StopAll(onTarget: this);
        group.alpha = 0f;
        transform.localScale = new Vector3(0.9f, 0.9f, 1f);
        Tween.Custom(this, new TweenSettings<float>(0f, 1f, PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiNormal)),
            (n, t) => { n.group.alpha = t; n.transform.localScale = new Vector3(0.9f + 0.1f * t, 0.9f + 0.1f * t, 1f); });
    }

    public void Dismiss()
    {
        Tween.StopAll(onTarget: this);
        Tween.Custom(this, new TweenSettings<float>(group.alpha, 0f, PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiNormal)),
            (n, a) => n.group.alpha = a).OnComplete(this, n => Destroy(n.gameObject));
    }

    void OnDisable() => Tween.StopAll(onTarget: this);
}
