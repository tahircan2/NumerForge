using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class UiClarityChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Output = "evaluation/ui_layout/CP15-12";

    [MenuItem("NumerForge/Checks/UI clarity")]
    public static string Run()
    {
        if (Application.isPlaying || SceneManager.sceneCount != 1 || SceneManager.GetActiveScene().isDirty)
            throw new InvalidOperationException("Use a single clean Edit Mode scene.");
        string previous = SceneManager.GetActiveScene().path;
        bool hadLanguage = PlayerPrefs.HasKey("set.language"), hadMotion = PlayerPrefs.HasKey("set.reduceMotion");
        int language = GameSettings.Language, motion = PlayerPrefs.GetInt("set.reduceMotion");
        Directory.CreateDirectory(Output);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        try
        {
            GameSettings.ReducedMotion = true;
            var camera = new GameObject("ClarityCamera", typeof(Camera)).GetComponent<Camera>(); camera.tag = "MainCamera";
            var light = new GameObject("ClaritySun").AddComponent<Light>(); light.type = LightType.Directional;
            typeof(UiMotion).GetField("instance",BindingFlags.Static|BindingFlags.NonPublic)
                .SetValue(null,new GameObject("ClarityMotion").AddComponent<UiMotion>());
            var setup = new GameObject("ClaritySetup").AddComponent<Phase2DemoSceneSetup>();
            Invoke(setup, "SetupUI");
            var hud = UnityEngine.Object.FindAnyObjectByType<AoEHUDManager>();
            var canvas = hud.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            var root = (RectTransform)canvas.transform; root.localPosition = Vector3.zero; root.localRotation = Quaternion.identity;
            var ribbon = (RectTransform)root.Find("AoE_TopRibbon");
            var layout = ribbon.GetComponent<HudRibbonLayout>();
            var lobbyObject = new GameObject("ClarityLobby"); lobbyObject.SetActive(false);
            var lobby = lobbyObject.AddComponent<LobbyNetworkUI>();
            typeof(LobbyNetworkUI).GetMethod("BuildMainMenu",Private).Invoke(lobby,new object[] { root.gameObject,null,(Action)(() => {}),(Action)(() => {}) });
            var menu = (RectTransform)root.Find("MainMenu");
            var csv = new System.Text.StringBuilder("width,height,scale,language,canvasWidth,ribbonHeight\n");
            int cases = 0;
            foreach (var size in new[] { new Vector2Int(1280,720), new Vector2Int(1366,768), new Vector2Int(1440,1080),
                new Vector2Int(1920,1080), new Vector2Int(2560,1440), new Vector2Int(3440,1440), new Vector2Int(3840,2160) })
                foreach (float scale in new[] { .8f, 1f, 1.25f })
                    foreach (int lang in new[] { 0, 1 })
                    {
                        GameSettings.Language = lang;
                        float aspect = size.x / (float)size.y;
                        root.sizeDelta = new Vector2(Mathf.Max(1920f / scale, 1080f / scale * aspect), Mathf.Max(1080f / scale, 1920f / scale / aspect));
                        Canvas.ForceUpdateCanvases(); layout.Refresh(); Canvas.ForceUpdateCanvases();
                        CheckRibbon(root, ribbon);
                        Invoke(lobby,"RefreshMainMenuLayout"); CheckMenu(root,menu);
                        csv.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5}\n",size.x,size.y,scale,lang,root.rect.width,ribbon.rect.height);
                        cases++;
                    }
            // Continuous scaling can land just below the original ribbon's required width.
            root.sizeDelta = new Vector2(1900,1080); Canvas.ForceUpdateCanvases(); layout.Refresh(); Canvas.ForceUpdateCanvases(); CheckRibbon(root,ribbon);
            root.sizeDelta = new Vector2(1920,1080); Canvas.ForceUpdateCanvases(); layout.Refresh(); Canvas.ForceUpdateCanvases(); CheckRibbon(root,ribbon);
            Check(!layout.Compact && ribbon.rect.height == 68, "Returning wide restores the original ribbon.");
            root.sizeDelta = new Vector2(1920,1007); Canvas.ForceUpdateCanvases(); Invoke(lobby,"RefreshMainMenuLayout"); CheckMenu(root,menu);
            root.sizeDelta = new Vector2(1920,1080); Canvas.ForceUpdateCanvases(); Invoke(lobby,"RefreshMainMenuLayout"); CheckMenu(root,menu);
            Check(menu.Find("Emblem").gameObject.activeSelf && ((RectTransform)menu.Find("MenuItems")).anchoredPosition.y == -496f,"Returning tall restores the original menu.");
            File.WriteAllText(Output + "/layout.csv", csv.ToString());
            return cases + " TR/EN resolution/scale cases, menu/ribbon bounds and restore passed";
        }
        finally
        {
            if (hadLanguage) PlayerPrefs.SetInt("set.language", language); else PlayerPrefs.DeleteKey("set.language");
            if (hadMotion) PlayerPrefs.SetInt("set.reduceMotion", motion); else PlayerPrefs.DeleteKey("set.reduceMotion"); GameSettings.ReloadPrefs();
            EditorSceneManager.OpenScene(previous, OpenSceneMode.Single); GameSettings.Apply(); UiTheme.RefreshLanguage();
        }
    }

    private static void CheckRibbon(RectTransform root, RectTransform ribbon)
    {
        var mapFrame=(RectTransform)root.Find("AoE_BottomDeck/MiniMap_Frame");
        var map=(RectTransform)mapFrame.Find("MapArea/MiniMap_RawImage");
        Check(mapFrame.Find("MiniMap_Title")==null,"Minimap keeps its full frame without a title strip.");
        Check(Mathf.Abs(map.rect.width-(mapFrame.rect.width-20))<.5f && Mathf.Abs(map.rect.height-(mapFrame.rect.height-20))<.5f,"Square map fills the gold frame's inner bounds.");
        var portrait=(RectTransform)root.Find("AoE_BottomDeck/SelectionCard_Panel/Portrait");
        var image=(RectTransform)portrait.Find("Image");
        Check(Mathf.Abs(portrait.rect.width-portrait.rect.height)<.5f && image.rect.size==portrait.rect.size,"Portrait artwork fills its square gold frame.");
        var names = new[] { "FoodText_Chip", "WoodText_Chip", "GoldText_Chip", "EssenceText_Chip", "PopText_Chip",
            "Age_Plaque", "WeatherText_Chip", "NetStatusText_Chip", "Scoreboard_TopBtn", "AICommander_Tab", "AI_StatusBadge" };
        var boxes = new List<Rect>();
        var notifications=root.GetComponent<NotificationCenter>();
        if(notifications!=null)
        {
            var bell=Box(root,(RectTransform)root.Find("NotificationBell"));
            Check(bell.xMin>=root.rect.xMin && bell.xMax<=root.rect.xMax && bell.yMin>=root.rect.yMin && bell.yMax<=root.rect.yMax,"Notification bell stays on canvas.");
            notifications.SetOpen(true);notifications.RefreshView();Canvas.ForceUpdateCanvases();
            var drawer=(RectTransform)root.Find("NotificationCenter");
            var bounds=Box(root,drawer);
            Check(bounds.xMin>=root.rect.xMin && bounds.xMax<=root.rect.xMax && bounds.yMin>=root.rect.yMin && bounds.yMax<=root.rect.yMax,"Notification center stays on canvas.");
            Check(drawer.Find("History").GetComponent<RectTransform>().rect.height>=60,"Notification history remains scrollable at largest scale.");
            notifications.SetOpen(false);
        }
        for (int i = 0; i < names.Length; i++)
        {
            var target = (RectTransform)(names[i] == "AI_StatusBadge" ? root.Find(names[i] + "_Viewport") : ribbon.Find(names[i]));
            var box = Box(root,target);
            Check(box.xMin >= root.rect.xMin-.5f && box.xMax <= root.rect.xMax+.5f && box.yMax <= root.rect.yMax+.5f, "Ribbon on canvas: "+names[i]);
            for (int j = 0; j < boxes.Count; j++) Check(!box.Overlaps(boxes[j]), "Overlapping ribbon: "+names[i]+" / "+names[j]+" at width "+root.rect.width);
            boxes.Add(box);
        }
        if(notifications!=null)
        {
            var bellBox=Box(root,(RectTransform)root.Find("NotificationBell"));
            foreach(var other in boxes)Check(!bellBox.Overlaps(other),"Notification bell clears the ribbon at width "+root.rect.width);
        }
    }

    private static void CheckMenu(RectTransform root, RectTransform menu)
    {
        var emblem=(RectTransform)menu.Find("Emblem");
        var logo=Box(root,emblem);
        Check(emblem.gameObject.activeSelf && logo.xMin>=root.rect.xMin && logo.xMax<=root.rect.xMax
            && logo.yMin>=root.rect.yMin && logo.yMax<=root.rect.yMax,"Original logo stays visible at every menu scale.");
        Check(root.rect.height>=1080 || !logo.Overlaps(Box(root,(RectTransform)menu.Find("Title"))),"Logo does not obscure the title.");
        var version = Box(root,(RectTransform)menu.Find("Version"));
        var rule = Box(root,(RectTransform)menu.Find("Rule"));
        var buttons = menu.Find("MenuItems").GetComponentsInChildren<Button>(true);
        Check(buttons.Length == 7 && menu.Find("CreditsLink").GetComponent<Button>() != null,"All menu actions remain available.");
        var boxes = new List<Rect>();
        foreach (var button in buttons)
        {
            if (!button.gameObject.activeSelf) continue; // DEVAM ET only after a first solo match
            var box = Box(root,(RectTransform)button.transform);
            Check(box.xMin >= root.rect.xMin && box.xMax <= root.rect.xMax && box.yMax <= rule.yMin && box.yMin >= version.yMax+12f,"Menu action remains above version and below header: "+button.name);
            foreach (var previous in boxes) Check(!box.Overlaps(previous),"Menu actions overlap: "+button.name);
            Check(((RectTransform)button.transform).rect.height == 64f && button.transform.Find("Label").GetComponent<TMP_Text>().fontSize == 26f,"Large menu text and targets preserved.");
            boxes.Add(box);
        }
    }

    private static Rect Box(RectTransform root, RectTransform target)
    {
        var corners = new Vector3[4]; target.GetWorldCorners(corners);
        var lo = root.InverseTransformPoint(corners[0]); var hi = root.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
    }

    public static string RunPlayShortcuts(AoEHUDManager hud, Camera camera)
    {
        if (!Application.isPlaying || !EditorUtility.audioMasterMute || Environment.GetEnvironmentVariable("AI_BUDGET_USD") != "0")
            throw new InvalidOperationException("Use a muted zero-budget Play fixture.");
        bool hadMotion = PlayerPrefs.HasKey("set.reduceMotion"); int motion = PlayerPrefs.GetInt("set.reduceMotion");
        var previousKeyboard = Keyboard.current; var keyboard = InputSystem.AddDevice<Keyboard>();
        try
        {
            GameSettings.ReducedMotion = true;
            new GameObject("ClaritySelection").AddComponent<SelectionManager>().playerTeam = "Player1";
            var controller = camera.gameObject.AddComponent<RTSCameraController>();
            controller.minBounds = Vector2.one * -50; controller.maxBounds = Vector2.one * 50;
            var building = new GameObject("ClarityBarracks").AddComponent<Barracks>();
            building.teamId = "Player1"; building.buildingType = BuildingType.Barracks; building.currentHealth = 100;
            building.transform.position = new Vector3(12,0,3);
            var overlay = hud.GetComponent<HudOverlay>();
            typeof(HudOverlay).GetField("lastAlertPos",Private).SetValue(overlay,(Vector3?)new Vector3(6,0,8));
            Press(keyboard, Key.F2); Invoke(hud,"Update"); Invoke(overlay,"Update");
            Check(SelectionManager.Instance.SelectedBuilding == null && Mathf.Abs(camera.transform.position.x-6)<.01f,
                "Plain F2 only focuses the attack: pressed="+keyboard.f2Key.wasPressedThisFrame+", x="+camera.transform.position.x+", typing="+SelectionManager.IsTypingInField+", esc="+EscMenuUI.IsOpen);
            Press(keyboard, Key.LeftShift, Key.F2); Invoke(hud,"Update"); Invoke(overlay,"Update");
            Check(SelectionManager.Instance.SelectedBuilding == building && Mathf.Abs(camera.transform.position.x-12)<.01f, "Shift+F2 only focuses the military building.");
            var bindings = CommandBindingsPanel.Build(hud.gameObject); bindings.SetActive(true); Invoke(bindings.GetComponent<CommandBindingsPanel>(),"OnEnable");
            var before = camera.transform.position;
            Press(keyboard, Key.F2); Invoke(hud,"Update"); Invoke(overlay,"Update");
            Check(camera.transform.position == before, "An open key-binding modal blocks camera shortcuts.");
            var minimap = hud.GetComponentInChildren<MiniMapController>();
            typeof(MiniMapController).GetField("worldW",Private).SetValue(minimap,100f);
            typeof(MiniMapController).GetField("worldH",Private).SetValue(minimap,100f);
            var point = minimap.miniMapRect.TransformPoint(minimap.miniMapRect.rect.size * .3f);
            var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null,point) };
            minimap.OnDrag(pointer);
            Check(camera.transform.position == before, "An open key-binding modal blocks an existing minimap drag.");
            bindings.SetActive(false); Invoke(bindings.GetComponent<CommandBindingsPanel>(),"OnDisable");
            minimap.OnPointerDown(pointer);
            Check(camera.transform.position != before, "Minimap still pans after closing the modal.");
            return "F2/Shift+F2 and modal keyboard/minimap checks passed";
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard); if (previousKeyboard != null) previousKeyboard.MakeCurrent();
            if (hadMotion) PlayerPrefs.SetInt("set.reduceMotion",motion); else PlayerPrefs.DeleteKey("set.reduceMotion"); GameSettings.ReloadPrefs();
        }
    }

    private static void Press(Keyboard keyboard, params Key[] keys)
    {
        InputSystem.QueueStateEvent(keyboard,new KeyboardState()); InputSystem.Update();
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys)); InputSystem.Update();
    }
    private static void Invoke(object target,string method) => target.GetType().GetMethod(method,Private).Invoke(target,null);
    private static void Check(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
}
