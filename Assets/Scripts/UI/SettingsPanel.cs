using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Settings screen (R2-03) over <see cref="GameSettings"/>; the lobby and the ESC menu each host one.</summary>
public static class SettingsPanel
{
    private sealed class Refresher : MonoBehaviour
    {
        public readonly List<Action> Rows = new List<Action>();
        private void OnEnable() { GameSettings.Changed += Refresh; Refresh(); }
        private void OnDisable() => GameSettings.Changed -= Refresh;
        private void Refresh() { foreach (var r in Rows) r(); }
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

        var viewport = UiTheme.Rect(root, "RowsViewport", new Vector2(0f,.12f),new Vector2(1f,.93f),new Vector2(32,0),new Vector2(-32,0));
        viewport.gameObject.AddComponent<RectMask2D>();
        var list = UiTheme.Rect(viewport.gameObject,"Rows",new Vector2(0,1),Vector2.one);
        list.pivot = new Vector2(.5f,1);
        var scroll = root.AddComponent<ScrollRect>();
        scroll.viewport=viewport; scroll.content=list; scroll.horizontal=false; scroll.movementType=ScrollRect.MovementType.Clamped;
        var track=UiTheme.Rect(root,"SettingsScroll",new Vector2(1,.12f),new Vector2(1,.93f),new Vector2(-20,0),new Vector2(-12,0));
        var bar=track.gameObject.AddComponent<Scrollbar>();
        var thumb=UiTheme.Rect(track.gameObject,"Thumb",Vector2.zero,Vector2.one);
        bar.targetGraphic=UiTheme.Sliced(thumb.gameObject,"NF_Pill",UiTheme.Gold,true); bar.handleRect=thumb; bar.direction=Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar=bar; scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
        var vl = list.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 4;
        vl.childControlWidth = vl.childControlHeight = true;
        vl.childForceExpandHeight = false;
        list.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;

        var resolutions = GameSettings.Resolutions();
        Cycle(list, refresher, "Dil / Language",()=>GameSettings.Language==0?"Türkçe":"English",
            d=>GameSettings.Language=Wrap(GameSettings.Language+d,2));
        Cycle(list, refresher, "Çözünürlük", () =>
        {
            var r = GameSettings.Resolution;
            return r.x + " × " + r.y;
        }, d =>
        {
            int i = Mathf.Max(0, resolutions.IndexOf(GameSettings.Resolution));
            GameSettings.Resolution = resolutions[Wrap(i + d, resolutions.Count)];
        });
        Cycle(list, refresher, "Pencere modu", () => GameSettings.ModeNames[GameSettings.WindowMode],
            d => GameSettings.WindowMode = Wrap(GameSettings.WindowMode + d, GameSettings.ModeNames.Length));
        Cycle(list, refresher, "Kalite", () => QualitySettings.names[GameSettings.Quality],
            d => GameSettings.Quality = Wrap(GameSettings.Quality + d, QualitySettings.names.Length));
        Cycle(list, refresher, "Kenar yumuşatma", () => GameSettings.AaNames[GameSettings.Aa],
            d => GameSettings.Aa = Wrap(GameSettings.Aa + d, GameSettings.AaNames.Length));
        Cycle(list, refresher, "Dikey senkron", () => GameSettings.VSync ? "Açık" : "Kapalı", _ => GameSettings.VSync = !GameSettings.VSync);
        Cycle(list, refresher, "Kare sınırı", () => GameSettings.FrameCap == 0 ? "Sınırsız" : GameSettings.FrameCap + " FPS",
            d => GameSettings.FrameCap = GameSettings.FrameCaps[Wrap(Array.IndexOf(GameSettings.FrameCaps, GameSettings.FrameCap) + d,
                GameSettings.FrameCaps.Length)]);
        Slide(list, refresher, "Arayüz ölçeği", 0.8f, 1.25f, () => GameSettings.UiScale, v => GameSettings.UiScale = v,
            v => Mathf.RoundToInt(v * 100f) + "%", true);

        string[] names = { "Ana ses", "Müzik", "Efekt sesi", "Ortam sesi", "Arayüz sesi" };
        for (int i = 0; i < GameSettings.Channels.Length; i++)
        {
            string ch = GameSettings.Channels[i];
            Slide(list, refresher, names[i], 0f, 1f, () => GameSettings.Volume(ch), v => GameSettings.SetVolume(ch, v),
                v => Mathf.RoundToInt(v * 100f) + "%", false);
        }

