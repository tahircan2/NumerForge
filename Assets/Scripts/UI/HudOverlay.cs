using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Toast queue under the top ribbon and a right-side explanation card, both on the HUD canvas (R2-04).</summary>
public class HudOverlay : MonoBehaviour
{
    public static HudOverlay Instance { get; private set; }

    private const int MaxToasts = 4;
    private const float ToastSeconds = 4f;

    private readonly List<(GameObject go, float until)> toasts = new List<(GameObject, float)>();
    private RectTransform toastRoot, tip, canvasRect;
    private TMP_Text tipText;

    private const float AlertSeconds = 5f, AlertMergeRadius = 8f, AlertInterval = 0.25f, AlertVoiceGap = 12f;
    private readonly Dictionary<Object, int> lastHealth = new Dictionary<Object, int>();
    private readonly List<(Vector3 pos, float until)> alerts = new List<(Vector3, float)>();
    private readonly List<Object> gone = new List<Object>();
    private readonly List<Image> arrows = new List<Image>();
    private Sprite arrowSprite;
    private float nextAlertPoll, nextAlertVoice;

    public NotificationCenter Notifications { get; private set; }
    /// <param name="at">Where it happened: the toast becomes clickable and Space jumps there.</param>
    public static void Toast(string msg, Vector3? at = null) => Toast(msg, NotificationGroup.General, at);
    public static void Toast(string msg, NotificationGroup group, Vector3? position = null)
    {
        if (Instance == null) return;
        if (position.HasValue && !CanLocate(position.Value)) position = null;
        Instance.AddToast(msg, position);
        Instance.Notifications?.Add(UiText.Translate(msg), group, position);
    }

