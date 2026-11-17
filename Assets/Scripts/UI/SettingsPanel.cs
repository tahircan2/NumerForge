using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Settings screen (R2-03) over <see cref="GameSettings"/>; the lobby and the ESC menu each host one.</summary>
public static class SettingsPanel
{
    // Display settings are a draft until Uygula: a resolution or mode change can leave the player on a screen they cannot
    // read, so nothing reaches the screen by itself. Closing the panel drops the draft.
    private sealed class DisplayDraft
    {
        public Vector2Int Res;
        public int Mode, Quality, Aa, Cap;
        public bool VSync;
        public void Load()
        {
            Res = GameSettings.Resolution; Mode = GameSettings.WindowMode; Quality = GameSettings.Quality;
            Aa = GameSettings.Aa; VSync = GameSettings.VSync; Cap = GameSettings.FrameCap;
        }
        public bool Dirty => Res != GameSettings.Resolution || Mode != GameSettings.WindowMode || Quality != GameSettings.Quality ||
                             Aa != GameSettings.Aa || VSync != GameSettings.VSync || Cap != GameSettings.FrameCap;
        public void Commit() => GameSettings.SetDisplay(Res, Mode, Quality, Aa, VSync, Cap);
    }

    private sealed class Refresher : MonoBehaviour
    {
        public readonly List<Action> Rows = new List<Action>();
        public readonly DisplayDraft Draft = new DisplayDraft();
        private void OnEnable() { Draft.Load(); GameSettings.Changed += Refresh; Refresh(); }
        public void Reload() { Draft.Load(); Refresh(); }
        private void OnDisable() => GameSettings.Changed -= Refresh;
        public void Refresh() { foreach (var r in Rows) r(); }
    }

    private sealed class Release : MonoBehaviour, IPointerUpHandler
    {
        public Action OnRelease;
        public void OnPointerUp(PointerEventData e) => OnRelease?.Invoke();
    }