        Slide(list, refresher, "Yürüyüş sesi", 0f, 1f, () => GameSettings.StepVolume, v => GameSettings.StepVolume = v,
            v => Mathf.RoundToInt(v * 100f) + "%", false);
        Slide(list, refresher, "Kamera hızı", 0.5f, 2f, () => GameSettings.CameraSpeed, v => GameSettings.CameraSpeed = v,
            v => v.ToString("0.0") + "×", false);
        Cycle(list, refresher, "Kenardan kaydırma", () => GameSettings.EdgeScroll ? "Açık" : "Kapalı", _ => GameSettings.EdgeScroll = !GameSettings.EdgeScroll);
        Cycle(list, refresher, "Mini harita boyutu", () => HudOverlay.MinimapPercents[GameSettings.MinimapSize] + "%",
            d => GameSettings.MinimapSize = (GameSettings.MinimapSize + d + HudOverlay.MinimapPercents.Length) % HudOverlay.MinimapPercents.Length);
        Cycle(list, refresher, "Üretim şeridi", () => GameSettings.StripAlways ? "Her zaman açık" : "Tuşla (M)", _ => GameSettings.StripAlways = !GameSettings.StripAlways);
        Cycle(list, refresher, "Hareketi azalt", () => GameSettings.ReducedMotion ? "Açık" : "Kapalı", _ => GameSettings.ReducedMotion = !GameSettings.ReducedMotion);
        Slide(list, refresher, "Keşfedilmiş sis aydınlığı", GameSettings.FogExploredMin, GameSettings.FogExploredMax,
            () => GameSettings.FogExplored, v => GameSettings.FogExplored = v, v => Mathf.RoundToInt(v * 100f) + "%", false);
        Cycle(list, refresher, "Atmosfer", () => GameSettings.ReducedAtmosphere ? "Azaltılmış" : "Normal",
            _ => GameSettings.ReducedAtmosphere = !GameSettings.ReducedAtmosphere);
        Cycle(list, refresher, "Parlamayı azalt", () => GameSettings.ReducedFlashes ? "Açık" : "Kapalı", _ => GameSettings.ReducedFlashes = !GameSettings.ReducedFlashes);

        var bindings = CommandBindingsPanel.Build(overlay);
        var keyRow = Row(list, "Komut tuşları").gameObject;
        UiTheme.Button(keyRow, "OpenKeys", new Vector2(.43f,.08f),new Vector2(.99f,.92f),"Düzenle…",UiTheme.ButtonWood,()=>bindings.SetActive(true),UiTheme.SizeBody);

        var ai = AiSettingsPanel.Build(overlay);
        var aiRow = Row(list, "Yapay Zekâ").gameObject;
        UiTheme.Button(aiRow, "Open", new Vector2(0.43f, 0.08f), new Vector2(0.99f, 0.92f), "Ayarla…", UiTheme.ButtonWood,
            () => ai.SetActive(true), UiTheme.SizeBody);

        var close = UiTheme.Button(root, "Close", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), "Kapat", UiTheme.ButtonWood,
            () => { PlayerPrefs.Save(); overlay.SetActive(false); ai.SetActive(false); bindings.SetActive(false); }, UiTheme.SizeBody);
        var rt = (RectTransform)close.transform;
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(220f, 46f);
        rt.anchoredPosition = new Vector2(0f, 18f);

        overlay.SetActive(false);
        return overlay;
    }

    private static int Wrap(int i, int n) => ((i % n) + n) % n;

    private static RectTransform Row(RectTransform list, string label)
    {
        var row = UiTheme.Rect(list.gameObject, label, Vector2.zero, Vector2.one);
        row.gameObject.AddComponent<LayoutElement>().minHeight = 36f;
        UiTheme.Text(row.gameObject, "Label", Vector2.zero, new Vector2(0.4f, 1f), Vector2.zero, Vector2.zero, UiTheme.SizeBody,
            UiTheme.Ivory, label);
        return row;
    }

    private static void Cycle(RectTransform list, Refresher r, string label, Func<string> get, Action<int> step)
    {
        var row = Row(list, label).gameObject;
        var value = UiTheme.Text(row, "Value", new Vector2(0.52f, 0f), new Vector2(0.9f, 1f), Vector2.zero, Vector2.zero,
            UiTheme.SizeBody, UiTheme.GoldText, "", TextAlignmentOptions.Center);
        Action refresh = () => value.text = get();
        UiTheme.Button(row, "Prev", new Vector2(0.43f, 0.08f), new Vector2(0.51f, 0.92f), "<", UiTheme.ButtonWood, () => { step(-1); refresh(); }, UiTheme.SizeBody);
        UiTheme.Button(row, "Next", new Vector2(0.91f, 0.08f), new Vector2(0.99f, 0.92f), ">", UiTheme.ButtonWood, () => { step(1); refresh(); }, UiTheme.SizeBody);
        r.Rows.Add(refresh);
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
