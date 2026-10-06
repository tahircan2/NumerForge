using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Keeps the authored label and its layout slot; only overflowing text moves inside a native clip.
public sealed class HudTextReveal : MonoBehaviour
{
    private TMP_Text label;
    private RectTransform viewport;
    private string lastText;
    private float nextMeasure, distance, elapsed;
    public float Offset { get; private set; }

    public static void Install(TMP_Text text)
    {
        if (text == null || text.GetComponent<HudTextReveal>() != null) return;
        var rt = text.rectTransform;
        var clip = new GameObject(text.name + "_Viewport", typeof(RectTransform), typeof(RectMask2D));
        var box = (RectTransform)clip.transform;
        box.SetParent(rt.parent, false);
        box.SetSiblingIndex(rt.GetSiblingIndex());
        box.anchorMin = rt.anchorMin; box.anchorMax = rt.anchorMax; box.pivot = rt.pivot;
        box.sizeDelta = rt.sizeDelta; box.anchoredPosition = rt.anchoredPosition;
        rt.SetParent(box, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var reveal = text.gameObject.AddComponent<HudTextReveal>();
        reveal.label = text; reveal.viewport = box;
        text.enableAutoSizing = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
    }

    public static float RevealOffset(float time, float overflow, bool reducedMotion)
    {
        if (overflow <= 0) return 0;
        float travel = overflow / 30f;
        float phase = time % (travel + 4f);
        // Reduced motion uses discrete pages instead of a continuous animation.
        if (reducedMotion) return phase < 2 ? 0 : Mathf.Min(overflow, Mathf.Ceil((phase - 2) / 3) * 90);
        return Mathf.Clamp((phase - 2f) * 30f, 0, overflow);
    }

    private void LateUpdate()
    {
        if (label == null || viewport == null) return;
        if (Time.unscaledTime >= nextMeasure || label.text != lastText)
        {
            nextMeasure = Time.unscaledTime + .25f;
            lastText = label.text;
            float width = label.GetPreferredValues(label.text, float.PositiveInfinity, viewport.rect.height).x;
            float next = Mathf.Max(0, width - viewport.rect.width);
            if (next == 0 || Mathf.Abs(next - distance) > Mathf.Max(20, distance * .2f)) elapsed = 0;
            distance = next;
            label.rectTransform.sizeDelta = new Vector2(distance, 0);
        }
        elapsed += Time.unscaledDeltaTime;
        Offset = RevealOffset(elapsed, distance, GameSettings.ReducedMotion);
        label.rectTransform.anchoredPosition = new Vector2(distance * label.rectTransform.pivot.x - Offset, 0);
    }
}
