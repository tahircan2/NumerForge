using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// V10 UI theme for the code-built uGUI screens: Kenney fantasy frames and UI Pack buttons (white, tinted here) in dark
/// wood + gold, Cinzel headings, Noto Sans body. Sprites and fonts load from Resources/UI (UiArtBuilder, ArtImportRules).
/// </summary>
public static class UiTheme
{
    public static readonly Color Wood = new Color(0.11f, 0.085f, 0.06f, 0.95f);
    public static readonly Color WoodDark = new Color(0.06f, 0.05f, 0.04f, 0.94f);
    public static readonly Color Gold = new Color(0.96f, 0.74f, 0.18f, 1f);
    public static readonly Color GoldText = new Color(1f, 0.84f, 0.32f);
    public static readonly Color GoldGlow = new Color(1f, 0.93f, 0.45f);
    public static readonly Color Ivory = new Color(0.96f, 0.92f, 0.82f);
    public static readonly Color Muted = new Color(0.72f, 0.68f, 0.60f);
    public static readonly Color ButtonWood = new Color(0.47f, 0.36f, 0.22f);
    public static readonly Color Approve = new Color(0.17f, 0.44f, 0.20f);
    public static readonly Color Reject = new Color(0.68f, 0.21f, 0.18f);
    public static readonly Color Arcane = new Color(0.20f, 0.38f, 0.62f);

    // Type scale at the 1920x1080 reference; SizeSmall is the floor for any screen-space text.
    public const float SizeSmall = 16f, SizeBody = 18f, SizeHud = 20f, SizeTitle = 28f;

    private static readonly System.Collections.Generic.List<CanvasScaler> scalers = new System.Collections.Generic.List<CanvasScaler>();

    public static void ConfigureScaler(CanvasScaler scaler)
    {
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        scalers.Add(scaler);
        RefreshScalers();
    }

    /// <summary>A larger UI scale shrinks the reference canvas, so everything draws bigger.</summary>
    public static void RefreshScalers()
    {
        scalers.RemoveAll(s => s == null);
        var reference = new Vector2(1920f, 1080f) / GameSettings.UiScale;
        foreach (var s in scalers) s.referenceResolution = reference;
    }

    // @2x source sprites drawn at 1x on the 1920x1080 reference canvas.
    private const float SpriteScale = 2f;

    private static TMP_FontAsset body, heading;
    public static TMP_FontAsset Body => body != null ? body : body = Resources.Load<TMP_FontAsset>("UI/UI_Font_Body");
    public static TMP_FontAsset Heading => heading != null ? heading : heading = Resources.Load<TMP_FontAsset>("UI/UI_Font_Heading");

    /// <summary>V11 icon/portrait/glyph from Resources/UI/Icons (IconArtBuilder); null if missing.</summary>
    public static Sprite Icon(string name) => Resources.Load<Sprite>("UI/Icons/" + name);