    // Event positions are snapshots; undiscovered locations never become camera hints.
    public static bool CanLocate(Vector3 position) => SelectionManager.Instance != null
        && float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z)
        && VisibilityService.IsPositionExplored(SelectionManager.Instance.playerTeam, position);

    // Quick access (2026-11-12): idle workers and idle production, one click away under the ribbon.
    private Button idleWorkerChip, idleProducerChip;
    private TMP_Text idleWorkerLabel, idleProducerLabel;
    private int shownIdleWorkers = -1, shownIdleProducers = -1, shownLanguage = -1;
    private float idleWorkerClickAt = -1f;
    private HudRibbonLayout ribbon;

    public static void SetQuickCounts(int idleWorkers, int idleProducers)
    {
        var o = Instance;
        if (o == null || o.idleWorkerChip == null) return;
        if (o.shownLanguage != GameSettings.Language) { o.shownLanguage = GameSettings.Language; o.shownIdleWorkers = o.shownIdleProducers = -1; }
        // The compact (two-row) ribbon is 52 units taller; keep the chips below it like the toasts.
        if (o.ribbon == null) o.ribbon = FindAnyObjectByType<HudRibbonLayout>();
        var row = (RectTransform)o.idleWorkerChip.transform.parent;
        float y = o.ribbon != null && o.ribbon.Compact ? -152f : -100f;
        if (row.anchoredPosition.y != y) row.anchoredPosition = new Vector2(row.anchoredPosition.x, y);
        if (o.stripRow != null && o.stripRow.anchoredPosition.y != y - 40f) o.stripRow.anchoredPosition = new Vector2(o.stripRow.anchoredPosition.x, y - 40f);
        if (o.cardRow != null && o.cardRow.anchoredPosition.y != y - 80f) o.cardRow.anchoredPosition = new Vector2(o.cardRow.anchoredPosition.x, y - 80f);
        if (idleWorkers != o.shownIdleWorkers)
        {
            o.shownIdleWorkers = idleWorkers;
            o.idleWorkerChip.gameObject.SetActive(idleWorkers > 0);
            o.idleWorkerLabel.text = UiText.Format("quick.idle.workers", idleWorkers);
        }
        if (idleProducers != o.shownIdleProducers)
        {
            o.shownIdleProducers = idleProducers;
            o.idleProducerChip.gameObject.SetActive(idleProducers > 0);
            o.idleProducerLabel.text = UiText.Format("quick.idle.producers", idleProducers);
        }
    }

    private void BuildQuickChips(GameObject canvas)
    {
        var row = UiTheme.Rect(canvas, "QuickChips", new Vector2(0f, 1f), new Vector2(0f, 1f));
        UiTheme.At(row, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -100f), new Vector2(460f, 34f));
        var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 8f; h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
        idleWorkerChip = Chip(row.gameObject, "IdleWorkers", () =>
        {
            // second click within 0.35 s selects them all
            bool all = Time.unscaledTime - idleWorkerClickAt < 0.35f;
            idleWorkerClickAt = Time.unscaledTime;
            if (AoEHUDManager.Instance != null) AoEHUDManager.Instance.CycleIdleWorkers(all);
        }, "quick.idle.workers.tip", out idleWorkerLabel);
        idleProducerChip = Chip(row.gameObject, "IdleProducers", () =>
        {
            if (AoEHUDManager.Instance != null) AoEHUDManager.Instance.CycleIdleProducers();
        }, "quick.idle.producers.tip", out idleProducerLabel);
        idleWorkerChip.gameObject.SetActive(false);
        idleProducerChip.gameObject.SetActive(false);
    }

    private RectTransform stripRow;

    public static void ToggleProductionStrip()
    {
        var o = Instance;
        if (o == null || o.stripRow == null) return;
        o.stripRow.gameObject.SetActive(!o.stripRow.gameObject.activeSelf);
        o.stripSig = null;
    }

    private string stripSig;
    private float nextQuickRefresh;
    private const int CardCount = 6;
    private RectTransform cardRow;
    // Not readonly: a script reload in Play Mode restores only writable fields, and a fresh empty array here threw
    // a NullReferenceException every refresh while the rebuilt-looking cards stayed on screen.
    private Button[] cards = new Button[CardCount];
    private TMP_Text[] cardLabels = new TMP_Text[CardCount];
    private Building[] cardBuildings = new Building[CardCount];
    private readonly List<TMP_Text> altLabels = new();

    private int shownMinimapSize = -1;

    // C6: the bottom dock grows with the minimap; the selection card and command grid slide right by the extra width.
    public static readonly int[] MinimapPercents = { 100, 125, 150 };

    private void ApplyMinimapSize()
    {
        int index = GameSettings.MinimapSize;
        if (index == shownMinimapSize || canvasRect == null) return;
        var deck = canvasRect.Find("AoE_BottomDeck") as RectTransform;
        var frame = deck != null ? deck.Find("MiniMap_Frame") as RectTransform : null;
        var card = deck != null ? deck.Find("SelectionCard_Panel") as RectTransform : null;
        var grid = deck != null ? deck.Find("CommandPanel") as RectTransform : null;
        if (frame == null || card == null || grid == null) return;
        shownMinimapSize = index;
        float side = 264f * MinimapPercents[index] / 100f, extra = side - 264f;
        frame.sizeDelta = new Vector2(side, side);
        card.anchoredPosition = new Vector2(292f + extra, card.anchoredPosition.y);
        grid.anchoredPosition = new Vector2(868f + extra, grid.anchoredPosition.y);
        deck.sizeDelta = new Vector2(1400f + extra, Mathf.Max(280f, side + 16f));
    }

    private void UpdateProduction()
    {
        ApplyMinimapSize();
        var sm = SelectionManager.Instance;
        var hud = AoEHUDManager.Instance;
        if (sm == null || hud == null || stripRow == null) return;
        // Alt+Tab: no labels while switching windows or after focus is gone.
        bool alt = Application.isFocused && Keyboard.current != null && Keyboard.current.altKey.isPressed
            && !Keyboard.current.tabKey.isPressed && !SelectionManager.IsTypingInField;
        if (Time.unscaledTime < nextQuickRefresh && !alt) return;
        nextQuickRefresh = Time.unscaledTime + 0.25f;
        string team = sm.playerTeam;

        if (stripRow.gameObject.activeSelf)
        {
            var types = new List<UnitType>(AoEHUDManager.ProducibleTypes(team));
            string sig = string.Join(",", types);
            if (sig != stripSig)
            {
                stripSig = sig;
                for (int i = stripRow.childCount - 1; i >= 0; i--) Destroy(stripRow.GetChild(i).gameObject);
                foreach (var type in types)
                {
                    var t = type;
                    var b = UiTheme.Button(stripRow.gameObject, "Train_" + t, Vector2.zero, Vector2.zero, hud.GetUnitTitle(t), UiTheme.ButtonWood,
                        () => hud.QuickTrain(t, Keyboard.current != null && Keyboard.current.shiftKey.isPressed ? 5 : 1), UiTheme.SizeSmall);
                    b.gameObject.AddComponent<LayoutElement>().preferredWidth = 150f;
                }
            }
        }

        int used = 0, labels = 0;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || b.IsUnderConstruction || !string.Equals(b.teamId, team, System.StringComparison.OrdinalIgnoreCase)) continue;
            string name = UiText.Translate(b.GetType().Name);
            string queue = b.QueueCount > 0 && b.TrainingUnit.HasValue ? $"{hud.GetUnitTitle(b.TrainingUnit.Value)} ×{b.QueueCount}" : null;
            if (queue != null && used < CardCount)
            {
                float left = b.TrainSecondsLeft;
                cardBuildings[used] = b;
                cardLabels[used].text = $"{name}: {queue}" + (left >= 0f ? $" · {Mathf.CeilToInt(left)}s" : "");
                cards[used].gameObject.SetActive(true);
                used++;
            }
            if (alt) ShowAltLabel(labels++, b, $"{name} {100 * b.currentHealth / Mathf.Max(1, b.maxHealth)}%" + (queue != null ? "\n" + queue : ""));
        }
        for (int i = used; i < CardCount; i++) { cardBuildings[i] = null; cards[i].gameObject.SetActive(false); }
        for (int i = labels; i < altLabels.Count; i++) altLabels[i].transform.parent.gameObject.SetActive(false);
    }

    // E11: while Alt is held every own building shows its health and queue where it stands.
    private void ShowAltLabel(int i, Building b, string text)
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 v = cam.WorldToViewportPoint(b.transform.position);
        while (altLabels.Count <= i)
        {
            var plateGo = new GameObject("AltLabel", typeof(RectTransform), typeof(Image));
            plateGo.transform.SetParent(canvasRect, false);
            var img = plateGo.GetComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0.62f); // readable over bright walls
            img.raycastTarget = false;
            var plateRt = (RectTransform)plateGo.transform;
            plateRt.anchorMin = plateRt.anchorMax = Vector2.zero;
            plateRt.sizeDelta = new Vector2(190f, 44f);
            var l = UiTheme.Text(plateGo, "Text", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 15f, UiTheme.Ivory, "", TextAlignmentOptions.Center);
            l.raycastTarget = false;
            altLabels.Add(l);
        }
        var label = altLabels[i];
        var plate = label.transform.parent.gameObject;
        bool on = v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f;
        plate.SetActive(on);
        if (!on) return;
        label.text = text;
        ((RectTransform)plate.transform).anchoredPosition = new Vector2(v.x * canvasRect.rect.width, v.y * canvasRect.rect.height + 40f);
    }

    private void BuildQueueCards(GameObject canvas)
    {
        cardRow = UiTheme.Rect(canvas, "QueueCards", new Vector2(0f, 1f), new Vector2(0f, 1f));
        UiTheme.At(cardRow, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -180f), new Vector2(1500f, 30f));
        var h = cardRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 6f; h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
        for (int i = 0; i < CardCount; i++)
        {
            int k = i;
            cards[i] = Chip(cardRow.gameObject, "QueueCard" + i, () => { if (cardBuildings[k] != null) AoEHUDManager.Instance.FocusBuilding(cardBuildings[k]); },
                "quick.cards.tip", out cardLabels[i]);
            cards[i].GetComponent<LayoutElement>().preferredWidth = 230f;
            var rc = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            rc.callback.AddListener(e =>
            {
                if (((PointerEventData)e).button == PointerEventData.InputButton.Right && cardBuildings[k] != null) AoEHUDManager.Instance.CancelLastQueued(cardBuildings[k]);
            });
            cards[i].GetComponent<EventTrigger>().triggers.Add(rc);
            cards[i].gameObject.SetActive(false);
        }
    }

    private void BuildProductionStrip(GameObject canvas)
    {
        stripRow = UiTheme.Rect(canvas, "ProductionStrip", new Vector2(0f, 1f), new Vector2(0f, 1f));
        UiTheme.At(stripRow, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -140f), new Vector2(900f, 34f));
        var h = stripRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 8f; h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
        stripRow.gameObject.SetActive(GameSettings.StripAlways);
    }

    private static Button Chip(GameObject row, string name, UnityEngine.Events.UnityAction onClick, string tipKey, out TMP_Text label)
    {
        var b = UiTheme.Button(row, name, Vector2.zero, Vector2.zero, "", UiTheme.ButtonWood, onClick, UiTheme.SizeSmall);
        b.gameObject.AddComponent<LayoutElement>().preferredWidth = 210f;
        label = b.GetComponentInChildren<TMP_Text>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => ShowTip(UiText.Format(tipKey)));
        var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_ => HideTip());
        var trigger = b.gameObject.AddComponent<EventTrigger>();
        trigger.triggers.Add(enter); trigger.triggers.Add(exit);
        return b;
    }

    // Explanations sit in a fixed card on the right, between the proof panel and the command deck (owner 2026-10-08),
    // as tall as the text so a red requirement line never spills out of it.
    private const float TipWidth = 400f, TipPad = 10f;

    public static void ShowTip(string text)
    {
        if (Instance == null || Instance.tip == null) return;
        var t = Instance.tipText;
        t.text = text;
        float h = t.GetPreferredValues(text, TipWidth - 2f * TipPad - 4f, 0f).y;
        Instance.tip.sizeDelta = new Vector2(TipWidth, Mathf.Max(48f, h + 2f * TipPad));
        Instance.tip.gameObject.SetActive(true);
        Instance.tip.SetAsLastSibling();
    }

    public static void HideTip() { if (Instance != null && Instance.tip != null) Instance.tip.gameObject.SetActive(false); }

    public void Initialize(GameObject canvas)
    {
        Instance = this;
        canvasRect = (RectTransform)canvas.transform;

        var v = UiTheme.Rect(canvas, "Toasts", new Vector2(0.33f, 0.72f), new Vector2(0.67f, 0.92f))
            .gameObject.AddComponent<VerticalLayoutGroup>();
        toastRoot = (RectTransform)v.transform;
        UiTheme.At(toastRoot, new Vector2(.45f, 1), new Vector2(.5f, 1), new Vector2(0, -68f - 52), new Vector2(600, 220));
        v.spacing = 6f;
        v.childAlignment = TextAnchor.UpperCenter;
        v.childControlHeight = true;
        v.childForceExpandHeight = false;
        v.childControlWidth = true;

        var panel = UiTheme.Panel(canvas, "Tooltip", new Vector2(1f, 0.36f), new Vector2(1f, 0.36f), UiTheme.WoodDark, card: true, raycast: false);
        tip = (RectTransform)panel.transform;
        tip.pivot = new Vector2(1f, 0f);
        tip.anchoredPosition = new Vector2(-20f, 0f);
        tip.sizeDelta = new Vector2(TipWidth, 76f);
        tipText = UiTheme.Text(panel.gameObject, "Text", Vector2.zero, Vector2.one, new Vector2(TipPad, TipPad), new Vector2(-TipPad, -TipPad),
            UiTheme.SizeBody, UiTheme.Ivory, "", TextAlignmentOptions.TopLeft);
        tipText.enableAutoSizing = false;
        tipText.overflowMode = TextOverflowModes.Overflow;
        tip.gameObject.SetActive(false);

        BuildQuickChips(canvas);
        BuildProductionStrip(canvas);
        BuildQueueCards(canvas);

        // Active match hypotheses, small and quiet under the resource ribbon.
        hypothesisLabel = UiTheme.Text(canvas, "HypothesisBadge", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -134f), new Vector2(620f, -106f),
            15f, UiTheme.GoldText, "", TextAlignmentOptions.Left);
        hypothesisLabel.raycastTarget = false;
        Notifications = canvas.AddComponent<NotificationCenter>();
        Notifications.Initialize(canvas);
    }

    private TextMeshProUGUI hypothesisLabel;
    private string shownBadge = "";

    private void OnDestroy() { if (Instance == this) Instance = null; }

    private void AddToast(string msg, Vector3? at = null)
    {
        if (toasts.Count >= MaxToasts) { Destroy(toasts[0].go); toasts.RemoveAt(0); }
        var plate = UiTheme.Panel(toastRoot.gameObject, "Toast", Vector2.zero, Vector2.one, UiTheme.WoodDark, card: true, raycast: at.HasValue);
        if (at.HasValue)
        {
            Vector3 pos = at.Value;
            lastEventPos = pos;
            MiniMapController.Current?.Ping(pos, UiTheme.GoldGlow);
            msg = UiText.Translate(msg);
            plate.gameObject.AddComponent<NfButton>().onClick.AddListener(() =>
            {
                if (CanLocate(pos)) RTSCameraController.Instance?.FocusOnPosition(pos, true);
            });
        }
        plate.gameObject.AddComponent<LayoutElement>().minHeight = 44f;
        plate.gameObject.AddComponent<NotificationTween>();
        UiTheme.Text(plate.gameObject, "Text", Vector2.zero, Vector2.one, new Vector2(12, 4), new Vector2(-12, -4), UiTheme.SizeBody,
            UiTheme.GoldText, msg, TextAlignmentOptions.Center);
        toasts.Add((plate.gameObject, Time.unscaledTime + ToastSeconds));
    }

    // F2 (rebindable) jumps the camera to the most recent attack, even after its arrow has faded.
    private Vector3? lastAlertPos;
    // Space jumps to the latest located event: an attack or a located toast (building finished).
    private Vector3? lastEventPos;

    private void Update()
    {
        PollAttackAlerts();
        UpdateProduction();
        if (hypothesisLabel != null)
        {
            string badge = MatchModifiers.Active ? UiText.Format("hud.hypotheses", MatchModifiers.Badge()) : "";
            if (badge != shownBadge) { shownBadge = badge; hypothesisLabel.text = badge; }
        }
        if (lastAlertPos.HasValue && CanLocate(lastAlertPos.Value) && Keyboard.current != null && Keyboard.current[GameSettings.AlertKey].wasPressedThisFrame
            && !Keyboard.current.shiftKey.isPressed && !Keyboard.current.ctrlKey.isPressed && !Keyboard.current.altKey.isPressed
            && !EscMenuUI.IsOpen && !SelectionManager.IsTypingInField && RTSCameraController.Instance != null)
            RTSCameraController.Instance.FocusOnPosition(lastAlertPos.Value, true);
        if (lastEventPos.HasValue && CanLocate(lastEventPos.Value) && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame
            && !Keyboard.current.shiftKey.isPressed && !Keyboard.current.ctrlKey.isPressed && !Keyboard.current.altKey.isPressed
            && !GameSettings.IsCommandKey(Key.Space) && !EscMenuUI.IsOpen && !SelectionManager.IsTypingInField
            && !(AiCommanderPanel.Instance != null && AiCommanderPanel.Instance.IsOpen) && RTSCameraController.Instance != null)
            RTSCameraController.Instance.FocusOnPosition(lastEventPos.Value, true);
        while (toasts.Count > 0 && Time.unscaledTime >= toasts[0].until) { toasts[0].go.GetComponent<NotificationTween>().Dismiss(); toasts.RemoveAt(0); }

        DrawAlertArrows();

    }

    // Own units/buildings losing HP off-screen point an arrow at the screen edge. Read from synced HP, so host and client agree.
    private void PollAttackAlerts()
    {
        if (Time.unscaledTime < nextAlertPoll) return;
        nextAlertPoll = Time.unscaledTime + AlertInterval;
        string team = SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : null;
        if (string.IsNullOrEmpty(team)) return;

        foreach (var u in FogOfWarManager.RegisteredUnits)
            if (u != null && !u.IsDead && u.teamId == team) NoteHealth(u, u.currentHealth, u.transform.position);
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && !b.IsDestroyed && b.teamId == team) NoteHealth(b, b.currentHealth, b.transform.position);

        gone.Clear();
        foreach (var k in lastHealth.Keys) if (k == null) gone.Add(k);
        foreach (var k in gone) lastHealth.Remove(k);
        alerts.RemoveAll(a => Time.unscaledTime >= a.until);
    }

    private void NoteHealth(Object o, int hp, Vector3 pos)
    {
        if (lastHealth.TryGetValue(o, out int prev) && hp < prev)
        {
            float until = Time.unscaledTime + AlertSeconds;
            lastAlertPos = pos;
            lastEventPos = pos;
            int i = alerts.FindIndex(a => (a.pos - pos).sqrMagnitude < AlertMergeRadius * AlertMergeRadius);
            if (i >= 0) alerts[i] = (pos, until);
            else
            {
                alerts.Add((pos, until));
                MiniMapController.Current?.Ping(pos, new Color(1f, 0.2f, 0.2f, 0.9f));
                if (Time.unscaledTime >= nextAlertVoice) { nextAlertVoice = Time.unscaledTime + AlertVoiceGap; AudioService.PlayVoice("Alert", "UnderAttack"); }
            }
        }
        lastHealth[o] = hp;
    }

    private void DrawAlertArrows()
    {
        var cam = Camera.main;
        int used = 0;
        if (cam != null)
        {
            var size = canvasRect.rect.size;
            var c = size * 0.5f;
            foreach (var a in alerts)
            {
                Vector3 v = cam.WorldToViewportPoint(a.pos);
                bool onScreen = v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f;
                if (onScreen) continue;
                // Behind the camera the projection mirrors; flip so the arrow still points the right way.
                Vector2 d = new Vector2(v.x - 0.5f, v.y - 0.5f) * (v.z < 0f ? -1f : 1f);
                if (d.sqrMagnitude < 1e-6f) d = Vector2.up;
                float k = Mathf.Min(0.46f / Mathf.Max(Mathf.Abs(d.x), 1e-4f), 0.28f / Mathf.Max(Mathf.Abs(d.y), 1e-4f));
                var img = GetArrow(used++);
                var rt = img.rectTransform;
                // Edge ring sits in the free play area: above the bottom deck, below the ribbon.
                rt.anchoredPosition = new Vector2(c.x + d.x * k * size.x, size.y * 0.6f + d.y * k * size.y);
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            }
        }
        for (int i = 0; i < arrows.Count; i++) arrows[i].gameObject.SetActive(i < used);
    }

    private Image GetArrow(int i)
    {
        if (i < arrows.Count) { arrows[i].gameObject.SetActive(true); return arrows[i]; }
        if (arrowSprite == null)
        {
            const int n = 32;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    t.SetPixel(x, y, Mathf.Abs(x - n * 0.5f + 0.5f) <= (n - y) * 0.5f ? Color.white : Color.clear);
            t.Apply(false, true);
            arrowSprite = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }
        var go = new GameObject("AttackArrow", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(canvasRect, false);
        var img = go.GetComponent<Image>();
        img.sprite = arrowSprite;
        img.color = new Color(0.9f, 0.25f, 0.2f, 0.95f);
        img.raycastTarget = false;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.sizeDelta = new Vector2(34f, 34f);
        arrows.Add(img);
        return img;
    }
}
