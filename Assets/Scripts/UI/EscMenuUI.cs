using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// In-match ESC menu (plan 8.1). Pauses only in solo; world input checks <see cref="IsOpen"/>.
/// Runs before input scripts so ESC during placement/targeting still only cancels those.
/// </summary>
[DefaultExecutionOrder(-50)]
public class EscMenuUI : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    private GameObject panel;
    private Button surrenderBtn;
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
        var net = RTSNetworkManager.Instance;
        if (net != null && net.lobbyState != NetworkLobbyState.InGame)
        {
            if (IsOpen) SetOpen(false);
            return;
        }
        if (leaving || Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
        bool placing = BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing;
        if (!IsOpen && (placing || AoEHUDManager.OperationTargeting || SelectionManager.AttackMoveArmed)) return;
        SetOpen(!IsOpen);
    }

    private void SetOpen(bool open)
    {
        IsOpen = open;
        panel.SetActive(open);
        surrenderBtn.interactable = MatchLive;
        if (IsSolo) Time.timeScale = open ? 0f : 1f;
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

        // DontDestroyOnLoad session objects would carry the old match into the lobby; the scene setup recreates them.
        if (UnityLiveStateBridge.Instance != null) Destroy(UnityLiveStateBridge.Instance.gameObject);
        if (ClientNetworkSync.Instance != null) Destroy(ClientNetworkSync.Instance.gameObject);
        if (NetworkedActionRequest.Instance != null) Destroy(NetworkedActionRequest.Instance.gameObject);
        if (VictoryScreenUI.Instance != null) Destroy(VictoryScreenUI.Instance.gameObject);
        yield return null; // Destroy is deferred; the new scene's Awake-time setup must see them gone.
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private void BuildUI()
    {
        var canvasObj = new GameObject("EscMenuCanvas");
        canvasObj.transform.SetParent(transform, false);
        var canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9000;
        var scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasObj.AddComponent<GraphicRaycaster>();

        // Full-screen overlay also swallows world clicks for code that checks IsPointerOverGameObject.
        panel = new GameObject("EscMenuPanel");
        panel.transform.SetParent(canvasObj.transform, false);
        Stretch(panel.AddComponent<RectTransform>(), Vector2.zero, Vector2.one);
        panel.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);

        var box = new GameObject("Box");
        box.transform.SetParent(panel.transform, false);
        Stretch(box.AddComponent<RectTransform>(), new Vector2(0.38f, 0.28f), new Vector2(0.62f, 0.72f));
        box.AddComponent<Image>().color = new Color(0.12f, 0.1f, 0.08f, 0.97f);
        var layout = box.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(24, 24, 24, 24);
        layout.spacing = 14;
        layout.childForceExpandHeight = true;
        layout.childControlHeight = true;
        layout.childControlWidth = true;

        AddButton(box, "Continue", new Color(0.2f, 0.35f, 0.2f), () => SetOpen(false));
        surrenderBtn = AddButton(box, "Surrender", new Color(0.45f, 0.3f, 0.1f), Surrender);
        AddButton(box, "Return to Lobby", new Color(0.2f, 0.25f, 0.4f), () => Leave(false));
        AddButton(box, "Quit Game", new Color(0.45f, 0.1f, 0.1f), () => Leave(true));

        panel.SetActive(false);
    }

    private static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private static Button AddButton(GameObject parent, string label, Color color, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(label + "Btn");
        go.transform.SetParent(parent.transform, false);
        go.AddComponent<RectTransform>();
        go.AddComponent<Image>().color = color;
        var btn = go.AddComponent<Button>();
        btn.onClick.AddListener(onClick);

        var textGo = new GameObject("Label");
        textGo.transform.SetParent(go.transform, false);
        Stretch(textGo.AddComponent<RectTransform>(), Vector2.zero, Vector2.one);
        var text = textGo.AddComponent<Text>();
        text.text = label;
        text.fontSize = 26;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return btn;
    }
}
