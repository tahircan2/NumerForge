using PrimeTween;
using UnityEngine;

// Presentation only: fades a panel in whenever it is activated. Closing stays an instant SetActive(false) owned by the caller.
[RequireComponent(typeof(CanvasGroup))]
public class PanelTween : MonoBehaviour
{
    CanvasGroup group;

    void OnEnable()
    {
        group = GetComponent<CanvasGroup>();
        Tween.StopAll(onTarget: this);
        group.alpha = 0f;
        Tween.Custom(this, 0f, 1f, PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiNormal), (p, a) => p.group.alpha = a);
    }

    void OnDisable()
    {
        Tween.StopAll(onTarget: this);
        if (group != null) group.alpha = 1f;
    }
}
