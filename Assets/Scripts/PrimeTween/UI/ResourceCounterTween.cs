using PrimeTween;
using TMPro;
using UnityEngine;

// Presentation only: rolls the displayed number toward the value the HUD feeds it.
[RequireComponent(typeof(TMP_Text))]
public class ResourceCounterTween : MonoBehaviour
{
    const float PulseScale = 1.12f;

    TMP_Text label;
    int shown, target;
    bool initialized;

    public void Set(int value)
    {
        if (label == null) label = GetComponent<TMP_Text>();
        if (!initialized || !isActiveAndEnabled || GameSettings.ReducedMotion)
        {
            initialized = true;
            Tween.StopAll(onTarget: this);
            shown = target = value;
            label.text = value.ToString();
            return;
        }
        if (value == target) return;

        bool rise = value > target;
        target = value;
        Tween.StopAll(onTarget: this);
        Tween.Custom(this, new TweenSettings<float>(shown, value, PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiSlow)),
            (c, v) => { c.shown = Mathf.RoundToInt(v); c.label.text = c.shown.ToString(); });
        if (rise) Pulse();
    }

    public void Pulse()
    {
        if (GameSettings.ReducedMotion || !isActiveAndEnabled) { transform.localScale = Vector3.one; return; }
        Tween.Custom(this, new TweenSettings<float>(PulseScale, 1f, PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiNormal)),
            (c, s) => c.transform.localScale = new Vector3(s, s, 1f));
    }

    void OnDisable()
    {
        Tween.StopAll(onTarget: this);
        transform.localScale = Vector3.one;
    }
}
