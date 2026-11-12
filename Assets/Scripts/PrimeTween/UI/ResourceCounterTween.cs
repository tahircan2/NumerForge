using PrimeTween;
using TMPro;
using UnityEngine;

// Presentation only: rolls the displayed number toward the value the HUD feeds it.
[RequireComponent(typeof(TMP_Text))]
public class ResourceCounterTween : MonoBehaviour
{
    const float PulseScale = 1.12f, DropScale = 1.06f;

    TMP_Text label;
    int shown, target;
    bool initialized, restKnown;
    Color rest;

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
        Pulse(rise ? PulseScale : DropScale);
    }

    public void Pulse() => Pulse(PulseScale);

    void Pulse(float scale)
    {
        if (GameSettings.ReducedMotion || !isActiveAndEnabled) { transform.localScale = Vector3.one; return; }
        Tween.Custom(this, new TweenSettings<float>(scale, 1f, PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiNormal)),
            (c, s) => c.transform.localScale = new Vector3(s, s, 1f));
    }

    // A refused purchase: the counter that is short flashes red and wobbles, so the reason is seen without reading the status line.
    public void Shortfall()
    {
        if (label == null) label = GetComponent<TMP_Text>();
        // Rest colour is read once: a second refusal mid-flash would otherwise keep the red as its "original".
        if (!restKnown) { rest = label.color; restKnown = true; }
        Color original = rest;
        if (GameSettings.ReducedMotion || !isActiveAndEnabled) return;
        // Owned by the label, not this component: a number change (Set stops this component's tweens) must not freeze
        // the flash half red.
        Tween.StopAll(onTarget: label);
        Tween.Custom(label, new TweenSettings<float>(1f, 0f, PrimeTweenDefaults.Ui(0.7f)),
            (l, k) =>
            {
                l.color = Color.Lerp(original, new Color(1f, 0.28f, 0.22f), k);
                float s = 1f + 0.18f * k;
                l.transform.localScale = new Vector3(s, s, 1f);
                l.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(k * 18f) * 7f * k);
            });
    }

    void OnDisable()
    {
        Tween.StopAll(onTarget: this);
        if (label != null) Tween.StopAll(onTarget: label);
        transform.localScale = Vector3.one;
        transform.localRotation = Quaternion.identity;
        if (restKnown && label != null) label.color = rest;
    }
}
