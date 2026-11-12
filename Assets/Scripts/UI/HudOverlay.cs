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
    private int shownIdleWorkers = -1, shownIdleProducers = -1;
    private float idleWorkerClickAt = -1f;

    public static void SetQuickCounts(int idleWorkers, int idleProducers)
    {
        var o = Instance;
        if (o == null || o.idleWorkerChip == null) return;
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
        if (o == null || o.stripRow == null || AoEHUDManager.Instance == null) return;
        bool open = !o.stripRow.gameObject.activeSelf;
        o.stripRow.gameObject.SetActive(open);
        if (!open) return;
        for (int i = o.stripRow.childCount - 1; i >= 0; i--) Destroy(o.stripRow.GetChild(i).gameObject);
        var hud = AoEHUDManager.Instance;
        foreach (var type in AoEHUDManager.ProducibleTypes(hud.LocalTeam))
        {
            var t = type;
            var b = UiTheme.Button(o.stripRow.gameObject, "Train_" + t, Vector2.zero, Vector2.zero, hud.GetUnitTitle(t), UiTheme.ButtonWood,
                () => hud.QuickTrain(t, Keyboard.current != null && Keyboard.current.shiftKey.isPressed ? 5 : 1), UiTheme.SizeSmall);
            b.gameObject.AddComponent<LayoutElement>().preferredWidth = 150f;
        }
    }

    private void BuildProductionStrip(GameObject canvas)
    {
        stripRow = UiTheme.Rect(canvas, "ProductionStrip", new Vector2(0f, 1f), new Vector2(0f, 1f));
        UiTheme.At(stripRow, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -140f), new Vector2(900f, 34f));
        var h = stripRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 8f; h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = false; h.childForceExpandHeight = true;
        stripRow.gameObject.SetActive(false);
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
            msg = UiText.Translate(msg);
            plate.gameObject.AddComponent<Button>().onClick.AddListener(() =>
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

    // F2 jumps the camera to the most recent attack, even after its arrow has faded.
    private Vector3? lastAlertPos;
    // Space jumps to the latest located event: an attack or a located toast (building finished).
    private Vector3? lastEventPos;

    private void Update()
    {
        PollAttackAlerts();
        if (hypothesisLabel != null)
        {
            string badge = MatchModifiers.Active ? UiText.Format("hud.hypotheses", MatchModifiers.Badge()) : "";
            if (badge != shownBadge) { shownBadge = badge; hypothesisLabel.text = badge; }
        }
        if (lastAlertPos.HasValue && CanLocate(lastAlertPos.Value) && Keyboard.current != null && Keyboard.current.f2Key.wasPressedThisFrame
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
