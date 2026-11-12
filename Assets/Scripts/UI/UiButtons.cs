using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Plate button: the fill tints through the normal ColorBlock; this adds the gold frame (brightens on hover, dims when
/// disabled), the label glow and a small scale swell. Still a plain <see cref="Button"/> for every caller.
/// </summary>
public class NfButton : Button
{
    private Image frame;
    private TMP_Text label;
    private Color labelRest;
    private bool labelLit;
    /// <summary>Menus that are driven from the keyboard set this so the focused button reads as lit.</summary>
    public bool litWhenSelected;

    public void Bind(Image frameImage, TMP_Text labelText) { frame = frameImage; label = labelText; }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        base.DoStateTransition(state, instant);
        bool lit = state == SelectionState.Highlighted || (litWhenSelected && state == SelectionState.Selected);
        if (lit && !instant && IsInteractable() && !labelLit) AudioService.PlayUi("click", 0.09f, 1.9f); // hover tick
        if (frame != null)
        {
            Color c = state == SelectionState.Disabled ? new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.3f)
                : lit ? UiTheme.GoldGlow
                : state == SelectionState.Pressed ? UiTheme.Gold * 0.8f : UiTheme.Gold;
            if (state != SelectionState.Disabled) c.a = 1f;
            frame.color = c;
        }
        if (label != null)
        {
            if (lit && !labelLit) { labelRest = label.color; labelLit = true; label.color = UiTheme.GoldGlow; }
            else if (!lit && labelLit) { label.color = labelRest; labelLit = false; }
        }
        if (label != null) label.alpha = state == SelectionState.Disabled ? 0.55f : 1f; // a blocked command reads as blocked
        float target = GameSettings.ReducedMotion ? 1f : lit ? 1.03f : state == SelectionState.Pressed ? 0.975f : 1f;
        if (instant || !isActiveAndEnabled || GameSettings.ReducedMotion) { transform.localScale = Vector3.one * target; return; }
        Tween.StopAll(onTarget: this);
        Tween.Custom(this, new TweenSettings<float>(transform.localScale.x, target, PrimeTweenDefaults.Ui(PrimeTweenDefaults.UiFast)),
            (b, v) => b.transform.localScale = Vector3.one * v);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        Tween.StopAll(onTarget: this);
        transform.localScale = Vector3.one;
        if (labelLit && label != null) label.color = labelRest;
        labelLit = false;
    }
}

/// <summary>
/// Main-menu entry: a glass strip that lights up, a gold spine that grows, the label that slides and a chevron that fades in.
/// All of it follows one hover value (0..1) driven by PrimeTween.
/// </summary>
public class NfMenuItem : Button
{
    private Image strip, spine;
    private TMP_Text chevron;
    private RectTransform labelRt;
    private TMP_Text label;
    private Color stripRest, stripLit, labelRest;
    private float amount;

    public void Bind(Image stripImage, Image spineImage, TMP_Text chevronText, TMP_Text labelText, Color stripNormal, Color stripHover)
    {
        strip = stripImage; spine = spineImage; chevron = chevronText; label = labelText;
        labelRt = (RectTransform)labelText.transform;
        stripRest = stripNormal; stripLit = stripHover; labelRest = labelText.color;
        Apply(0f);
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        base.DoStateTransition(state, instant);
        if (strip == null) return;
        float target = IsInteractable() && (state == SelectionState.Highlighted || state == SelectionState.Pressed) ? 1f : 0f;
        if (target > 0f && amount < 0.01f && !instant) AudioService.PlayUi("click", 0.09f, 1.9f); // hover tick
        Tween.StopAll(onTarget: this);
        if (instant || !isActiveAndEnabled || GameSettings.ReducedMotion) { Apply(target); return; }
        Tween.Custom(this, new TweenSettings<float>(amount, target, PrimeTweenDefaults.Ui(0.18f, Ease.OutCubic)), (m, v) => m.Apply(v));
    }

    private void Apply(float v)
    {
        amount = v;
        strip.color = Color.Lerp(stripRest, stripLit, v);
        spine.rectTransform.localScale = new Vector3(1f, Mathf.Lerp(0.3f, 1f, v), 1f);
        spine.color = Color.Lerp(UiTheme.Gold * 0.7f, UiTheme.GoldGlow, v);
        labelRt.anchoredPosition = new Vector2(GameSettings.ReducedMotion ? 0f : Mathf.Lerp(0f, 16f, v), 0f);
        label.color = Color.Lerp(labelRest, UiTheme.GoldGlow, v);
        var c = chevron.color; c.a = v; chevron.color = c;
        ((RectTransform)chevron.transform).anchoredPosition = new Vector2(GameSettings.ReducedMotion ? -30f : Mathf.Lerp(-30f, -22f, v), 0f);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        Tween.StopAll(onTarget: this);
        if (strip != null) Apply(0f);
    }
}
