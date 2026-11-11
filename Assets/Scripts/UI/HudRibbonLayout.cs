using UnityEngine;

/// <summary>Keeps the original ribbon at normal width; narrow canvases put status chips on a second row.</summary>
public sealed class HudRibbonLayout : MonoBehaviour
{
    private struct Placement
    {
        public RectTransform rect;
        public Vector2 min, max, pivot, position, size;
        public Placement(RectTransform r)
        {
            rect = r; min = r.anchorMin; max = r.anchorMax; pivot = r.pivot;
            position = r.anchoredPosition; size = r.sizeDelta;
        }
        public void Restore()
        {
            rect.anchorMin = min; rect.anchorMax = max; rect.pivot = pivot;
            rect.sizeDelta = size; rect.anchoredPosition = position;
        }
    }

    private RectTransform ribbon;
    private Placement[] original;
    private float lastWidth = -1f;
    public bool Compact { get; private set; }

    private void OnEnable() => Refresh();
    private void OnRectTransformDimensionsChange() => Refresh();

    public void Refresh()
    {
        if (ribbon == null) ribbon = (RectTransform)transform;
        float width = ribbon.rect.width;
        if (width < 1 || Mathf.Abs(width - lastWidth) < .1f) return;
        if (original == null)
        {
            var canvas = transform.parent;
            original = new[]
            {
                new Placement(ribbon),
                new Placement((RectTransform)transform.Find("Age_Plaque")),
                new Placement((RectTransform)transform.Find("WeatherText_Chip")),
                new Placement((RectTransform)transform.Find("NetStatusText_Chip")),
                new Placement((RectTransform)canvas.Find("AI_StatusBadge_Viewport")),
                new Placement((RectTransform)canvas.Find("Toasts")),
                new Placement((RectTransform)canvas.Find("HypothesisBadge")),
                new Placement((RectTransform)canvas.Find("AICommander_Panel")),
            };
        }
        lastWidth = width; // Height changes can re-enter this callback.
        foreach (var placement in original) placement.Restore();
        Compact = width < 1910f;
        var status = original[4].rect;
        status.anchorMin = new Vector2(.52f, 1); status.anchorMax = new Vector2(.725f, 1);
        status.pivot = new Vector2(.5f, 1); status.sizeDelta = new Vector2(0, 40); status.anchoredPosition = new Vector2(0, -78);
        if (!Compact) return;

        ribbon.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 120f);
        Place(original[1].rect, new Vector2(.5f, 1), new Vector2(0, -64), new Vector2(300, 52));
        Place(original[2].rect, new Vector2(0, 1), new Vector2(14, -66), new Vector2(236, 46));
        Place(original[3].rect, new Vector2(0, 1), new Vector2(258, -66), new Vector2(210, 46));
        Place(original[4].rect, Vector2.one, new Vector2(-14, -70), new Vector2(300, 40));
        original[5].rect.anchoredPosition -= Vector2.up * 52;
        original[6].rect.anchoredPosition -= Vector2.up * 52;
        var drawer = original[7].rect;
        drawer.anchorMax = new Vector2(drawer.anchorMax.x, 1);
        drawer.offsetMax = new Vector2(drawer.offsetMax.x, -128);
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = size; rect.anchoredPosition = position;
    }
}
