using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// NumerForge UI theme for the code-built uGUI screens: "arcane obsidian" glass plates with antique-gold frames, a drifting
/// rune pattern and a screen-wide light sweep (NF_* sprites from docs/assets/build_ui_art.py, UiOrnament shader), Cinzel
/// headings, Spectral body. Sprites, materials and fonts load from Resources/UI.
/// </summary>
public static class UiTheme
{
    // Names kept from the wood theme so every call site follows the new palette.
    public static readonly Color Wood = new Color(0.070f, 0.092f, 0.140f, 0.96f);       // panel glass
    public static readonly Color WoodDark = new Color(0.035f, 0.050f, 0.082f, 0.90f);   // inset cards
    public static readonly Color Gold = new Color(0.90f, 0.72f, 0.34f, 1f);
    public static readonly Color GoldText = new Color(1f, 0.86f, 0.48f);
    public static readonly Color GoldGlow = new Color(1f, 0.95f, 0.66f);
    public static readonly Color Ivory = new Color(0.95f, 0.93f, 0.88f);
    public static readonly Color Muted = new Color(0.60f, 0.66f, 0.76f);
    public static readonly Color ButtonWood = new Color(0.15f, 0.21f, 0.38f);           // night blue: orders (default)
    public static readonly Color ButtonBronze = new Color(0.62f, 0.43f, 0.17f);         // forged bronze: train, research, primary
    public static readonly Color ButtonEmerald = new Color(0.10f, 0.31f, 0.26f);        // build
    public static readonly Color ButtonViolet = new Color(0.44f, 0.24f, 0.60f);         // Essence operations
    public static readonly Color ButtonDanger = new Color(0.50f, 0.18f, 0.19f);         // demolish, cancel
    public static readonly Color Approve = new Color(0.16f, 0.55f, 0.32f);
    public static readonly Color Reject = new Color(0.74f, 0.22f, 0.22f);
    public static readonly Color Arcane = new Color(0.20f, 0.46f, 0.86f);
    public static readonly Color ArcaneGlow = new Color(0.45f, 0.72f, 1f);

    // Type scale at the 1920x1080 reference; SizeSmall is the floor for any screen-space text.
    public const float SizeSmall = 16f, SizeBody = 18f, SizeHud = 20f, SizeTitle = 28f;

    private static readonly System.Collections.Generic.List<CanvasScaler> scalers = new System.Collections.Generic.List<CanvasScaler>();