    /// <summary>Builds the panel under <paramref name="parent"/>, inactive; the caller toggles it.</summary>
    public static GameObject Build(GameObject parent)
    {
        var overlay = UiTheme.ModalBackdrop(parent, "SettingsPanel", .92f);
        var box = UiTheme.Panel(overlay, "Box", new Vector2(0.27f, 0.05f), new Vector2(0.73f, 0.95f), UiTheme.Wood);
        var root = box.gameObject;
        root.AddComponent<PanelTween>();
        var refresher = root.AddComponent<Refresher>();
        UiTheme.Text(root, "Title", new Vector2(0f, 0.93f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -10f),
            UiTheme.SizeTitle, UiTheme.GoldText, "Ayarlar", TextAlignmentOptions.Center, true);

        var viewport = UiTheme.Rect(root, "RowsViewport", new Vector2(0f,.12f),new Vector2(1f,.85f),new Vector2(32,0),new Vector2(-32,0));
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = root.AddComponent<ScrollRect>();
        scroll.viewport=viewport; scroll.horizontal=false; scroll.movementType=ScrollRect.MovementType.Clamped;
        // One page per tab (C8); a tab swaps the scroll content.
        string[] tabNames = { "Görüntü", "Ses", "Oyun", "Erişim", "Kontroller" };
        var pages = new RectTransform[tabNames.Length];
        var tabButtons = new Button[tabNames.Length];
        for (int p = 0; p < pages.Length; p++)
        {
            var page = UiTheme.Rect(viewport.gameObject, "Rows_" + tabNames[p], new Vector2(0,1), Vector2.one);
            page.pivot = new Vector2(.5f,1);
            var layout = page.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            page.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            pages[p] = page;
        }
        Action<int> showTab = t =>
        {
            for (int p = 0; p < pages.Length; p++)
            {
                pages[p].gameObject.SetActive(p == t);
                tabButtons[p].targetGraphic.color = p == t ? UiTheme.Gold : UiTheme.ButtonWood;
            }
            scroll.content = pages[t];
            scroll.verticalNormalizedPosition = 1f;
        };
        for (int p = 0; p < tabNames.Length; p++)
        {
            int t = p;
            float x0 = 0.03f + p * 0.19f;
            tabButtons[p] = UiTheme.Button(root, "Tab_" + tabNames[p], new Vector2(x0, 0.865f), new Vector2(x0 + 0.18f, 0.925f), tabNames[p],
                UiTheme.ButtonWood, () => showTab(t), UiTheme.SizeSmall);
        }
        var list = pages[0];
        var track=UiTheme.Rect(root,"SettingsScroll",new Vector2(1,.12f),new Vector2(1,.85f),new Vector2(-20,0),new Vector2(-12,0));
        var bar=track.gameObject.AddComponent<Scrollbar>();
        var thumb=UiTheme.Rect(track.gameObject,"Thumb",Vector2.zero,Vector2.one);
        bar.targetGraphic=UiTheme.Sliced(thumb.gameObject,"NF_Pill",UiTheme.Gold,true); bar.handleRect=thumb; bar.direction=Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar=bar; scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;

        var resolutions = GameSettings.Resolutions();
        var draft = refresher.Draft;
        Cycle(list, refresher, "Dil / Language",()=>GameSettings.Language==0?"Türkçe":"English",
            d=>GameSettings.Language=Wrap(GameSettings.Language+d,2));
        Cycle(list, refresher, "Çözünürlük", () => draft.Res.x + " × " + draft.Res.y, d =>
        {
            int i = Mathf.Max(0, resolutions.IndexOf(draft.Res));
            draft.Res = resolutions[Wrap(i + d, resolutions.Count)];
        });
        Cycle(list, refresher, "Pencere modu", () => GameSettings.ModeNames[draft.Mode],
            d => draft.Mode = Wrap(draft.Mode + d, GameSettings.ModeNames.Length));
        Cycle(list, refresher, "Kalite", () => QualitySettings.names[draft.Quality],
            d => draft.Quality = Wrap(draft.Quality + d, QualitySettings.names.Length));
        Cycle(list, refresher, "Kenar yumuşatma", () => GameSettings.AaLabelFor(draft.Aa, draft.Quality),
            d => draft.Aa = Wrap(draft.Aa + d, GameSettings.AaNames.Length));
        Cycle(list, refresher, "Dikey senkron", () => draft.VSync ? "Açık" : "Kapalı", _ => draft.VSync = !draft.VSync);
        Cycle(list, refresher, "Kare sınırı", () => draft.VSync ? "Dikey senkronla" : draft.Cap == 0 ? $"Otomatik ({GameSettings.AutoFrameCap} FPS)" : draft.Cap + " FPS",
            d => draft.Cap = GameSettings.FrameCaps[Wrap(Array.IndexOf(GameSettings.FrameCaps, draft.Cap) + d, GameSettings.FrameCaps.Length)]);
        ApplyRow(list, refresher);
        Slide(list, refresher, "Arayüz ölçeği", 0.8f, 1.25f, () => GameSettings.UiScale, v => GameSettings.UiScale = v,
            v => Mathf.RoundToInt(v * 100f) + "%", true);

        Cycle(list, refresher, "Mini harita boyutu", () => HudOverlay.MinimapPercents[GameSettings.MinimapSize] + "%",
            d => GameSettings.MinimapSize = (GameSettings.MinimapSize + d + HudOverlay.MinimapPercents.Length) % HudOverlay.MinimapPercents.Length);
        list = pages[1];
        string[] names = { "Ana ses", "Müzik", "Efekt sesi", "Ortam sesi", "Arayüz sesi" };
        for (int i = 0; i < GameSettings.Channels.Length; i++)
        {
            string ch = GameSettings.Channels[i];
            Slide(list, refresher, names[i], 0f, 1f, () => GameSettings.Volume(ch), v => GameSettings.SetVolume(ch, v),
                v => Mathf.RoundToInt(v * 100f) + "%", false);
        }

        Slide(list, refresher, "Yürüyüş sesi", 0f, 1f, () => GameSettings.StepVolume, v => GameSettings.StepVolume = v,
            v => Mathf.RoundToInt(v * 100f) + "%", false);
        list = pages[2];
        Slide(list, refresher, "Kamera hızı", 0.5f, 2f, () => GameSettings.CameraSpeed, v => GameSettings.CameraSpeed = v,
            v => v.ToString("0.0") + "×", false);
        Cycle(list, refresher, "Kenardan kaydırma", () => GameSettings.EdgeScroll ? "Açık" : "Kapalı", _ => GameSettings.EdgeScroll = !GameSettings.EdgeScroll);
        Cycle(list, refresher, "Üretim şeridi", () => GameSettings.StripAlways ? "Her zaman açık" : "Tuşla (M)", _ => GameSettings.StripAlways = !GameSettings.StripAlways);
        list = pages[3];
        Cycle(list, refresher, "Hareketi azalt", () => GameSettings.ReducedMotion ? "Açık" : "Kapalı", _ => GameSettings.ReducedMotion = !GameSettings.ReducedMotion);
        Slide(list, refresher, "Keşfedilmiş sis aydınlığı", GameSettings.FogExploredMin, GameSettings.FogExploredMax,
            () => GameSettings.FogExplored, v => GameSettings.FogExplored = v, v => Mathf.RoundToInt(v * 100f) + "%", false);
        Cycle(list, refresher, "Atmosfer", () => GameSettings.ReducedAtmosphere ? "Azaltılmış" : "Normal",
            _ => GameSettings.ReducedAtmosphere = !GameSettings.ReducedAtmosphere);
        Cycle(list, refresher, "Renk körü haritası", () => GameSettings.ColorblindMap ? "Açık" : "Kapalı", _ => GameSettings.ColorblindMap = !GameSettings.ColorblindMap);
        Cycle(list, refresher, "Parlamayı azalt", () => GameSettings.ReducedFlashes ? "Açık" : "Kapalı", _ => GameSettings.ReducedFlashes = !GameSettings.ReducedFlashes);

        list = pages[4];
        CommandBindingsPanel.BuildInline(list);

        list = pages[2];
        var ai = AiSettingsPanel.Build(overlay);
        var aiRow = Row(list, "Yapay Zekâ").gameObject;
        UiTheme.Button(aiRow, "Open", new Vector2(0.43f, 0.08f), new Vector2(0.99f, 0.92f), "Ayarla…", UiTheme.ButtonWood,
            () => ai.SetActive(true), UiTheme.SizeBody);

        var close = UiTheme.Button(root, "Close", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), "Kapat", UiTheme.ButtonWood,
            () => { PlayerPrefs.Save(); overlay.SetActive(false); ai.SetActive(false); }, UiTheme.SizeBody);
        var rt = (RectTransform)close.transform;
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(220f, 46f);
        rt.anchoredPosition = new Vector2(110f, 18f);
        var reset = UiTheme.Button(root, "ResetDefaults", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), "Varsayılana dön", UiTheme.ButtonWood,
            () => { GameSettings.ResetDefaults(); refresher.Reload(); }, UiTheme.SizeBody);
        var rr = (RectTransform)reset.transform;
        rr.pivot = new Vector2(0.5f, 0f);
        rr.sizeDelta = new Vector2(240f, 46f);
        rr.anchoredPosition = new Vector2(-130f, 18f);

        showTab(0);
        overlay.SetActive(false);
        return overlay;
    }

    private static int Wrap(int i, int n) => ((i % n) + n) % n;

    // One line under the label saying what the setting does (C8); labels are unique per page.
    private static readonly Dictionary<string, string> Descriptions = new Dictionary<string, string>
    {
        { "Dil / Language", "Arayüz dili." },
        { "Çözünürlük", "Oyun penceresinin çözünürlüğü." },
        { "Pencere modu", "Tam ekran ya da pencere." },
        { "Kalite", "Genel görsel kalite ön ayarı." },
        { "Kenar yumuşatma", "Kenar tırtıklarını azaltır; yüksek değer daha yavaştır." },
        { "Dikey senkron", "Görüntü yırtılmasını önler." },
        { "Kare sınırı", "Saniyedeki en çok kare; düşürmek ısınmayı azaltır." },
        { "Arayüz ölçeği", "Menü ve HUD boyutu." },
        { "Mini harita boyutu", "Alt paneldeki mini haritanın boyutu." },
        { "Kamera hızı", "Klavye ve kenar kaydırma hızı." },
        { "Kenardan kaydırma", "Fare ekran kenarındayken kamerayı kaydırır." },
        { "Üretim şeridi", "M ile açılan hızlı üretim şeridi; hep açık da olabilir." },
        { "Yapay Zekâ", "Yapay zekâ komutanı ve servis durumu." },
        { "Hareketi azalt", "Sayı sıçraması, titreme ve sarsıntı gibi hareketleri kapatır." },
        { "Atmosfer", "Hava ve sis efektlerini azaltır." },
        { "Parlamayı azalt", "Şimşek ve ani parlamaları kapatır." },
        { "Renk körü haritası", "Mini haritada düşman turuncu görünür." },
        { "Keşfedilmiş sis aydınlığı", "Görülmüş ama şu an görünmeyen alanların parlaklığı." },
    };

    private static RectTransform Row(RectTransform list, string label)
    {
        var row = UiTheme.Rect(list.gameObject, label, Vector2.zero, Vector2.one);
        bool described = Descriptions.TryGetValue(label, out string desc);
        row.gameObject.AddComponent<LayoutElement>().minHeight = described ? 76f : 36f;
        UiTheme.Text(row.gameObject, "Label", new Vector2(0f, described ? 0.62f : 0f), new Vector2(0.4f, 1f), Vector2.zero, Vector2.zero, UiTheme.SizeBody,
            UiTheme.Ivory, label);
        if (described)
        {
            var d = UiTheme.Text(row.gameObject, "Desc", Vector2.zero, new Vector2(0.41f, 0.62f), Vector2.zero, Vector2.zero, 12f, UiTheme.Muted, desc);
            d.textWrappingMode = TextWrappingModes.Normal;
            d.enableAutoSizing = false;
        }
        return row;
    }

    private static void Cycle(RectTransform list, Refresher r, string label, Func<string> get, Action<int> step)
    {
        var row = Row(list, label).gameObject;
        var value = UiTheme.Text(row, "Value", new Vector2(0.52f, 0f), new Vector2(0.9f, 1f), Vector2.zero, Vector2.zero,
            UiTheme.SizeBody, UiTheme.GoldText, "", TextAlignmentOptions.Center);
        Action refresh = () => value.text = get();
        UiTheme.Button(row, "Prev", new Vector2(0.43f, 0.08f), new Vector2(0.51f, 0.92f), "<", UiTheme.ButtonWood, () => { step(-1); r.Refresh(); }, UiTheme.SizeBody);
        UiTheme.Button(row, "Next", new Vector2(0.91f, 0.08f), new Vector2(0.99f, 0.92f), ">", UiTheme.ButtonWood, () => { step(1); r.Refresh(); }, UiTheme.SizeBody);
        r.Rows.Add(refresh);
    }

    // Uygula / Geri al for the display draft; both stay disabled until a display row changed.
    private static void ApplyRow(RectTransform list, Refresher r)
    {
        var row = UiTheme.Rect(list.gameObject, "ApplyDisplay", Vector2.zero, Vector2.one);
        row.gameObject.AddComponent<LayoutElement>().minHeight = 48f;
        var note = UiTheme.Text(row.gameObject, "Note", Vector2.zero, new Vector2(0.42f, 1f), Vector2.zero, Vector2.zero, 13f, UiTheme.Muted, "");
        var apply = UiTheme.Button(row.gameObject, "Apply", new Vector2(0.71f, 0.08f), new Vector2(0.99f, 0.92f), "Uygula", UiTheme.Gold,
            () => { r.Draft.Commit(); r.Reload(); }, UiTheme.SizeBody);
        var revert = UiTheme.Button(row.gameObject, "Revert", new Vector2(0.43f, 0.08f), new Vector2(0.70f, 0.92f), "Geri al", UiTheme.ButtonWood,
            r.Reload, UiTheme.SizeBody);
        r.Rows.Add(() =>
        {
            bool dirty = r.Draft.Dirty;
            apply.interactable = revert.interactable = dirty;
            note.text = dirty ? "Görüntü ayarları değişti; Uygula'ya bas." : "";
        });
    }

    private static void Slide(RectTransform list, Refresher r, string label, float min, float max, Func<float> get, Action<float> set,
        Func<float, string> show, bool commitOnRelease)
    {
        var row = Row(list, label).gameObject;
        var value = UiTheme.Text(row, "Value", new Vector2(0.86f, 0f), Vector2.one, Vector2.zero, Vector2.zero, UiTheme.SizeBody,
            UiTheme.GoldText, "", TextAlignmentOptions.Right);

        var s = UiTheme.Bar(row, "Slider", new Vector2(0.43f, 0.3f), new Vector2(0.84f, 0.7f), UiTheme.Arcane, out _);
        s.GetComponent<Image>().raycastTarget = true;
        var area = UiTheme.Rect(s.gameObject, "HandleArea", Vector2.zero, Vector2.one, new Vector2(7f, 0f), new Vector2(-7f, 0f));
        var handle = UiTheme.Rect(area.gameObject, "Handle", new Vector2(0f, -0.2f), new Vector2(0f, 1.2f));
        handle.sizeDelta = new Vector2(14f, 0f);
        var hImg = UiTheme.Sliced(handle.gameObject, "NF_Button", UiTheme.Gold, true);
        s.handleRect = handle;
        s.targetGraphic = hImg;
        s.minValue = min;
        s.maxValue = max;
        s.interactable = true;

        Action refresh = () => { s.SetValueWithoutNotify(get()); value.text = show(s.value); };
        s.onValueChanged.AddListener(x =>
        {
            value.text = show(x);
            if (!commitOnRelease) set(x);
        });
        if (commitOnRelease) s.gameObject.AddComponent<Release>().OnRelease = () => set(s.value);
        r.Rows.Add(refresh);
    }
}
