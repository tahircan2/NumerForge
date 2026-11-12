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

    // A refused purchase: the counter that is short flashes red and wobbles, so the reason is seen without reading the status line.
    public void Shortfall()
    {
        if (label == null) label = GetComponent<TMP_Text>();
        Color original = label.color;
        if (GameSettings.ReducedMotion || !isActiveAndEnabled) return;
        Tween.Custom(this, new TweenSettings<float>(1f, 0f, 0.7f, Ease.OutQuad),
            (c, k) =>
            {
                c.label.color = Color.Lerp(original, new Color(1f, 0.28f, 0.22f), k);
                float s = 1f + 0.18f * k;
                c.transform.localScale = new Vector3(s, s, 1f);
                c.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(k * 18f) * 7f * k);
            });
    }

    void OnDisable()
    {
        Tween.StopAll(onTarget: this);
        transform.localScale = Vector3.one;
        transform.localRotation = Quaternion.identity;
    }
}
