using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Toast queue under the top ribbon and a cursor-following tooltip, both on the HUD canvas (R2-04).</summary>
public class HudOverlay : MonoBehaviour
{
    public static HudOverlay Instance { get; private set; }

    private const int MaxToasts = 4;
    private const float ToastSeconds = 4f;

    private readonly List<(GameObject go, float until)> toasts = new List<(GameObject, float)>();
    private RectTransform toastRoot, tip, canvasRect;
    private TMP_Text tipText;

    public static void Toast(string msg) { if (Instance != null) Instance.AddToast(msg); }

    public static void ShowTip(string text)
    {
        if (Instance == null || Instance.tip == null) return;
        Instance.tipText.text = text;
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
        v.spacing = 6f;
        v.childAlignment = TextAnchor.UpperCenter;
        v.childControlHeight = true;
        v.childForceExpandHeight = false;
        v.childControlWidth = true;

        var panel = UiTheme.Panel(canvas, "Tooltip", Vector2.zero, Vector2.zero, UiTheme.WoodDark, card: true, raycast: false);
        tip = (RectTransform)panel.transform;
        tip.pivot = new Vector2(0f, 0f);
        tip.sizeDelta = new Vector2(340f, 76f);
        tipText = UiTheme.Text(panel.gameObject, "Text", Vector2.zero, Vector2.one, new Vector2(10, 6), new Vector2(-10, -6),
            UiTheme.SizeBody, UiTheme.Ivory, "", TextAlignmentOptions.MidlineLeft);
        tipText.overflowMode = TextOverflowModes.Overflow;
        tip.gameObject.SetActive(false);
    }

    private void OnDestroy() { if (Instance == this) Instance = null; }

    private void AddToast(string msg)
    {
        if (toasts.Count >= MaxToasts) { Destroy(toasts[0].go); toasts.RemoveAt(0); }
        var plate = UiTheme.Panel(toastRoot.gameObject, "Toast", Vector2.zero, Vector2.one, UiTheme.WoodDark, card: true, raycast: false);
        plate.gameObject.AddComponent<LayoutElement>().minHeight = 44f;
        UiTheme.Text(plate.gameObject, "Text", Vector2.zero, Vector2.one, new Vector2(12, 4), new Vector2(-12, -4), UiTheme.SizeBody,
            UiTheme.GoldText, msg, TextAlignmentOptions.Center);
        toasts.Add((plate.gameObject, Time.unscaledTime + ToastSeconds));
    }

    private void Update()
    {
        while (toasts.Count > 0 && Time.unscaledTime >= toasts[0].until) { Destroy(toasts[0].go); toasts.RemoveAt(0); }

        if (tip == null || !tip.gameObject.activeSelf) return;
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse == null) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, mouse.position.ReadValue(), null, out var p);
        // Anchors are the canvas bottom-left (0,0), so local point from the canvas centre needs the half-size offset.
        var size = canvasRect.rect.size;
        var pos = p + size * 0.5f + new Vector2(14f, 14f);
        pos.x = Mathf.Min(pos.x, size.x - tip.sizeDelta.x);
        pos.y = Mathf.Min(pos.y, size.y - tip.sizeDelta.y);
        tip.anchoredPosition = pos;
    }
}