    /// <summary>Icon on the left of a <see cref="Button"/>; the label moves right to clear it.</summary>
    public static Image ButtonIcon(Button b, string icon)
    {
        var rt = Rect(b.gameObject, "Icon", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
        rt.sizeDelta = new Vector2(34f, 34f);
        rt.anchoredPosition = new Vector2(24f, 2f);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = Icon(icon);
        img.preserveAspect = true;
        img.raycastTarget = false;
        var label = b.transform.Find("Label");
        if (label != null) ((RectTransform)label).offsetMin = new Vector2(44f, 5f);
        return img;
    }

    public static RectTransform Rect(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin = default, Vector2 offsetMax = default)
    {
        var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rt.SetParent(parent.transform, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        return rt;
    }

    public static Image Sliced(GameObject go, string sprite, Color color, bool raycast)
    {
        var img = go.AddComponent<Image>();
        img.sprite = Resources.Load<Sprite>("UI/" + sprite);
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = SpriteScale;
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    /// <summary>Tinted fill under a gold ornament frame; <paramref name="card"/> uses the plainer frame for small plates.</summary>
    public static Image Panel(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color? fill = null,
        bool card = false, bool raycast = true)
    {
        var rt = Rect(parent, name, anchorMin, anchorMax);
        var img = Sliced(rt.gameObject, card ? "UI_Card" : "UI_Panel", fill ?? Wood, raycast);
        Sliced(Rect(rt.gameObject, "Frame", Vector2.zero, Vector2.one).gameObject, card ? "UI_CardFrame" : "UI_Frame", Gold, false);
        return img;
    }

    public static TextMeshProUGUI Text(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin,
        Vector2 offsetMax, float size, Color color, string text, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft,
        bool heading = false)
    {
        var t = Rect(parent, name, anchorMin, anchorMax, offsetMin, offsetMax).gameObject.AddComponent<TextMeshProUGUI>();
        t.font = heading ? Heading : Body;
        t.textPreprocessor = GlyphFilter.Instance;
        size = Mathf.Max(size, SizeSmall);
        t.fontSize = size;
        t.enableAutoSizing = true;
        t.fontSizeMin = Mathf.Max(SizeSmall, size - 4f);
        t.fontSizeMax = size;
        t.color = color;
        t.alignment = align;
        t.overflowMode = TextOverflowModes.Ellipsis;
        t.raycastTarget = false;
        t.text = text;
        return t;
    }

    public static Button Button(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, string label, Color tint,
        UnityAction onClick = null, float size = SizeSmall)
    {
        var rt = Rect(parent, name, anchorMin, anchorMax);
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = Sliced(rt.gameObject, "UI_Button", tint, true);
        var cb = b.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.45f, 1.3f, 0.7f); // warm glow over the wood tint
        cb.pressedColor = new Color(0.7f, 0.7f, 0.7f);
        cb.selectedColor = Color.white;
        cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.8f);
        b.colors = cb;
        if (onClick != null) b.onClick.AddListener(onClick);
        rt.gameObject.AddComponent<GoldHover>();
        // Bottom inset clears the button's baked depth edge.
        Text(rt.gameObject, "Label", Vector2.zero, Vector2.one, new Vector2(6f, 5f), new Vector2(-6f, -2f), size, Ivory, label,
            TextAlignmentOptions.Center);
        return b;
    }

    public static TMP_InputField Input(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, string placeholder,
        float size = SizeSmall)
    {
        var rt = Rect(parent, name, anchorMin, anchorMax);
        rt.gameObject.SetActive(false);
        Sliced(rt.gameObject, "UI_Input", new Color(0.92f, 0.87f, 0.76f), true);
        var area = Rect(rt.gameObject, "Text Area", Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f));
        area.gameObject.AddComponent<RectMask2D>();
        var ph = Text(area.gameObject, "Placeholder", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, size,
            new Color(0.38f, 0.32f, 0.25f, 0.85f), placeholder);
        ph.enableAutoSizing = false;
        ph.fontStyle = FontStyles.Italic;
        var txt = Text(area.gameObject, "Text", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, size,
            new Color(0.16f, 0.11f, 0.07f), "");
        txt.enableAutoSizing = false;
        txt.textPreprocessor = null; // the input field owns caret indices; typed text must reach it unchanged
        var f = rt.gameObject.AddComponent<TMP_InputField>();
        f.textViewport = area;
        f.textComponent = txt;
        f.placeholder = ph;
        f.fontAsset = Body;
        f.pointSize = size;
        rt.gameObject.SetActive(true);
        return f;
    }

    /// <summary>Read-only fill bar (a non-interactive Slider) on a dark track.</summary>
    public static Slider Bar(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color fill, out Image fillImage)
    {
        var rt = Rect(parent, name, anchorMin, anchorMax);
        Sliced(rt.gameObject, "UI_Bar", WoodDark, false);
        var area = Rect(rt.gameObject, "FillArea", Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
        var f = Rect(area.gameObject, "Fill", Vector2.zero, Vector2.one);
        fillImage = Sliced(f.gameObject, "UI_Bar", fill, false);
        var s = rt.gameObject.AddComponent<Slider>();
        s.transition = Selectable.Transition.None;
        s.interactable = false;
        s.fillRect = f;
        return s;
    }

    /// <summary>Drops characters the UI fonts cannot draw (emoji, variation selectors) plus the space after them.</summary>
    private sealed class GlyphFilter : ITextPreprocessor
    {
        public static readonly GlyphFilter Instance = new GlyphFilter();
        private readonly StringBuilder sb = new StringBuilder();

        private static bool Drawable(char c) => c < 0x80 || (!char.IsSurrogate(c) && Body != null && Body.HasCharacter(c));

        public string PreprocessText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            int i = 0;
            while (i < text.Length && Drawable(text[i])) i++;
            if (i == text.Length) return text;

            sb.Clear().Append(text, 0, i);
            bool dropped = false;
            for (; i < text.Length; i++)
            {
                char c = text[i];
                if (!Drawable(c)) { dropped = true; continue; }
                if (!(dropped && c == ' ')) sb.Append(c);
                dropped = false;
            }
            return sb.ToString();
        }
    }
}

/// <summary>Button label turns glowing gold and the button swells a touch while the pointer is over it.</summary>
public class GoldHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
{
    private TMP_Text label;
    private Color rest;
    private Button button;

    private void Awake() { button = GetComponent<Button>(); }

    public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e)
    {
        if (button != null && !button.interactable) return;
        if (label == null) { label = GetComponentInChildren<TMP_Text>(); if (label != null) rest = label.color; }
        if (label != null) label.color = UiTheme.GoldGlow;
        transform.localScale = Vector3.one * 1.04f;
    }

    public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e)
    {
        if (label != null) label.color = rest;
        transform.localScale = Vector3.one;
    }

    private void OnDisable()
    {
        if (label != null) label.color = rest;
        transform.localScale = Vector3.one;
    }
}
