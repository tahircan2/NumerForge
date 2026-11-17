using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// In-match ESC menu (plan 8.1). Pauses only in solo; world input checks <see cref="IsOpen"/>.
/// Runs before input scripts so ESC during placement/targeting still only cancels those.
/// </summary>
[DefaultExecutionOrder(-50)]
public class EscMenuUI : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    private GameObject panel, settings, confirm, help;
    private TMPro.TMP_Text helpText;
    private TMPro.TMP_Text confirmText;
    private UnityEngine.Events.UnityAction confirmed;
    private Button surrenderBtn, yesBtn, noBtn;
    private readonly System.Collections.Generic.List<Button> menuButtons = new System.Collections.Generic.List<Button>();
    private int focus;
    private GameObject askedFrom;
    private bool leaving;

    private static string LocalTeam =>
        SelectionManager.Instance != null ? SelectionManager.Instance.playerTeam : "Player1";

    private static bool IsSolo
    {
        get
        {
            var net = RTSNetworkManager.Instance;
            return net == null || (net.IsHostAuthority && !net.isClientConnected);
        }
    }

    private static bool MatchLive =>
        GameVictoryManager.Instance == null || !GameVictoryManager.Instance.IsGameEnded;

    private void Awake() => BuildUI();

    private void OnDestroy()
    {
        if (IsOpen) Time.timeScale = 1f;
        IsOpen = false;
    }

    private void Update()
    {
        if (CommandBindingsPanel.IsModalOpen || CommandBindingsPanel.IsCapturing) return;
        var net = RTSNetworkManager.Instance;
        if (net != null && net.lobbyState != NetworkLobbyState.InGame)
        {
            if (IsOpen) SetOpen(false);
            return;
        }
        // Input System's Submit is Enter only; the pause menu also presses the focused button on Space (C10).
        if (IsOpen && !leaving && Keyboard.current?.spaceKey.wasPressedThisFrame == true
            && UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject?.GetComponent<Button>() is Button pressed
            && pressed.IsInteractable())
            pressed.onClick.Invoke();
        if (leaving || !(Keyboard.current?.escapeKey.wasPressedThisFrame == true || Input.GetKeyDown(KeyCode.Escape))) return;
        if (confirm.activeSelf) { CloseConfirm(true); return; }
        if (help.activeSelf) { help.SetActive(false); return; }
        if (settings.activeSelf) { settings.SetActive(false); return; }
        if (!IsOpen && NotificationCenter.IsOpen)
        {
            HudOverlay.Instance?.Notifications?.Close();
            return;
        }
        if (!IsOpen && AiCommanderPanel.Instance != null && AiCommanderPanel.Instance.IsOpen)
        {
            AiCommanderPanel.Instance.HidePanel();
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
            return;
        }
        bool placing = BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing;
        if (!IsOpen && (placing || AoEHUDManager.OperationTargeting || SelectionManager.AttackMoveArmed)) return;
        SetOpen(!IsOpen);
    }

    private void SetOpen(bool open)
    {
        IsOpen = open;
        panel.SetActive(open);
        if (!open) { settings.SetActive(false); help.SetActive(false); if (confirm.activeSelf) CloseConfirm(false); }
        surrenderBtn.interactable = MatchLive;
        if (IsSolo) Time.timeScale = open ? 0f : 1f;
        if (open) FocusMenu(0);
    }

    private void Surrender()
    {
        if (MatchLive) NetworkedActionRequest.Instance?.RequestSurrender(LocalTeam);
        SetOpen(false);
    }

    private void Leave(bool quit)
    {
        if (leaving) return;
        leaving = true;
        StartCoroutine(LeaveRoutine(quit));
    }

    private IEnumerator LeaveRoutine(bool quit)
    {
        bool forfeit = !IsSolo && MatchLive;
        SetOpen(false);
        if (forfeit)
        {
            NetworkedActionRequest.Instance?.RequestSurrender(LocalTeam);
            // ponytail: no leave ack; 1 s covers the POST and a 10 Hz snapshot poll. F7 adds an explicit leave message.
            yield return new WaitForSecondsRealtime(1f);
        }

        if (quit)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
            yield break;
        }

        yield return RTSNetworkManager.ReloadLobbyScene();
    }

    private void BuildUI()
    {
        var canvasObj = new GameObject("EscMenuCanvas");
        canvasObj.transform.SetParent(transform, false);
        var canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9000;
        var scaler = canvasObj.AddComponent<CanvasScaler>();
        UiTheme.ConfigureScaler(scaler);
        canvasObj.AddComponent<GraphicRaycaster>();

        // Full-screen overlay also swallows world clicks for code that checks IsPointerOverGameObject.
        panel = UiTheme.ModalBackdrop(canvasObj, "EscMenuPanel", 0.55f);
        panel.AddComponent<PanelTween>();

        var box = UiTheme.Panel(panel, "Box", new Vector2(0.38f, 0.22f), new Vector2(0.62f, 0.78f)).gameObject;
        UiTheme.Text(box, "Title", new Vector2(0f, 0.86f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -14f), 30f,
            UiTheme.GoldText, "DURAKLATILDI", TextAlignmentOptions.Center, true);
        var col = UiTheme.Rect(box, "Buttons", Vector2.zero, new Vector2(1f, 0.86f), new Vector2(28f, 24f), new Vector2(-28f, 0f));
        var layout = col.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 12;
        layout.childForceExpandHeight = true;
        layout.childControlHeight = true;
        layout.childControlWidth = true;

        AddButton(col.gameObject, "Devam Et", UiTheme.ButtonWood, () => SetOpen(false));
        AddButton(col.gameObject, "Ayarlar", UiTheme.ButtonWood, () => settings.SetActive(true));
        AddButton(col.gameObject, "Kontroller", UiTheme.ButtonWood, () => { helpText.text = UiText.Format("help.controls", GameSettings.AlertKey, GameSettings.ArmyKey); help.SetActive(true); });
        surrenderBtn = AddButton(col.gameObject, "Teslim Ol", UiTheme.Reject, () => Ask("Teslim olmak istiyor musun?", Surrender));
        AddButton(col.gameObject, "Lobiye Dön", UiTheme.Reject, () => Ask("Lobiye dönülsün mü?", () => Leave(false)));
        AddButton(col.gameObject, "Oyundan Çık", UiTheme.Reject, () => Ask("Oyundan çıkılsın mı?", () => Leave(true)));

        settings = SettingsPanel.Build(panel);
        BuildConfirm();
        BuildHelp();
        panel.SetActive(false);
    }

    private void Ask(string message, UnityEngine.Events.UnityAction onYes)
    {
        confirmText.text = message;
        confirmed = onYes;
        askedFrom = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        SetMenuInteractable(false); // arrow keys stay inside the dialog
        confirm.SetActive(true);
        Select(noBtn); // the safe answer is the default
    }

    // Every control in one card, so a new player never has to guess a key.
    private void BuildHelp()
    {
        var dim = UiTheme.Rect(panel, "Help", Vector2.zero, Vector2.one);
        help = dim.gameObject;
        help.AddComponent<PanelTween>();
        help.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.82f);
        var box = UiTheme.Panel(help, "Box", new Vector2(0.27f, 0.12f), new Vector2(0.73f, 0.88f)).gameObject;
        UiTheme.Text(box, "Title", new Vector2(0f, 0.88f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -12f), 28f,
            UiTheme.GoldText, "Kontroller", TextAlignmentOptions.Center, true);
        helpText = UiTheme.Text(box, "Body", new Vector2(0f, 0.14f), new Vector2(1f, 0.88f), new Vector2(34f, 0f), new Vector2(-34f, 0f),
            UiTheme.SizeBody, UiTheme.Ivory, "", TextAlignmentOptions.TopLeft);
        helpText.textWrappingMode = TextWrappingModes.Normal;
        helpText.lineSpacing = 12f;
        UiTheme.Button(box, "CloseBtn", new Vector2(0.34f, 0.03f), new Vector2(0.66f, 0.12f), "Kapat", UiTheme.ButtonWood,
            () => help.SetActive(false), UiTheme.SizeHud);
        help.SetActive(false);
    }

    private void BuildConfirm()
    {
        var dim = UiTheme.Rect(panel, "Confirm", Vector2.zero, Vector2.one);
        confirm = dim.gameObject;
        confirm.AddComponent<PanelTween>();
        confirm.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.5f);
        var box = UiTheme.Panel(confirm, "Box", new Vector2(0.36f, 0.40f), new Vector2(0.64f, 0.60f)).gameObject;
        confirmText = UiTheme.Text(box, "Message", new Vector2(0f, 0.45f), Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, -16f),
            UiTheme.SizeHud, UiTheme.Ivory, "", TextAlignmentOptions.Center);
        yesBtn = UiTheme.Button(box, "YesBtn", new Vector2(0.08f, 0.12f), new Vector2(0.47f, 0.42f), "Evet", UiTheme.Reject,
            () => { CloseConfirm(false); confirmed?.Invoke(); }, UiTheme.SizeHud);
        noBtn = UiTheme.Button(box, "NoBtn", new Vector2(0.53f, 0.12f), new Vector2(0.92f, 0.42f), "Hayır", UiTheme.ButtonWood,
            () => CloseConfirm(true), UiTheme.SizeHud);
        ((NfButton)yesBtn).litWhenSelected = ((NfButton)noBtn).litWhenSelected = true;
        confirm.SetActive(false);
    }

    private Button AddButton(GameObject parent, string label, Color color, UnityEngine.Events.UnityAction onClick)
    {
        var b = UiTheme.Button(parent, label + "Btn", Vector2.zero, Vector2.one, label, color, onClick, 24f);
        b.gameObject.AddComponent<LayoutElement>().minHeight = 50f;
        ((NfButton)b).litWhenSelected = true;
        menuButtons.Add(b);
        return b;
    }

    private void SetMenuInteractable(bool on)
    {
        foreach (var b in menuButtons) b.interactable = on && (b != surrenderBtn || MatchLive);
    }

    private void CloseConfirm(bool refocus)
    {
        confirm.SetActive(false);
        SetMenuInteractable(true);
        if (refocus) UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(askedFrom);
    }

    private static void Select(Button b) => UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(b != null ? b.gameObject : null);

    private void FocusMenu(int index)
    {
        focus = index;
        Select(menuButtons[focus]);
    }
}