    public static void ConfigureScaler(CanvasScaler scaler)
    {
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        // Expand: the 1920x1080 reference always fits; ultrawide gets extra width, 16:10 and 4:3 extra height.
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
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
    public static Sprite Icon(string name) => Resources.Load<Sprite>("UI/Icons/" + name)
        ?? (name == "Unit_Scout" ? Resources.Load<Sprite>("UI/Icons/Unit_Cavalry") : null);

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

    private static readonly System.Collections.Generic.Dictionary<string, Material> materials = new System.Collections.Generic.Dictionary<string, Material>();

    /// <summary>UiOrnament material from Resources/UI (UiMaterialBuilder); null falls back to the default UI shader.</summary>
    public static Material Mat(string name)
    {
        if (materials.TryGetValue(name, out var m) && m != null) return m;
        m = Resources.Load<Material>("UI/" + name);
        materials[name] = m;
        return m;
    }

    /// <summary>Pixel layout: anchor + pivot + position/size in canvas units (1920x1080 reference).</summary>
    public static RectTransform At(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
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

    /// <summary>
    /// Glass plate under an ornament frame. Big panels carry the drifting rune pattern; <paramref name="card"/> is the plain
    /// small plate (chips, inset cards).
    /// </summary>
    public static Image Panel(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color? fill = null,
        bool card = false, bool raycast = true, string pattern = "M_NF_Panel")
    {
        UiMotion.Ensure();
        var rt = Rect(parent, name, anchorMin, anchorMax);
        var img = Sliced(rt.gameObject, card ? "NF_Card" : "NF_Panel", fill ?? Wood, raycast);
        if (!card) img.material = Mat(pattern);
        var frame = Sliced(Rect(rt.gameObject, "Frame", Vector2.zero, Vector2.one).gameObject, card ? "NF_CardFrame" : "NF_Frame", Gold, false);
        frame.material = Mat("M_NF_Frame");
        return img;
    }

    /// <summary>
    /// Full-screen dim for modals (ESC, victory): flat dim, soft vignette and a slowly turning rune seal behind the box.
    /// Returns the root; the caller adds the box as the next child.
    /// </summary>
    public static GameObject ModalBackdrop(GameObject parent, string name, float dim = 0.6f)
    {
        var root = Rect(parent, name, Vector2.zero, Vector2.one).gameObject;
        var flat = root.AddComponent<Image>();
        flat.color = new Color(0.01f, 0.02f, 0.05f, dim);
        Shade(root, "Vignette", Vector2.zero, Vector2.one, "NF_Vignette", new Color(0f, 0.01f, 0.03f, 0.8f));
        var seal = Light(root, "Seal", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(0.45f, 0.72f, 1f, 0.14f), "NF_RuneRing");
        seal.rectTransform.sizeDelta = new Vector2(1000f, 1000f);
        seal.gameObject.AddComponent<UiSpin>().degreesPerSecond = 3f;
        return root;
    }

    /// <summary>Hairline divider with a centre diamond.</summary>
    public static Image Divider(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin = default,
        Vector2 offsetMax = default)
    {
        var rt = Rect(parent, name, anchorMin, anchorMax, offsetMin, offsetMax);
        var img = Sliced(rt.gameObject, "NF_Divider", new Color(Gold.r, Gold.g, Gold.b, 0.85f), false);
        img.pixelsPerUnitMultiplier = SpriteScale;
        return img;
    }

    /// <summary>Additive soft light (embers, halos, rays); <paramref name="sprite"/> is NF_Glow, NF_Ray or NF_RuneRing.</summary>
    public static Image Light(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color color, string sprite = "NF_Glow")
    {
        var rt = Rect(parent, name, anchorMin, anchorMax);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = Resources.Load<Sprite>("UI/" + sprite);
        img.material = Mat("M_NF_Glow");
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>Flat tinted gradient/vignette image from an NF_* sprite (NF_GradH, NF_GradV, NF_Vignette).</summary>
    public static Image Shade(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, string sprite, Color color,
        bool flipX = false, bool flipY = false)
    {
        var rt = Rect(parent, name, anchorMin, anchorMax);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = Resources.Load<Sprite>("UI/" + sprite);
        img.color = color;
        img.raycastTarget = false;
        rt.localScale = new Vector3(flipX ? -1f : 1f, flipY ? -1f : 1f, 1f);
        return img;
    }

    /// <summary>Letter-spaced text (menu labels, headings): TMP character spacing in 1/100 em.</summary>
    public static TextMeshProUGUI Spaced(TextMeshProUGUI t, float spacing)
    {
        t.characterSpacing = spacing;
        return t;
    }

    public static TextMeshProUGUI Text(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin,
        Vector2 offsetMax, float size, Color color, string text, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft,
        bool heading = false)
    {
        var t = Rect(parent, name, anchorMin, anchorMax, offsetMin, offsetMax).gameObject.AddComponent<TextMeshProUGUI>();
        t.font = heading ? Heading : Body;
        if (heading) t.fontStyle = FontStyles.Bold; // the Cinzel asset is the variable font's regular instance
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

    /// <summary>A small frameless button drawn from two bars: "down" (chevron), "check" or "cross". The HUD font has no
    /// symbol glyphs, so these are shapes, not text. The caller places it; <paramref name="plate"/> adds a round back.</summary>
    public static Button GlyphButton(GameObject parent, string name, string glyph, Color color, float side, bool plate = false,
        UnityAction onClick = null)
    {
        var rt = Rect(parent, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        rt.sizeDelta = new Vector2(side, side);
        var back = plate ? Sliced(rt.gameObject, "NF_Pill", new Color(WoodDark.r, WoodDark.g, WoodDark.b, 0.95f), true)
                         : rt.gameObject.AddComponent<Image>();
        if (!plate) back.color = Color.clear;  // still the click target
        Button b = rt.gameObject.AddComponent<NfButton>();
        b.targetGraphic = back;
        if (onClick != null) b.onClick.AddListener(onClick);
        // (x, y, length, angle) of each bar, as shares of the side
        var bars = glyph == "down" ? new[] { (-0.13f, 0f, 0.40f, -45f), (0.13f, 0f, 0.40f, 45f) }
                 : glyph == "check" ? new[] { (-0.19f, -0.09f, 0.28f, -45f), (0.09f, 0.02f, 0.55f, 45f) }
                 : new[] { (0f, 0f, 0.62f, -45f), (0f, 0f, 0.62f, 45f) };
        foreach (var (x, y, length, angle) in bars)
        {
            var bar = Rect(rt.gameObject, "Bar", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            bar.sizeDelta = new Vector2(length * side, Mathf.Max(2f, side * 0.11f));
            bar.anchoredPosition = new Vector2(x * side, y * side);
            bar.localRotation = Quaternion.Euler(0f, 0f, angle);
            var img = bar.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }
        return b;
    }

    public static Button Button(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, string label, Color tint,
        UnityAction onClick = null, float size = SizeSmall)
    {
        UiMotion.Ensure();
        var rt = Rect(parent, name, anchorMin, anchorMax);
        var b = rt.gameObject.AddComponent<NfButton>();
        b.targetGraphic = Sliced(rt.gameObject, "NF_Button", tint, true);
        var cb = b.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.3f, 1.25f, 1.15f);
        cb.pressedColor = new Color(0.72f, 0.72f, 0.78f);
        cb.selectedColor = Color.white;
        cb.disabledColor = new Color(0.40f, 0.40f, 0.45f, 0.85f);
        cb.fadeDuration = 0.08f;
        b.colors = cb;
        if (onClick != null) b.onClick.AddListener(onClick);
        var frame = Sliced(Rect(rt.gameObject, "Frame", Vector2.zero, Vector2.one).gameObject, "NF_ButtonFrame", Gold, false);
        frame.material = Mat("M_NF_Frame");
        var text = Text(rt.gameObject, "Label", Vector2.zero, Vector2.one, new Vector2(6f, 3f), new Vector2(-6f, -3f), size, Ivory, label,
            TextAlignmentOptions.Center);
        b.Bind(frame, text);
        return b;
    }

    /// <summary>
    /// Main-menu entry (glass strip + gold spine + chevron). <paramref name="primary"/> lights the label gold at rest.
    /// </summary>
    public static Button MenuItem(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, string label,
        UnityAction onClick, bool primary = false, float size = 26f, Color? labelColor = null)
    {
        UiMotion.Ensure();
        var rt = Rect(parent, name, anchorMin, anchorMax);
        var b = rt.gameObject.AddComponent<NfMenuItem>();
        b.transition = Selectable.Transition.None;
        var stripNormal = new Color(0.07f, 0.10f, 0.16f, primary ? 0.78f : 0.55f);
        var stripLit = new Color(0.16f, 0.22f, 0.36f, 0.92f);
        var strip = Sliced(rt.gameObject, "NF_MenuItem", stripNormal, true);
        b.targetGraphic = strip;
        var spine = Rect(rt.gameObject, "Spine", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 6f), new Vector2(4f, -6f))
            .gameObject.AddComponent<Image>();
        spine.raycastTarget = false;
        var chevron = Text(rt.gameObject, "Chevron", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-60f, 0f), Vector2.zero,
            34f, GoldGlow, "›", TextAlignmentOptions.MidlineRight);
        ((RectTransform)chevron.transform).anchoredPosition = new Vector2(-30f, 0f);
        var text = Text(rt.gameObject, "Label", Vector2.zero, Vector2.one, new Vector2(34f, 0f), new Vector2(-70f, 0f), size,
            labelColor ?? (primary ? GoldText : Ivory), label, TextAlignmentOptions.MidlineLeft);
        Spaced(text, 6f);
        if (onClick != null) b.onClick.AddListener(onClick);
        b.Bind(strip, spine, chevron, text, stripNormal, stripLit);
        return b;
    }

    private static readonly Color InputIdle = new Color(0.07f, 0.095f, 0.145f, 0.96f);
    private static readonly Color InputFocused = new Color(0.11f, 0.15f, 0.22f, 0.98f);

    public static TMP_InputField Input(GameObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, string placeholder,
        float size = SizeSmall)
    {
        var rt = Rect(parent, name, anchorMin, anchorMax);
        rt.gameObject.SetActive(false);
        var back = Sliced(rt.gameObject, "NF_Input", InputIdle, true);
        // Focus is visible: a gold frame and a lighter field (owner playtest 2026-11-10: clicking gave no feedback).
        var frame = Sliced(Rect(rt.gameObject, "Focus", Vector2.zero, Vector2.one).gameObject, "NF_ButtonFrame", Gold, false);
        frame.enabled = false;
        var area = Rect(rt.gameObject, "Text Area", Vector2.zero, Vector2.one, new Vector2(10f, 4f), new Vector2(-10f, -4f));
        area.gameObject.AddComponent<RectMask2D>();
        var ph = Text(area.gameObject, "Placeholder", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, size,
            new Color(0.52f, 0.58f, 0.68f, 0.8f), placeholder);
        ph.enableAutoSizing = false;
        ph.fontStyle = FontStyles.Italic;
        var txt = Text(area.gameObject, "Text", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, size,
            Ivory, "");
        txt.enableAutoSizing = false;
        txt.textPreprocessor = null; // the input field owns caret indices; typed text must reach it unchanged
        // A long line scrolls with the caret; the default ellipsis hid what was being typed.
        txt.overflowMode = TextOverflowModes.Overflow;
        txt.textWrappingMode = TextWrappingModes.NoWrap;
        var f = rt.gameObject.AddComponent<TMP_InputField>();
        f.lineType = TMP_InputField.LineType.SingleLine;
        f.customCaretColor = true;
        f.caretColor = GoldGlow;
        f.caretWidth = 2;
        f.selectionColor = new Color(Gold.r, Gold.g, Gold.b, 0.35f);
        f.onSelect.AddListener(_ => { frame.enabled = true; back.color = InputFocused; });
        f.onDeselect.AddListener(_ => { frame.enabled = false; back.color = InputIdle; });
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
        Sliced(rt.gameObject, "NF_Bar", new Color(0.03f, 0.04f, 0.07f, 0.92f), false);
        var area = Rect(rt.gameObject, "FillArea", Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
        var f = Rect(area.gameObject, "Fill", Vector2.zero, Vector2.one);
        fillImage = Sliced(f.gameObject, "NF_BarFill", fill, false);
        var s = rt.gameObject.AddComponent<Slider>();
        s.transition = Selectable.Transition.None;
        s.interactable = false;
        s.fillRect = f;
        return s;
    }

    /// <summary>Preserves player/model content while keeping the existing font glyph filter.</summary>
    public static void PreserveContent(TMP_Text text) => text.textPreprocessor = GlyphFilter.Raw;

    public static void RefreshLanguage()
    {
        foreach(var text in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
            if(text.textPreprocessor==GlyphFilter.Instance) { text.ForceMeshUpdate(true,true); text.SetLayoutDirty(); }
    }

    /// <summary>Drops characters the UI fonts cannot draw (emoji, variation selectors) plus the space after them.</summary>
    private sealed class GlyphFilter : ITextPreprocessor
    {
        public static readonly GlyphFilter Instance = new GlyphFilter(true);
        public static readonly GlyphFilter Raw = new GlyphFilter(false);
        private readonly bool translate;
        private GlyphFilter(bool translate) { this.translate=translate; }
        private readonly StringBuilder sb = new StringBuilder();

        private static bool Drawable(char c)
        {
            if (c < 0x80) return true;
            // technical/symbol/dingbat blocks, variation selectors and the joiner are emoji parts: never drawn
            if ((c >= 0x2300 && c <= 0x23FF) || (c >= 0x2600 && c <= 0x27BF) || (c >= 0x2B00 && c <= 0x2BFF) || (c >= 0xFE00 && c <= 0xFE0F) || c == 0x200D)
                return false;
            return !char.IsSurrogate(c) && Body != null && Body.HasCharacter(c);
        }

        public string PreprocessText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if(translate) text=UiText.Translate(text);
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
