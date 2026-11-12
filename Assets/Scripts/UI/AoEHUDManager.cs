using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using TMPro;

/// <summary>
/// AoEHUDManager: Master Age of Empires style HUD manager.
/// Features:
/// 1. Top Medieval Wood & Gold Resource Ribbon (Food, Wood, Gold, Essence, Pop, Age, Weather).
/// 2. Bottom 3-Panel Console:
///    - Left: Interactive MiniMap Radar with Camera Viewport Frustum.
///    - Middle: Selected Entity Card (Portrait, Name, HP Fill Bar, ATK/ARM/SPD stats, Arithmetic Value badge).
///    - Right: 3x3 Production & Action Command Grid (Train Worker, Spearman, Archer, Age II, Unit orders).
/// 3. Dynamic Button Availability based on player resources and selected context.
/// </summary>
public class AoEHUDManager : MonoBehaviour
{
    private static AoEHUDManager instance;
    public static AoEHUDManager Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<AoEHUDManager>();
            return instance;
        }
        private set => instance = value;
    }

    [Header("Top Resource Ribbon Texts")]
    public TMP_Text foodText;
    public TMP_Text woodText;
    public TMP_Text goldText;
    public TMP_Text essenceText;
    public TMP_Text popText;
    public TMP_Text ageText;
    public TMP_Text weatherText;
    public Image ageIcon, weatherIcon;
    public TMP_Text networkStatusText;

    [Header("Middle Selection Card Elements")]
    public Image portraitImage;
    public TMP_Text selectionTitleText;
    public TMP_Text selectionSubtitleText;
    public TMP_Text healthStatsText;
    public Slider healthSlider;
    public Image healthFillImage;
    public TMP_Text combatStatsText;
    public TMP_Text arithmeticValueText;
    public TMP_Text unitStatusText;

    [Header("Right Command Grid")]
    public Transform commandGridContainer;
    private readonly List<GameObject> commandButtons = new List<GameObject>();

    public string LocalTeam => (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
    private static bool IsNetworkClient => RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority;

    /// <summary>
    /// Command panel for any own building, generated from GameData: a train button for the produced unit
    /// (buildings.json "produces") and, at the Academy, the next age plus unresearched technologies (technologies.json).
    /// </summary>
    private void RebuildCommandsForBuilding(Building b)
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        foreach (var produce in GameData.GetBuilding(b.buildingType).produces ?? System.Array.Empty<string>())
        {
            if (!System.Enum.TryParse(produce, out UnitType type)) continue;
            var d = GameData.GetUnit(type);
            CreateGridButton(UiText.Format("command.train",UiText.Translate(Nice(type)),GameData.FormatCost(d.cost),d.populationCost), "⚔️", () =>
            {
                if (IsNetworkClient)
                {
                    NetworkedActionRequest.Instance?.RequestTrainUnitAuthoritative(LocalTeam, b.buildingType, b.buildingId, type);
                    ShowStatusMessage(UiText.Format("feedback.train.request",GetUnitTitle(type)));
                    return;
                }
                bool ok = b.CanTrain(type, out string reason) && b.TrainUnit(type);
                ShowStatusMessage(ok ? UiText.Format("feedback.train",GetUnitTitle(type),d.trainTime/GameData.ProductionSpeed) : UiText.Format("feedback.train.block",GetUnitTitle(type),UiText.Reason(reason)));
            }, () => b.CanTrain(type, out string why) ? null : why, "Unit_" + type, info: TrainInfo(type, d));
        }

        if (b.buildingType == BuildingType.Academy)
        {
            var eco = PlayerEconomy.Instance.GetEconomy(LocalTeam);
            foreach (var tech in GameData.Technologies)
            {
                // Next age only, plus technologies not researched yet.
                if (tech.IsAge ? tech.age != eco.currentAge + 1 : eco.HasResearched(tech.key)) continue;
                var t = tech;
                string lockTag = (!t.IsAge && eco.currentAge < t.age) ? $" [{UiText.Format("age.number",t.age)}]" : "";
                string title = t.IsAge ? UiText.Format("age.number",t.age) : UiText.Translate(t.name);
                CreateGridButton($"{title}{lockTag}\n({GameData.FormatCost(t.cost)})", t.IsAge ? "🏛️" : "🔬", () => ResearchFromHud(t),
                    () => PlayerEconomy.Instance.CanResearch(t.key, LocalTeam, out string why) ? null : why, info: UiText.Describe(t.key, t.description));
            }
        }

        if (b is TownCenter townCenter && townCenter.GarrisonCount > 0)
        {
            CreateGridButton(UiText.Format("command.unload",townCenter.GarrisonCount), "🏠", () =>
            {
                bool ok = NetworkedActionRequest.Instance != null
                    ? NetworkedActionRequest.Instance.RequestUnloadAuthoritative(townCenter.teamId, townCenter.buildingId)
                    : townCenter.Unload() > 0;
                ShowStatusMessage(ok ? "🏠 Units leave the Town Center." : "❌ Nothing to unload.");
            });
        }

        if (b is House house && !house.IsUnderConstruction)
        {
            var eco = PlayerEconomy.Instance.GetEconomy(LocalTeam);
            CreateGridButton(UiText.Format("command.housing",eco.maxPopulation,GameData.GetBuilding(BuildingType.House).populationBonus), "🏠",
                () => ShowStatusMessage(UiText.Format("feedback.housing",eco.currentPopulation,eco.maxPopulation,GameData.GetBuilding(BuildingType.House).populationBonus)));
        }

        if (b is GatheringCamp camp && !camp.IsUnderConstruction)
        {
            CreateGridButton("Select Workers\n(within 25 m)", "⛏️", () =>
            {
                var near = new List<Unit>();
                foreach (var u in FindObjectsByType<WorkerUnit>())
                    if (u.teamId == LocalTeam && !u.IsDead && (u.transform.position - camp.transform.position).sqrMagnitude <= 625f) near.Add(u);
                SelectionManager.Instance.SelectUnits(near);
                ShowStatusMessage(near.Count > 0 ? UiText.Format("feedback.workers.selected",near.Count) : "❌ No workers near this camp.");
            });
        }

        if (b is Observatory obs)
        {
            CreateGridButton("Forecast\nTelemetry", "🔭", () => ShowStatusMessage($"🔭 {obs.GetWeatherForecastText()}"));
        }

        if (b.teamId == LocalTeam && b.buildingType != BuildingType.TownCenter)
        {
            bool site = b.IsUnderConstruction;
            CreateGridButton(UiText.Format(site ? "command.site.cancel" : "command.demolish"), site ? "↩️" : "🔨", () =>
            {
                bool ok = NetworkedActionRequest.Instance != null
                    ? NetworkedActionRequest.Instance.RequestDemolishAuthoritative(b.teamId, b.buildingId)
                    : b.Demolish();
                ShowStatusMessage(ok ? UiText.Format(site ? "feedback.site.cancelled" : "feedback.demolished") : "❌");
            });
        }

        if (b.QueueCount > 0)
        {
            CreateGridButton(UiText.Format("command.queue.cancel",b.QueueCount), "❌", () => CancelLastQueued(b));
        }
    }

    /// <summary>Palette: select a builder (if none is selected) and start placing the building.</summary>
    public void PaletteBuild(BuildingType type)
    {
        var sm = SelectionManager.Instance;
        if (sm == null) return;
        SelectBuilder();
        WorkerUnit worker = null;
        foreach (var u in sm.SelectedUnits) if (u is WorkerUnit w && !u.IsDead) { worker = w; break; }
        if (worker == null || BuildingPlacementManager.Instance == null) return;
        if (!BuildingPlacementManager.CanStartBuilding(type, worker.teamId, out string why)) { FlashShortfall(why); ShowStatusMessage(why); return; }
        BuildingPlacementManager.Instance.StartPlacement(type, worker);
    }

    /// <summary>Palette: every idle worker walks to the nearest open node of that resource (a farm counts as food).</summary>
    public void SendIdleWorkersTo(ResourceType type)
    {
        var nodes = new List<ResourceNode>();
        foreach (var n in FindObjectsByType<ResourceNode>())
            if (n.resourceType == type && !n.IsDepleted && n.UsableBy(LocalTeam) && !n.IsFull) nodes.Add(n);
        int sent = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (!IsIdleWorker(u, LocalTeam) || !(u is WorkerUnit w)) continue;
            ResourceNode best = null;
            float bestD = float.MaxValue;
            foreach (var n in nodes)
            {
                float d = (n.transform.position - w.transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = n; }
            }
            if (best == null) break;
            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                NetworkedActionRequest.Instance.RequestGatherAuthoritative(LocalTeam, !string.IsNullOrEmpty(w.unitId) ? w.unitId : w.name, best.name);
            w.CommandGather(best);
            sent++;
        }
        ShowStatusMessage(sent > 0 ? UiText.Format("feedback.palette.gather", sent, UiText.Translate(type.ToString())) : UiText.Format("feedback.palette.none"));
    }

    // The command panel only exists while something in it can be pressed.
    private void UpdateCommandPanelVisibility()
    {
        if (commandGridContainer == null || commandGridContainer.parent == null || commandGridContainer.parent.parent == null) return;
        bool any = false;
        foreach (Transform c in commandGridContainer) if (c.gameObject.activeSelf) { any = true; break; }
        var panel = commandGridContainer.parent.parent.gameObject;
        if (panel.activeSelf != any) panel.SetActive(any);
    }

    public void FocusBuilding(Building b) => Focus(b.gameObject);

    public void CancelLastQueued(Building b)
    {
        bool ok = NetworkedActionRequest.Instance != null
            ? NetworkedActionRequest.Instance.RequestCancelTrainAuthoritative(b.teamId, b.buildingId)
            : b.CancelLastQueuedUnit();
        ShowStatusMessage(ok ? "❌ Cancelled last queued unit, refunded." : "❌ Nothing to cancel.");
    }

    public void ResearchByKey(string key)
    {
        foreach (var t in GameData.Technologies) if (t.key == key) { ResearchFromHud(t); return; }
    }

    private void ResearchFromHud(GameData.TechDef tech)
    {
        if (IsNetworkClient)
        {
            NetworkedActionRequest.Instance?.RequestResearchAuthoritative(LocalTeam, tech.key);
            ShowStatusMessage(UiText.Format("feedback.research.request",UiText.Translate(tech.name)));
            return;
        }
        bool ok = PlayerEconomy.Instance.CanResearch(tech.key, LocalTeam, out string reason) && PlayerEconomy.Instance.Research(tech.key, LocalTeam);
        ShowStatusMessage(ok ? UiText.Format("feedback.research",UiText.Translate(tech.name),tech.researchTime) : UiText.Reason(reason));
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    private int lastMilitaryBuildingIndex = -1;
    private int lastIdleWorkerIndex = -1;
    private int bindingRevision = -1;
    private int shownLanguage = -1;

    private void Update()
    {
        if (bindingRevision != GameSettings.CommandBindingRevision || shownLanguage != GameSettings.Language)
        {
            bindingRevision = GameSettings.CommandBindingRevision;
            shownLanguage = GameSettings.Language;
            lastSelectedTarget = null;
            lastSelectionVersion = -1;
        }
        if (EscMenuUI.IsOpen) return;
        if (!SelectionManager.IsTypingInField)
        {
            HandleKeyboardShortcuts();
            HandleCommandShortcuts();
        }
        HandleOperationTargeting();
    }

    private readonly List<(Button btn, TMP_Text txt, GameData.OperationDef op)> opButtons = new List<(Button, TMP_Text, GameData.OperationDef)>();
    private TMP_Text opParamText;
    private int opParam = 1;
    private Unit commandCaster;
    private TMP_Text casterLabel;
    private int casterIndex, casterCount;
    private readonly List<(Button btn, int n)> paramButtons = new();
    private readonly Dictionary<Key, Button> commandShortcuts = new();
    private readonly List<(FormationType f, Button btn)> formationButtons = new();
    private static readonly Key[] OperationKeys = { Key.R, Key.T, Key.Y, Key.G, Key.H, Key.V, Key.U };
    private static readonly Key[] BuildKeys = { Key.G, Key.H, Key.V, Key.U, Key.I, Key.O, Key.P, Key.J };
    private GameData.OperationDef pendingOp;
    private Unit pendingCaster;
    private int targetingEndFrame = -1;

    /// <summary>True while an operation awaits a target click (and on the frame it ends), so world clicks are not also selections/orders.</summary>
    public static bool OperationTargeting => instance != null && (instance.pendingOp != null || Time.frameCount == instance.targetingEndFrame);

    private static int ParamFor(GameData.OperationDef op, int n) => op.paramMax == 0 ? 0 : Mathf.Clamp(n, op.paramMin, op.paramMax);

    private void AddOperationButtons(Unit adept)
    {
        commandCaster = adept;
        int index = 0;
        foreach (var op in GameData.Operations)
        {
            var def = op;
            Key key = index < OperationKeys.Length ? OperationKeys[index++] : Key.None;
            var btn = CreateGridButton(def.name, "✨", () => BeginOperation(def),
                () => OperationService.CasterBlock(commandCaster, def), "Op_" + def.name, key, UiText.Describe(def.name, def.description));
            opButtons.Add((btn, btn.transform.Find("Label").GetComponent<TMP_Text>(), def));
        }

        var cell = UiTheme.Rect(commandGridContainer.gameObject, "OperationParameter", Vector2.zero, Vector2.zero);
        UiTheme.Sliced(cell.gameObject, "NF_Card", UiTheme.WoodDark, true);
        commandButtons.Add(cell.gameObject);
        opParamText = UiTheme.Text(cell.gameObject, "ParameterLabel", new Vector2(0, 0.58f), Vector2.one,
            new Vector2(3, 0), new Vector2(-3, -2), 12, UiTheme.GoldText, "N", TextAlignmentOptions.Center);
        opParamText.enableAutoSizing = false;
        opParamText.fontSize = 13;
        int maxN = 1;
        foreach (var op in GameData.Operations) maxN = Mathf.Max(maxN, op.paramMax);
        for (int n = 1; n <= maxN; n++)
        {
            int value = n;
            var btn = UiTheme.Button(cell.gameObject, "Parameter_" + n, new Vector2((n - 1f) / maxN, 0),
                new Vector2(n / (float)maxN, 0.58f), n.ToString(), UiTheme.Arcane, () => opParam = value, 14);
            ((RectTransform)btn.transform).offsetMin = new Vector2(3, 3);
            ((RectTransform)btn.transform).offsetMax = new Vector2(-3, -1);
            var number = btn.transform.Find("Label").GetComponent<TMP_Text>();
            number.enableAutoSizing = false;
            number.fontSize = 14;
            paramButtons.Add((btn, value));
        }
    }

    private void BeginOperation(GameData.OperationDef def)
    {
        string blocked = OperationService.CasterBlock(commandCaster, def);
        if (blocked != null) { ShowStatusMessage(blocked); return; }
        pendingOp = def;
        pendingCaster = commandCaster;
        if (def.paramMax > 0) opParam = ParamFor(def, opParam);
        ShowStatusMessage(UiText.Format("op.targeting",UiText.Translate(def.name),CasterIdentity(pendingCaster),UiText.Translate(def.target)));
    }

    private void RefreshOperationButtons(Unit adept)
    {
        if (casterLabel != null) casterLabel.text = UiText.Format("op.caster", casterIndex + 1, casterCount, UiText.Format("unit.might.compact", adept.unitValue));
        if (opParamText != null) opParamText.text = pendingOp == null ? UiText.Format("op.choose.n",opParam)
            : pendingOp.paramMax == 0 ? UiText.Translate("N not used") : $"N = {opParam} • {pendingOp.paramMin}–{pendingOp.paramMax}";
        foreach (var (btn, n) in paramButtons)
        {
            btn.interactable = pendingOp == null || (n >= pendingOp.paramMin && n <= pendingOp.paramMax);
            btn.targetGraphic.color = n == opParam && btn.interactable ? UiTheme.Gold : UiTheme.Arcane;
        }
        foreach (var (btn, txt, op) in opButtons)
        {
            if (btn == null) continue;
            string block = OperationService.CasterBlock(adept, op);
            btn.interactable = block == null;
            int n = ParamFor(op, opParam);
            float cd = OperationService.CooldownRemaining(adept, op.name);
            string state = block == null ? UiText.Translate(pendingOp == op ? "target /Esc" : op.target) : cd > 0f ? UiText.Format("op.cooldown",Mathf.CeilToInt(cd))
                : block.StartsWith("requires Age") ? UiText.Format("age.number",op.age) : block.StartsWith("needs") ? UiText.Format("op.essence.short") : UiText.Translate("unavailable");
            string name = op.name switch { "ADD" => "Add", "SUBTRACT" => "Subtract", "MEASURE" => "Measure",
                "MULTIPLY" => "Multiply", "DIVIDE" => "Divide", "POWER" => "Square", "DERIVATIVE" => "Reset", _ => op.name };
            txt.text = $"{UiText.Translate(name)}{(n > 0 ? $" {n}" : "")}\n<size=85%>{OperationService.EffectiveCost(adept, op)}E • {state}</size>";
            btn.targetGraphic.color = pendingOp == op ? UiTheme.Arcane : UiTheme.ButtonViolet;
        }
    }

    private void HandleCommandShortcuts()
    {
        var kb = Keyboard.current;
        if (kb == null || kb.ctrlKey.isPressed || kb.altKey.isPressed || kb.shiftKey.isPressed
            || (AiCommanderPanel.Instance != null && AiCommanderPanel.Instance.IsOpen)
            || (SelectionManager.Instance != null && SelectionManager.Instance.SelectionVersion != lastSelectionVersion)
            || SelectionManager.AttackMoveArmed || (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing)) return;
        foreach (var entry in commandShortcuts)
            if (kb[entry.Key].wasPressedThisFrame && entry.Value != null && entry.Value.IsActive() && entry.Value.interactable)
            { entry.Value.onClick.Invoke(); return; }
    }

    private void EndTargeting(string msg)
    {
        pendingOp = null;
        pendingCaster = null;
        targetingEndFrame = Time.frameCount;
        ShowStatusMessage(msg);
    }

    private void HandleOperationTargeting()
    {
        if (pendingOp == null || SelectionManager.IsTypingInField || (AiCommanderPanel.Instance != null && AiCommanderPanel.Instance.IsOpen)) return;
        if (pendingCaster == null || pendingCaster.IsDead
            || (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            || (Mouse.current != null && Mouse.current.rightButton.wasReleasedThisFrame))
        {
            EndTargeting("⏹️ Operation cancelled.");
            return;
        }
        if (Mouse.current == null || !Mouse.current.leftButton.wasReleasedThisFrame) return;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
        CastPendingAt(Mouse.current.position.ReadValue());
    }

    private void CastPendingAt(Vector2 screenPos)
    {
        Unit target = OperationTargetAt(screenPos);
        if (target == null) { ShowStatusMessage("No visible unit here. Choose another target • Esc cancels."); return; }

        var op = pendingOp;
        int n = ParamFor(op, opParam);
        string reason = null;
        bool ok;
        if (IsNetworkClient)
        {
            ok = NetworkedActionRequest.Instance != null
                && NetworkedActionRequest.Instance.RequestOperationAuthoritative(pendingCaster.teamId, op.name, target.unitId, n, pendingCaster.unitId);
            if (!ok) reason = "no connection";
        }
        else ok = OperationService.TryCastOrApproach(pendingCaster, op.name, target, n, out reason);

        if (ok) EndTargeting(IsNetworkClient ? UiText.Format("op.request",UiText.Translate(op.name)) : UiText.Format("op.cast",UiText.Translate(op.name),GetUnitTitle(target.unitType)));
        else ShowStatusMessage(UiText.Format("op.retry",UiText.Translate(op.name),UiText.Reason(reason)));
    }

    private Unit OperationTargetAt(Vector2 screenPos)
    {
        if (Camera.main == null || pendingCaster == null) return null;
        Ray ray = Camera.main.ScreenPointToRay(screenPos);
        Unit target = null;
        string team = pendingCaster.teamId;
        if (SelectionManager.PickRaycast(ray, out RaycastHit hit, 1000f, viewerTeam: team)) target = hit.collider.GetComponentInParent<Unit>();
        if (target == null && SelectionManager.PickRaycast(ray, out hit, 1000f, viewerTeam: team, radius: 0.65f)) target = hit.collider.GetComponentInParent<Unit>();
        // A fogged enemy must read as "nothing there", not "not visible".
        if (target != null && target.teamId != pendingCaster.teamId && !pendingCaster.CanSee(target)) target = null;
        return target;
    }

    private GameObject tacticalPanel;
    private TMP_Text tacticalText;
    private float nextTacticalRefresh;

    private void RefreshTacticalLens()
    {
        var proof = ObeliskProofManager.Instance;
        var selection = SelectionManager.Instance;
        int selected = ObeliskProofManager.SelectedValueSum(selection != null ? selection.SelectedUnits : null, LocalTeam);
        bool show = (pendingOp != null || (proof != null && proof.Active && selected > 0)) && !EscMenuUI.IsOpen
            && !SelectionManager.IsTypingInField && !(AiCommanderPanel.Instance != null && AiCommanderPanel.Instance.IsOpen);
        if (!show) { if (tacticalPanel != null) tacticalPanel.SetActive(false); return; }
        if (Time.unscaledTime < nextTacticalRefresh && tacticalPanel != null && tacticalPanel.activeSelf) return;
        nextTacticalRefresh = Time.unscaledTime + 0.1f;
        if (tacticalPanel == null)
        {
            tacticalPanel = UiTheme.Panel(gameObject, "TacticalLens", Vector2.one, Vector2.one, UiTheme.WoodDark, raycast: false).gameObject;
            UiTheme.At((RectTransform)tacticalPanel.transform, Vector2.one, Vector2.one, new Vector2(-20, -170), new Vector2(440, 260));
            ((RectTransform)tacticalPanel.transform).pivot = Vector2.one;
            tacticalText = UiTheme.Text(tacticalPanel, "Readout", Vector2.zero, Vector2.one, new Vector2(18, 14), new Vector2(-18, -14),
                17, UiTheme.Ivory, "", TextAlignmentOptions.TopLeft);
            tacticalText.enableAutoSizing = false;
            tacticalText.textWrappingMode = TextWrappingModes.Normal;
        }
        tacticalPanel.SetActive(true);
        Unit target = Mouse.current != null && !(EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            ? OperationTargetAt(Mouse.current.position.ReadValue()) : null;
        string text = pendingOp != null ? OperationService.Preview(pendingCaster, pendingOp, target, ParamFor(pendingOp, opParam)) : "";
        if (proof != null && proof.Active)
        {
            int zone = ObeliskProofManager.ValueSum(LocalTeam), gap = proof.Target - zone;
            var pc = GameData.Constants.obeliskProof;
            string hint = gap > 0 ? UiText.Format("lens.proof.add", gap) : gap < 0 ? UiText.Format("lens.proof.remove", -gap) : UiText.Format("lens.proof.hold");
            text += (text.Length > 0 ? "\n\n" : "") + UiText.Format("lens.proof", proof.Target, zone, gap.ToString("+0;-0;0"), selected,
                Mathf.CeilToInt(proof.Remaining), pc.holdSeconds, pc.zoneRadius, pc.proofsToWin, hint);
        }
        tacticalText.text = text;
        ((RectTransform)tacticalPanel.transform).sizeDelta = new Vector2(440, Mathf.Clamp(tacticalText.preferredHeight + 28, 100, 300));
    }

    public void ShowMightTip()
    {
        var selection = SelectionManager.Instance;
        if (selection == null) return;
        bool military = selection.SelectedEnemyUnit != null && selection.SelectedEnemyUnit.unitType != UnitType.Worker;
        foreach (var unit in selection.SelectedUnits) military |= unit != null && unit.unitType != UnitType.Worker;
        if (military) HudOverlay.ShowTip(UiText.Format("unit.might.help"));
    }

    private void HandleKeyboardShortcuts()
    {
        var kb = Keyboard.current;
        if (kb == null || kb.ctrlKey.isPressed || kb.altKey.isPressed
            || (kb.shiftKey.isPressed && !kb.f2Key.wasPressedThisFrame)) return;
        string localTeam = (SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam))
            ? SelectionManager.Instance.playerTeam
            : "Player1";

        // F1: Select and Focus Town Center
        if (kb.f1Key.wasPressedThisFrame)
        {
            TownCenter[] tcs = FindObjectsByType<TownCenter>(FindObjectsInactive.Exclude);
            TownCenter myTC = null;
            foreach (var tc in tcs)
            {
                if (tc != null && string.Equals(tc.teamId, localTeam, System.StringComparison.OrdinalIgnoreCase))
                {
                    myTC = tc;
                    break;
                }
            }

            if (myTC != null)
            {
                if (SelectionManager.Instance != null) SelectionManager.Instance.SelectEntity(myTC.gameObject);
                if (RTSCameraController.Instance != null) RTSCameraController.Instance.FocusOnPosition(myTC.transform.position, true);
                ShowStatusMessage("🏛️ Focused Town Center (F1)");
            }
            else
            {
                ShowStatusMessage("❌ No Town Center found!");
            }
        }
        // Plain F2 belongs to the last attack alert.
        else if (kb.f2Key.wasPressedThisFrame && kb.shiftKey.isPressed)
        {
            Building[] allBuildings = FindObjectsByType<Building>(FindObjectsInactive.Exclude);
            List<Building> militaryList = new List<Building>();
            foreach (var b in allBuildings)
            {
                if (b == null || b.IsDestroyed) continue;
                if (!string.IsNullOrEmpty(b.teamId) && !string.Equals(b.teamId, localTeam, System.StringComparison.OrdinalIgnoreCase)) continue;

                if (b is Barracks || b is ArcheryRange || b is Stable || b is SiegeWorkshop || b is Observatory || b is Academy)
                {
                    militaryList.Add(b);
                }
            }

            if (militaryList.Count == 0)
            {
                ShowStatusMessage("⚠️ No military buildings constructed!");
            }
            else
            {
                lastMilitaryBuildingIndex = (lastMilitaryBuildingIndex + 1) % militaryList.Count;
                Building targetBuilding = militaryList[lastMilitaryBuildingIndex];

                if (SelectionManager.Instance != null) SelectionManager.Instance.SelectEntity(targetBuilding.gameObject);
                if (RTSCameraController.Instance != null) RTSCameraController.Instance.FocusOnPosition(targetBuilding.transform.position, true);

                string bName = targetBuilding.GetType().Name;
                ShowStatusMessage(UiText.Format("feedback.focus.building",UiText.Translate(bName),lastMilitaryBuildingIndex+1,militaryList.Count));
            }
        }
        // F3: Cycle Idle Workers
        else if (kb.f3Key.wasPressedThisFrame) CycleIdleWorkers(false);
        // N: build from anywhere (skipped when the player bound N to a command slot)
        else if (kb.nKey.wasPressedThisFrame && !GameSettings.IsCommandKey(Key.N)) SelectBuilder();
        // M: production strip (train without selecting a building)
        else if (kb.mKey.wasPressedThisFrame && !GameSettings.IsCommandKey(Key.M) && !SelectionManager.IsTypingInField) HudOverlay.ToggleProductionStrip();
        // F4: Cycle Camera Overview / Map Center
        else if (kb.f4Key.wasPressedThisFrame)
        {
            if (RTSCameraController.Instance != null)
            {
                RTSCameraController.Instance.FocusOnPosition(Vector3.zero, true);
                ShowStatusMessage("🗺️ Reset Camera to Map Center (F4)");
            }
        }
        // F5: Toggle AI Commander Panel
        else if (kb.f5Key.wasPressedThisFrame)
        {
            if (AiCommanderPanel.Instance != null)
            {
                AiCommanderPanel.Instance.TogglePanel();
                ShowStatusMessage("🤖 Toggled AI Commander Panel (F5)");
            }
        }
    }

    // ponytail: HUD text is rebuilt with string interpolation; throttling to 4 Hz cuts that garbage ~15x.
    // Per-field change detection if the profiler still shows HUD GC.
    private const float HudTextInterval = 0.25f;
    private float nextRibbonRefresh, nextCardRefresh;

    private void LateUpdate()
    {
        RefreshTacticalLens();
        UpdateCommandPanelVisibility();
        if (Time.unscaledTime >= nextRibbonRefresh)
        {
            nextRibbonRefresh = Time.unscaledTime + HudTextInterval;
            UpdateResourceRibbon();
        }
        UpdateSelectionCard();
        foreach (var (btn, blocked) in gatedButtons)
            if (btn != null) btn.interactable = blocked() == null;
    }

    private void Focus(GameObject go)
    {
        if (SelectionManager.Instance != null) SelectionManager.Instance.SelectEntity(go);
        if (RTSCameraController.Instance != null) RTSCameraController.Instance.FocusOnPosition(go.transform.position, true);
    }

    /// <summary>F3 and the idle-worker chip: the next idle worker; <paramref name="all"/> selects every idle worker.</summary>
    public void CycleIdleWorkers(bool all)
    {
        var idle = new List<Unit>();
        foreach (var u in FogOfWarManager.RegisteredUnits) if (IsIdleWorker(u, LocalTeam)) idle.Add(u);
        if (idle.Count == 0) { ShowStatusMessage("✅ No idle workers!"); return; }
        if (all)
        {
            if (SelectionManager.Instance != null) SelectionManager.Instance.SelectUnits(idle);
            ShowStatusMessage(UiText.Format("feedback.focus.workers", idle.Count));
            return;
        }
        lastIdleWorkerIndex = (lastIdleWorkerIndex + 1) % idle.Count;
        Focus(idle[lastIdleWorkerIndex].gameObject);
        ShowStatusMessage(UiText.Format("feedback.focus.worker", lastIdleWorkerIndex + 1, idle.Count));
    }

    private static bool IsIdleProducer(Building b, string team) =>
        b != null && !b.IsDestroyed && !b.IsUnderConstruction && b.QueueCount == 0
        && string.Equals(b.teamId, team, System.StringComparison.OrdinalIgnoreCase)
        && (GameData.GetBuilding(b.buildingType).produces?.Length ?? 0) > 0;

    public static IEnumerable<UnitType> ProducibleTypes(string team)
    {
        var seen = new HashSet<UnitType>();
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || b.IsUnderConstruction || !string.Equals(b.teamId, team, System.StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var n in GameData.GetBuilding(b.buildingType).produces ?? System.Array.Empty<string>())
                if (System.Enum.TryParse(n, out UnitType t) && seen.Add(t)) yield return t;
        }
    }

    /// <summary>Production strip: queues up to count units, each at the emptiest own building that can train the type.</summary>
    public void QuickTrain(UnitType type, int count)
    {
        int done = 0;
        string refusal = null;
        for (; done < count; done++)
        {
            Building best = null;
            foreach (var b in FogOfWarManager.RegisteredBuildings)
            {
                if (b == null || b.IsDestroyed || b.IsUnderConstruction || !string.Equals(b.teamId, LocalTeam, System.StringComparison.OrdinalIgnoreCase)) continue;
                if (!b.Produces(type)) continue;
                if (!b.CanTrain(type, out string why)) { refusal ??= why; continue; }
                if (best == null || b.QueueCount < best.QueueCount) best = b;
            }
            if (best == null || !best.TrainUnit(type)) break;
        }
        if (done > 0) ShowStatusMessage(UiText.Format("feedback.quick.train", GetUnitTitle(type), done));
        else { refusal ??= UiText.Format("feedback.quick.none", GetUnitTitle(type)); FlashShortfall(refusal); ShowStatusMessage(refusal); }
    }

    private int lastIdleProducerIndex = -1;

    /// <summary>The idle-production chip: the next finished building that can train and has an empty queue.</summary>
    public void CycleIdleProducers()
    {
        var idle = new List<Building>();
        foreach (var b in FogOfWarManager.RegisteredBuildings) if (IsIdleProducer(b, LocalTeam)) idle.Add(b);
        if (idle.Count == 0) return;
        lastIdleProducerIndex = (lastIdleProducerIndex + 1) % idle.Count;
        Focus(idle[lastIdleProducerIndex].gameObject);
        ShowStatusMessage(UiText.Format("feedback.focus.building", UiText.Translate(idle[lastIdleProducerIndex].GetType().Name),
            lastIdleProducerIndex + 1, idle.Count));
    }

    /// <summary>Build from anywhere: selects the idle worker nearest the camera (any worker when none is idle), so the
    /// build buttons and their keys are one press away. The camera stays where the player is looking.</summary>
    public void SelectBuilder()
    {
        var sm = SelectionManager.Instance;
        if (sm == null) return;
        foreach (var u in sm.SelectedUnits) if (u is WorkerUnit && !u.IsDead) { ShowStatusMessage(UiText.Format("feedback.builder")); return; }
        Vector3 at = RTSCameraController.Instance != null ? RTSCameraController.Instance.transform.position : Vector3.zero;
        Unit best = null;
        float bestScore = float.MaxValue;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || !(u is WorkerUnit) || !string.Equals(u.teamId, LocalTeam, System.StringComparison.OrdinalIgnoreCase)) continue;
            Vector3 d = u.transform.position - at;
            float score = d.x * d.x + d.z * d.z + (u.state == UnitState.Idle ? 0f : 1e6f); // any idle worker beats a busy one
            if (score < bestScore) { bestScore = score; best = u; }
        }
        if (best == null) { ShowStatusMessage(UiText.Format("feedback.builder.none")); return; }
        sm.SelectEntity(best.gameObject);
        ShowStatusMessage(UiText.Format("feedback.builder"));
    }

    private static bool IsIdleWorker(Unit u, string team) =>
        u != null && !u.IsDead && (u is WorkerUnit || u.unitType == UnitType.Worker) && u.state == UnitState.Idle
        && (string.IsNullOrEmpty(u.teamId) || string.Equals(u.teamId, team, System.StringComparison.OrdinalIgnoreCase));

    private int toastAge = -1, toastTechs, toastBuildings;
    private readonly HashSet<Building> finishedSeen = new HashSet<Building>();
    private bool toastStorm;

    /// <summary>Toasts from local state changes, so host and client get the same ones; the first call only records a baseline.</summary>
    private void PollToasts(TeamEconomyData eco)
    {
        int techs = 0;
        foreach (var t in GameData.Technologies) if (!t.IsAge && eco.HasResearched(t.key)) techs++;
        int buildings = 0;
        Vector3? newest = null; // where the newly finished building stands: the toast and Space lead there
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b != null && !b.IsUnderConstruction && string.Equals(b.teamId, LocalTeam, System.StringComparison.OrdinalIgnoreCase))
            {
                buildings++;
                if (finishedSeen.Add(b)) newest = b.transform.position;
            }
        var wm = WeatherManager.Instance;
        bool storm = wm != null && !wm.IsTransitioning && wm.currentWeather == WeatherType.Storm;

        if (toastAge >= 0)
        {
            if (eco.currentAge > toastAge) HudOverlay.Toast(UiText.Format("feedback.age",eco.currentAge));
            if (techs > toastTechs) HudOverlay.Toast("Technology researched");
            if (buildings > toastBuildings) HudOverlay.Toast("Building finished", newest);
            if (storm && !toastStorm) HudOverlay.Toast("Storm over the Contested Center");
        }
        toastAge = eco.currentAge; toastTechs = techs; toastBuildings = buildings; toastStorm = storm;
    }

    int lastPop = -1;
    Color popRest;

    // Names the resource in a refusal ("needs 40 wood") and flashes that counter; a cost refusal without a name flashes all three.
    private void FlashShortfall(string reason)
    {
        string r = reason.ToLowerInvariant();
        bool cost = r.Contains("needs") || r.Contains("afford") || r.Contains("resource");
        bool food = r.Contains("food"), wood = r.Contains("wood"), gold = r.Contains("gold");
        if (r.Contains("population")) popText?.GetComponent<ResourceCounterTween>()?.Shortfall();
        if (!cost && !food && !wood && !gold) return;
        if (!food && !wood && !gold) food = wood = gold = true;
        if (food) foodText?.GetComponent<ResourceCounterTween>()?.Shortfall();
        if (wood) woodText?.GetComponent<ResourceCounterTween>()?.Shortfall();
        if (gold) goldText?.GetComponent<ResourceCounterTween>()?.Shortfall();
    }

    static void Count(TMP_Text t, int v)
    {
        if (t == null) return;
        var c = t.GetComponent<ResourceCounterTween>();
        if (c == null) c = t.gameObject.AddComponent<ResourceCounterTween>();
        c.Set(v);
    }

    public void UpdateResourceRibbon()
    {
        var eco = PlayerEconomy.Instance.GetEconomy(LocalTeam);
        PollToasts(eco);

        Count(foodText, eco.food);
        Count(woodText, eco.wood);
        Count(goldText, eco.gold);
        if (essenceText != null) essenceText.text = $"{eco.numberEssence}/{GameData.Constants.essenceStorageCap}";
        if (popText != null)
        {
            if (lastPop < 0) popRest = popText.color;
            int pop = eco.currentPopulation * 1000 + eco.maxPopulation;
            if (lastPop >= 0 && pop != lastPop)
            {
                var c = popText.GetComponent<ResourceCounterTween>();
                if (c == null) c = popText.gameObject.AddComponent<ResourceCounterTween>();
                c.Pulse();
            }
            lastPop = pop;
            popText.text = $"{eco.currentPopulation}/{eco.maxPopulation}";
            popText.color = eco.currentPopulation >= eco.maxPopulation ? new Color(1f, 0.35f, 0.3f)
                : eco.currentPopulation >= eco.maxPopulation - 2 ? new Color(1f, 0.85f, 0.3f) : popRest;
        }
        int idleWorkers = 0, idleProducers = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits) if (IsIdleWorker(u, LocalTeam)) idleWorkers++;
        foreach (var b in FogOfWarManager.RegisteredBuildings) if (IsIdleProducer(b, LocalTeam)) idleProducers++;
        HudOverlay.SetQuickCounts(idleWorkers, idleProducers);
        if (ageText != null)
        {
            ageText.text = UiText.Format("age.number",eco.currentAge);
            foreach (var t in GameData.Technologies)
                if (t.IsAge && t.age == eco.currentAge) ageText.text = UiText.Translate(t.name).Replace(" — ", "\n");
        }
        if (ageIcon != null) ageIcon.sprite = UiTheme.Icon("Age_" + eco.currentAge);
        if (weatherIcon != null)
        {
            var wm = WeatherManager.Instance;
            weatherIcon.sprite = UiTheme.Icon("Weather_" + (wm == null || wm.IsTransitioning ? WeatherType.Clear : wm.currentWeather));
        }
        if (weatherText != null)
        {
            weatherText.text = (WeatherManager.Instance != null)
                ? WeatherManager.Instance.GetWeatherDisplayBadge()
                : UiText.Translate("Weather: Clear (1.0x)");
        }
        if (networkStatusText != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.offline)
        {
            bool host = RTSNetworkManager.Instance.IsHostAuthority;
            float ping = FusionSession.Instance != null ? FusionSession.Instance.PeerPingMs() : -1f;
            bool linked = host ? RTSNetworkManager.Instance.isClientConnected : ClientNetworkSync.Instance != null && ClientNetworkSync.Instance.isConnectedToHost;
            string room = RTSNetworkManager.Instance.roomName;
            if (!linked || ping < 0f)
            {
                networkStatusText.text = host ? UiText.Format("network.waiting",room) : UiText.Translate("Bağlantı yok");
                networkStatusText.color = host ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.35f, 0.35f);
            }
            else
            {
                networkStatusText.text = $"{(host ? "HOST " : "")}{room} | {ping:F0} ms";
                networkStatusText.color = ping < 80f ? new Color(0.4f, 1f, 0.5f) : ping < 160f ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.45f, 0.35f);
            }
        }
        else if (networkStatusText != null && RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.offline)
        {
            networkStatusText.text = TrainingFlow.Selected != TrainingFlow.Lesson.None ? UiText.Translate("TRAINING") : "";
            networkStatusText.color = UiTheme.GoldText;
        }
        if (networkStatusText != null)
        {
            var chip = networkStatusText.transform.parent != null ? networkStatusText.transform.parent.parent : null; // text → viewport → chip
            if (chip != null && chip.name.EndsWith("_Chip")) chip.gameObject.SetActive(networkStatusText.text.Length > 0);
        }
    }

    private object lastSelectedTarget = null;
    private int lastSelectionVersion;
    private int lastAge;
    private GameData.TechDef shownResearch;
    private int shownQueueCount;
    private int shownGarrisonCount;
    private bool shownHoldGround;

    private void UpdateSelectionCard()
    {
        if (SelectionManager.Instance == null) return;

        int unitCount = SelectionManager.Instance.SelectedUnits.Count;
        Building building = SelectionManager.Instance.SelectedBuilding;
        ResourceNode resNode = SelectionManager.Instance.SelectedResourceNode;
        Unit enemyUnit = SelectionManager.Instance.SelectedEnemyUnit;
        ArithmeticObelisk obelisk = SelectionManager.Instance.SelectedObelisk;

        object currentTarget = null;
        if (unitCount == 1) currentTarget = SelectionManager.Instance.SelectedUnits[0];
        else if (unitCount > 1) currentTarget = SelectionManager.Instance.SelectedUnits;
        else if (building != null) currentTarget = building;
        else if (resNode != null) currentTarget = resNode;
        else if (enemyUnit != null) currentTarget = enemyUnit;
        else if (obelisk != null) currentTarget = obelisk;

        string portrait = currentTarget is Unit pu ? "Unit_" + pu.unitType : currentTarget is Building pb ? "Bld_" + pb.buildingType : null;
        if (currentTarget is Building academy && academy.teamId == LocalTeam && academy.buildingType == BuildingType.Academy
            && PlayerEconomy.Instance != null && PlayerEconomy.Instance.GetEconomy(academy.teamId).currentAge >= 2) portrait += "_Age2";
        SetPortrait(portrait,
            currentTarget is Unit ownerUnit ? ownerUnit.teamId : currentTarget is Building ownerBuilding ? ownerBuilding.teamId : null);

        int version = SelectionManager.Instance.SelectionVersion;
        int age = PlayerEconomy.Instance.GetEconomy(LocalTeam).currentAge;
        bool selectionChanged = currentTarget != lastSelectedTarget || version != lastSelectionVersion || age != lastAge;
        if (!selectionChanged && Time.unscaledTime < nextCardRefresh) return;
        nextCardRefresh = Time.unscaledTime + HudTextInterval;
        lastSelectedTarget = currentTarget;
        lastSelectionVersion = version;
        lastAge = age;

        if (unitCount == 1)
        {
            var u = SelectionManager.Instance.SelectedUnits[0];
            ShowSingleUnit(u, selectionChanged);
        }
        else if (unitCount > 1)
        {
            ShowMultiUnit(SelectionManager.Instance.SelectedUnits, selectionChanged);
        }
        else if (building != null)
        {
            ShowBuilding(building, selectionChanged);
        }
        else if (resNode != null)
        {
            ShowResourceNode(resNode, selectionChanged);
        }
        else if (enemyUnit != null)
        {
            ShowEnemyUnit(enemyUnit, selectionChanged);
        }
        else if (obelisk != null)
        {
            ShowObelisk(obelisk, selectionChanged);
        }
        else
        {
            ShowEmptySelection(selectionChanged);
        }
    }

    private void SetPortrait(string icon,string team)
    {
        if (portraitImage == null) return;
        var sprite = icon != null ? UiTheme.Icon(icon + "_" + TeamColors.Variant(team)) ?? UiTheme.Icon(icon) : null;
        bool visible = sprite != null;
        if (portraitImage.sprite == sprite && portraitImage.transform.parent.gameObject.activeSelf == visible) return;
        portraitImage.transform.parent.gameObject.SetActive(visible);
        foreach (var text in new[] { selectionTitleText, selectionSubtitleText })
        {
            if (text == null || text.GetComponent<HudTextReveal>() == null) continue;
            var box = (RectTransform)text.transform.parent;
            box.anchorMax = new Vector2(visible ? .67f : .95f, box.anchorMax.y);
        }
        portraitImage.sprite = sprite;
        portraitImage.enabled = sprite != null;
    }

    private void ShowObelisk(ArithmeticObelisk o, bool selectionChanged)
    {
        if (o == null) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = "Number Obelisk";
        if (selectionSubtitleText != null) selectionSubtitleText.text = "Ancient Mathematical Relic (Center Zone)";
        UpdateHealthBar(1000, 1000);

        if (combatStatsText != null) combatStatsText.text = "Contested Relic Structure";
        if (arithmeticValueText != null) arithmeticValueText.text = UiText.Format("resource.obelisk",GameData.Constants.obeliskEssenceAmount,GameData.Constants.obeliskEssenceIntervalSeconds);

        SetStatus("Select workers and right-click the Obelisk to harvest");
        if (selectionChanged) ClearCommandGrid();
    }

    private void ShowSingleUnit(Unit u, bool selectionChanged)
    {
        if (u == null || u.IsDead) { ShowEmptySelection(selectionChanged); return; }
        selectionChanged |= shownHoldGround != u.holdGround;
        shownHoldGround = u.holdGround;

        if (selectionTitleText != null) selectionTitleText.text = $"{GetUnitTitle(u.unitType)}";
        if (selectionSubtitleText != null)
        {
            string matchups = Matchups(u.unitType);
            selectionSubtitleText.text = matchups.Length > 0 ? matchups : UiText.Format("unit.speed",GetUnitTitle(u.unitType),u.moveSpeed);
        }

        UpdateHealthBar(u.currentHealth, u.maxHealth);

        if (combatStatsText != null)
        {
            combatStatsText.text = UiText.Format("unit.stats",u.attackDamage,u.armor,u.moveSpeed,u.attackRange);
        }

        if (arithmeticValueText != null)
        {
            if (u is WorkerUnit worker)
            {
                arithmeticValueText.text = (worker.carriedAmount > 0)
                    ? UiText.Format("unit.backpack",worker.carriedAmount,worker.CarryCapacity,UiText.Translate(worker.carriedResourceType.ToString()))
                    : "";
            }
            else
            {
                float valMult = GameData.ValueMultiplier(u.unitValue);
                arithmeticValueText.text = UiText.Format("unit.value",u.unitValue,valMult);
            }
        }

        SetStatus(UiText.Format("unit.order",UiText.Translate(u.unitState.ToString())));

        if (selectionChanged)
        {
            RebuildCommandsForUnit(u);
        }
        if (u.unitType == UnitType.NumericAdept && u.teamId == LocalTeam) RefreshOperationButtons(u);
    }

    private void ShowMultiUnit(IReadOnlyList<Unit> units, bool selectionChanged)
    {
        int workerCount = 0;
        int spearmanCount = 0;
        int archerCount = 0;
        int cavalryCount = 0;
        int siegeCount = 0;
        int adeptCount = 0;
        float totalHP = 0;
        float maxHP = 0;

        foreach (var u in units)
        {
            if (u != null)
            {
                totalHP += u.currentHealth;
                maxHP += u.maxHealth;
                if (u is WorkerUnit) workerCount++;
                else if (u.unitType == UnitType.Spearman) spearmanCount++;
                else if (u.unitType == UnitType.Archer) archerCount++;
                else if (u.unitType == UnitType.Cavalry) cavalryCount++;
                else if (u.unitType == UnitType.Siege) siegeCount++;
                else if (u.unitType == UnitType.NumericAdept) adeptCount++;
            }
        }

        if (selectionTitleText != null) selectionTitleText.text = UiText.Format("group.title",units.Count);

        List<string> parts = new List<string>();
        if (workerCount > 0) parts.Add($"{workerCount} {GetUnitTitle(UnitType.Worker)}");
        if (spearmanCount > 0) parts.Add($"{spearmanCount} {GetUnitTitle(UnitType.Spearman)}");
        if (archerCount > 0) parts.Add($"{archerCount} {GetUnitTitle(UnitType.Archer)}");
        if (cavalryCount > 0) parts.Add($"{cavalryCount} {GetUnitTitle(UnitType.Cavalry)}");
        if (siegeCount > 0) parts.Add($"{siegeCount} {GetUnitTitle(UnitType.Siege)}");
        if (adeptCount > 0) parts.Add($"{adeptCount} {GetUnitTitle(UnitType.NumericAdept)}");
        if (parts.Count == 0) parts.Add(UiText.Format("group.units",units.Count));

        if (selectionSubtitleText != null) selectionSubtitleText.text = string.Join(" • ", parts);

        UpdateHealthBar(totalHP, maxHP);

        string formStr = (SelectionManager.Instance != null) ? SelectionManager.Instance.currentFormation.ToString() : "Line";
        foreach (var (f, btn) in formationButtons)
            if (btn != null) btn.targetGraphic.color = f.ToString() == formStr ? UiTheme.Gold : UiTheme.ButtonWood;
        if (combatStatsText != null) combatStatsText.text = UiText.Format("group.formation",units.Count,UiText.Translate(formStr));
        if (arithmeticValueText != null) arithmeticValueText.text = workerCount == units.Count
            ? "" : UiText.Format("group.might", ObeliskProofManager.SelectedValueSum(units, LocalTeam));
        SetStatus("");

        if (selectionChanged)
        {
            RebuildCommandsForGroup(units, workerCount, units.Count - workerCount);
        }
        if (commandCaster != null) RefreshOperationButtons(commandCaster);
    }

    private static string QueueText(Building b)
    {
        if (b.QueueCount == 0) return UiText.Translate("Queue: empty");
        float left = b.TrainSecondsLeft;
        string head = b.TrainingUnit.HasValue ? UiText.Translate(Nice(b.TrainingUnit.Value)) : UiText.Translate("Unit");
        string time = left >= 0f ? UiText.Format("queue.time",Mathf.CeilToInt(left)) : "";
        return UiText.Format("building.queue",b.QueueCount,head,time);
    }

    private void ShowBuilding(Building b, bool selectionChanged)
    {
        if (b == null || b.IsDestroyed) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = $"{UiText.Translate(Nice(b.buildingType))}";
        if (selectionSubtitleText != null) selectionSubtitleText.text = UiText.Format("building.armor",b.armor);

        UpdateHealthBar(b.currentHealth, b.maxHealth);

        // Zero-cost starting buildings and an empty queue say nothing; the health bar already shows integrity.
        if (combatStatsText != null) combatStatsText.text = b.cost.food + b.cost.wood + b.cost.gold > 0 ? UiText.Format("building.cost",b.cost.wood,b.cost.gold) : "";
        if (arithmeticValueText != null) arithmeticValueText.text = b.QueueCount > 0 ? QueueText(b) : "";
        if (b is Academy ac && ac.CurrentResearch != shownResearch)
        {
            shownResearch = ac.CurrentResearch;
            lastSelectedTarget = null; // rebuild the buttons next frame when research starts or finishes
        }
        if (b.teamId == LocalTeam && b.QueueCount != shownQueueCount)
        {
            shownQueueCount = b.QueueCount;
            lastSelectedTarget = null; // "Cancel Last" appears/disappears and its count stays current
        }
        if (b is TownCenter tc && tc.GarrisonCount != shownGarrisonCount)
        {
            shownGarrisonCount = tc.GarrisonCount;
            lastSelectedTarget = null; // Refresh Unload when host replication changes the garrison.
        }

        if (b.teamId != LocalTeam)
            SetStatus("Hostile stronghold (View Only)");
        else if (b.IsUnderConstruction)
            SetStatus(UiText.Format("building.progress",b.ConstructionProgress*100f));
        else if (b is Academy acad && acad.CurrentResearch != null)
            SetStatus(UiText.Format("building.research",UiText.Translate(acad.CurrentResearch.name),acad.ResearchProgress*100f,acad.ResearchQueueCount));
        else if (b.IsTraining)
            SetStatus(QueueText(b));
        else
            SetStatus("");

        if (selectionChanged)
        {
            if (b.teamId == LocalTeam)
            {
                RebuildCommandsForBuilding(b);
            }
            else
            {
                if (selectionSubtitleText != null) selectionSubtitleText.text = UiText.Format("building.hostile",b.teamId);
                ClearCommandGrid();
            }
        }
    }

    private void ShowResourceNode(ResourceNode r, bool selectionChanged)
    {
        if (r == null) { ShowEmptySelection(selectionChanged); return; }
        var fog = FogOfWarManager.Instance;
        int known = fog != null ? fog.KnownStock(fog.localPlayerTeam, r) : r.amountRemaining;
        if (known <= 0) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = UiText.Format("resource.deposit",UiText.Translate(r.resourceType.ToString()));
        if (selectionSubtitleText != null) selectionSubtitleText.text = "Natural Resource Node";

        UpdateHealthBar(known, r.maxAmount);
        if (healthStatsText != null) healthStatsText.text = ""; // the stock line below says it; "800 / 800 HP" was wrong for a deposit

        string stockKey = fog != null && !fog.IsTileVisible(fog.localPlayerTeam, r.transform.position)
            ? "resource.lastseen" : "resource.remaining";
        if (combatStatsText != null) combatStatsText.text = UiText.Format(stockKey, known);
        if (arithmeticValueText != null) arithmeticValueText.text = "";
        SetStatus("");

        if (selectionChanged)
        {
            ClearCommandGrid();
        }
    }

    private void ShowEnemyUnit(Unit e, bool selectionChanged)
    {
        if (e == null || e.IsDead) { ShowEmptySelection(selectionChanged); return; }

        if (selectionTitleText != null) selectionTitleText.text = UiText.Format("enemy.title",GetUnitTitle(e.unitType),TeamColors.PlayerLabel(e.teamId));
        if (selectionSubtitleText != null)
        {
            // The unit type is visible, so its counters are public knowledge (units.json), not hidden state.
            string matchups = Matchups(e.unitType);
            selectionSubtitleText.text = matchups.Length > 0 ? matchups : UiText.Format("enemy.type",GetUnitTitle(e.unitType));
        }

        UpdateHealthBar(e.currentHealth, e.maxHealth);

        if (combatStatsText != null) combatStatsText.text = UiText.Format("unit.stats",e.attackDamage,e.armor,e.moveSpeed,e.attackRange);

        bool isRevealed = e.isValueRevealed;
        if (isRevealed)
        {
            float eValMult = GameData.ValueMultiplier(e.unitValue);
            if (arithmeticValueText != null) arithmeticValueText.text = UiText.Format("enemy.value",e.unitValue,eValMult);
        }
        else
        {
            if (arithmeticValueText != null) arithmeticValueText.text = UiText.Translate("ENEMY VALUE: [V: ?] (Unmeasured)");
        }

        SetStatus("");

        if (selectionChanged)
        {
            ClearCommandGrid();
        }
    }

    private void ShowEmptySelection(bool selectionChanged = false)
    {
        if (selectionTitleText != null) selectionTitleText.text = UiText.Translate("No Unit Selected");
        if (selectionSubtitleText != null) selectionSubtitleText.text = UiText.Translate("Click or drag to command units");
        UpdateHealthBar(0, 0);
        if (combatStatsText != null) combatStatsText.text = "";
        if (arithmeticValueText != null) arithmeticValueText.text = "";
        SetStatus("");

        if (selectionChanged)
        {
            ClearCommandGrid();
        }
    }

    private void UpdateHealthBar(float current, float max)
    {
        if (healthSlider != null)
        {
            healthSlider.gameObject.SetActive(max > 0);
            healthSlider.maxValue = Mathf.Max(1f, max);
            healthSlider.value = current;
        }
        if (healthStatsText != null)
        {
            healthStatsText.text = (max > 0) ? $"{current:F0} / {max:F0} HP" : "";
        }
        if (healthFillImage != null && max > 0)
        {
            float ratio = current / max;
            healthFillImage.color = (ratio > 0.5f) ? new Color(0.18f, 0.85f, 0.28f) : (ratio > 0.25f ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.25f, 0.25f));
        }
    }

    public string GetUnitTitle(UnitType t) => UiText.Translate(Nice(GameData.GetUnit(t).name));

    // ── Command Grid Actions ────────────────────────────────────────────────

    private void ClearCommandGrid()
    {
        if (pendingOp != null) EndTargeting("Operation cancelled: selection changed.");
        HudOverlay.HideTip();
        foreach (var btn in commandButtons)
        {
            if (btn != null) { btn.SetActive(false); Destroy(btn); }
        }
        commandButtons.Clear();
        gatedButtons.Clear();
        opButtons.Clear();
        opParamText = null;
        paramButtons.Clear();
        commandShortcuts.Clear();
        commandCaster = null;
        casterLabel = null;
        var scroll = commandGridContainer != null ? commandGridContainer.GetComponentInParent<ScrollRect>() : null;
        if (scroll != null) scroll.verticalNormalizedPosition = 1f;
    }

    private void ArrangeCommonCommands()
    {
        int slot = 0;
        foreach (var item in new[] { ("⏹️", "Stop", Key.Z), ("⚔️", "Attack", Key.X), ("🛡️", "Hold", Key.C) })
        {
            var go = commandButtons.Find(b => b != null && b.name == "CmdBtn_" + item.Item1);
            var btn = go != null ? go.GetComponent<Button>() : CreateGridButton(item.Item2, item.Item1, null,
                () => "Not available for this selection");
            btn.transform.SetSiblingIndex(slot++);
            BindShortcut(btn, item.Item3);
        }
    }

    private void RebuildCommandsForUnit(Unit u)
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        if (u is WorkerUnit worker)
        {
            CreateGridButton("Gather Nearest", "🌾", () =>
            {
                string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
                ResourceNode[] nodes = FindObjectsByType<ResourceNode>();
                ResourceNode nearest = null;
                float minDist = float.MaxValue;
                foreach (var node in nodes)
                {
                    if (node == null || node.IsDepleted) continue;

                    // Skip unexplored nodes hidden in black fog
                    if (FogOfWarManager.Instance != null)
                    {
                        FogState fs = FogOfWarManager.Instance.GetTileStateAtWorldPos(localTeam, node.transform.position);
                        if (fs == FogState.Unexplored) continue;
                    }

                    float dist = Vector3.Distance(worker.transform.position, node.transform.position);
                    if (dist < minDist)
                    {
                        minDist = dist;
                        nearest = node;
                    }
                }

                if (nearest != null)
                {
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestGatherAuthoritative(localTeam, worker.unitId, nearest.name);
                    }
                    else
                    {
                        worker.CommandGather(nearest);
                    }
                    ShowStatusMessage(UiText.Format("feedback.gather",UiText.Translate(nearest.resourceType.ToString())));
                }
                else
                {
                    ShowStatusMessage("❌ No discovered resource nodes nearby. Scout the fog first!");
                }
            });

            CreateGridButton("Harvest Obelisk", "🏛️", () =>
            {
                ArithmeticObelisk obelisk = FindAnyObjectByType<ArithmeticObelisk>();
                if (obelisk != null)
                {
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestHarvestObeliskAuthoritative(worker.teamId, worker.unitId, obelisk.name);
                    }
                    else
                    {
                        worker.CommandHarvestObelisk(obelisk);
                    }
                    ShowStatusMessage("🏛️ Moving to harvest Number Obelisk...");
                }
                else
                {
                    ShowStatusMessage("❌ No Number Obelisk found in area!");
                }
            });

            CreateGridButton("Drop Load\n(Return)", "📦", () =>
            {
                if (worker.carriedAmount > 0)
                {
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestDropOffAuthoritative(worker.teamId, worker.unitId);
                    }
                    else
                    {
                        worker.CommandDropOff();
                    }
                    ShowStatusMessage(UiText.Format("feedback.drop",worker.carriedAmount,UiText.Translate(worker.carriedResourceType.ToString())));
                }
                else
                {
                    ShowStatusMessage("ℹ️ Backpack is empty.");
                }
            });

            AddBuildButtons(worker);
        }
        else
        {
            CreateGridButton("Attack Hostile", "⚔️", () =>
            {
                Unit[] allUnits = FindObjectsByType<Unit>();
                Unit nearestEnemy = null;
                float minEnemyDist = float.MaxValue;
                foreach (var candidate in allUnits)
                {
                    if (candidate != null && candidate.teamId != u.teamId && !candidate.IsDead && u.CanSee(candidate))
                    {
                        float d = Vector3.Distance(u.transform.position, candidate.transform.position);
                        if (d < minEnemyDist)
                        {
                            minEnemyDist = d;
                            nearestEnemy = candidate;
                        }
                    }
                }

                if (nearestEnemy != null)
                {
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestAttackUnitAuthoritative(u.teamId, u.unitId, nearestEnemy.unitId);
                    }
                    else
                    {
                        u.Attack(nearestEnemy);
                    }
                    ShowStatusMessage(UiText.Format("feedback.attack",GetUnitTitle(nearestEnemy.unitType)));
                }
                else
                {
                    ShowStatusMessage("🛡️ No hostiles found in the area.");
                }
            });

            TMP_Text holdText = null;
            holdText = CreateGridButton(u.holdGround ? "Release Ground" : "Hold Ground", "🛡️", () =>
            {
                bool hold = !u.holdGround;
                IssueStop(u, hold);
                holdText.text = hold ? "Release Ground" : "Hold Ground";
                ShowStatusMessage(hold ? "🛡️ Unit holding defensive ground." : "⚔️ Unit free to pursue.");
            }).GetComponentInChildren<TMP_Text>();

            if (u.unitType == UnitType.NumericAdept && u.teamId == LocalTeam) AddOperationButtons(u);
        }

        CreateGridButton("Stop Order", "⏹️", () =>
        {
            IssueStop(u);
            ShowStatusMessage("⏹️ Unit halted. Awaiting orders.");
        });
        ArrangeCommonCommands();
        if (commandCaster != null) RefreshOperationButtons(commandCaster);
    }

    private void AddBuildButtons(WorkerUnit worker)
    {
        // Keys follow enum order (stable muscle memory); economy/defense buttons come first so they fit the first screen.
        var keyOf = new Dictionary<BuildingType, Key>();
        int buildIndex = 0;
        foreach (BuildingType bt in System.Enum.GetValues(typeof(BuildingType)))
            if (!GameData.GetBuilding(bt).isStartingBuilding)
                keyOf[bt] = buildIndex < BuildKeys.Length ? BuildKeys[buildIndex++] : Key.None;
        var order = new List<BuildingType> { BuildingType.House, BuildingType.GatheringCamp, BuildingType.Farm, BuildingType.Tower, BuildingType.Wall };
        foreach (var bt in keyOf.Keys) if (!order.Contains(bt)) order.Add(bt);
        foreach (BuildingType bt in order)
        {
            if (!keyOf.ContainsKey(bt)) continue;
            var d = GameData.GetBuilding(bt);
            var type = bt;
            string title = type switch { BuildingType.SiegeWorkshop => "Siege Shop", BuildingType.ArcheryRange => "Archery",
                BuildingType.GatheringCamp => "Gather Camp", _ => Nice(type) };
            CreateGridButton($"{UiText.Translate(title)}\n{GameData.FormatCost(d.cost)}", "🏗️", () =>
            {
                if (BuildingPlacementManager.Instance != null) BuildingPlacementManager.Instance.StartPlacement(type, worker);
            }, () => BuildingPlacementManager.CanStartBuilding(type, worker.teamId, out string why) ? null : why, "Bld_" + type,
                keyOf[type],
                UiText.Describe(type.ToString(), d.description) + "\n" + UiText.Format("tip.build.time", d.buildTime));
        }
    }

    private static void IssueStop(Unit u, bool? holdGround = null)
    {
        OrderQueue.Cancel(u);
        // Give immediate toggle feedback; the next snapshot confirms the host's stance.
        if (holdGround.HasValue) u.holdGround = holdGround.Value;
        if (NetworkedActionRequest.Instance != null)
            NetworkedActionRequest.Instance.RequestStopAuthoritative(u.teamId, u.unitId, holdGround);
        else
            u.Stop();
    }

    private void RebuildCommandsForGroup(IReadOnlyList<Unit> units, int workerCount, int militaryCount)
    {
        ClearCommandGrid();
        if (commandGridContainer == null) return;

        var adepts = new List<Unit>();
        foreach (var unit in units)
            if (unit != null && !unit.IsDead && unit.unitType == UnitType.NumericAdept && unit.teamId == LocalTeam) adepts.Add(unit);
        if (adepts.Count > 0)
        {
            AddOperationButtons(adepts[0]);
            TMP_Text casterText = null;
            casterText = CreateGridButton("Caster", "Caster", () =>
            {
                int next = (adepts.IndexOf(commandCaster) + 1) % adepts.Count;
                if (pendingOp != null) EndTargeting("Operation cancelled: caster changed.");
                commandCaster = adepts[next];
                casterIndex = next;
                casterText.text = UiText.Format("op.caster",next+1,adepts.Count,"V: " + commandCaster.unitValue);
                ShowStatusMessage(UiText.Format("op.caster.hint",CasterIdentity(commandCaster)));
            }).transform.Find("Label").GetComponent<TMP_Text>();
            casterLabel = casterText; casterIndex = 0; casterCount = adepts.Count;
            casterText.text = UiText.Format("op.caster",1,adepts.Count,"V: " + commandCaster.unitValue);
        }

        // If workers are present in group
        if (workerCount > 0)
        {
            CreateGridButton("Gather Nearest\n(Workers)", "🌾", () =>
            {
                string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
                ResourceNode[] nodes = FindObjectsByType<ResourceNode>();
                int assigned = 0;
                foreach (var u in units)
                {
                    if (u is WorkerUnit worker && !worker.IsDead)
                    {
                        ResourceNode nearest = null;
                        float minDist = float.MaxValue;
                        foreach (var node in nodes)
                        {
                            if (node == null || node.IsDepleted) continue;
                            if (FogOfWarManager.Instance != null)
                            {
                                FogState fs = FogOfWarManager.Instance.GetTileStateAtWorldPos(localTeam, node.transform.position);
                                if (fs == FogState.Unexplored) continue;
                            }
                            float dist = Vector3.Distance(worker.transform.position, node.transform.position);
                            if (dist < minDist) { minDist = dist; nearest = node; }
                        }
                        if (nearest != null)
                        {
                            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                NetworkedActionRequest.Instance?.RequestGatherAuthoritative(worker.teamId, worker.unitId, nearest.name);
                            }
                            else
                            {
                                worker.CommandGather(nearest);
                            }
                            assigned++;
                        }
                    }
                }
                ShowStatusMessage(UiText.Format("feedback.gather.group",assigned));
            });

            CreateGridButton("Harvest Obelisk\n(Workers)", "🏛️", () =>
            {
                ArithmeticObelisk obelisk = FindAnyObjectByType<ArithmeticObelisk>();
                if (obelisk != null)
                {
                    int count = 0;
                    foreach (var u in units)
                    {
                        if (u is WorkerUnit worker && !worker.IsDead)
                        {
                            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                NetworkedActionRequest.Instance?.RequestHarvestObeliskAuthoritative(worker.teamId, worker.unitId, obelisk.name);
                            }
                            else
                            {
                                worker.CommandHarvestObelisk(obelisk);
                            }
                            count++;
                        }
                    }
                    ShowStatusMessage(UiText.Format("feedback.obelisk.group",count));
                }
            });

            CreateGridButton("Drop Off\n(Return)", "📦", () =>
            {
                int count = 0;
                foreach (var u in units)
                {
                    if (u is WorkerUnit worker && !worker.IsDead && worker.carriedAmount > 0)
                    {
                        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                        {
                            NetworkedActionRequest.Instance?.RequestDropOffAuthoritative(worker.teamId, worker.unitId);
                        }
                        else
                        {
                            worker.CommandDropOff();
                        }
                        count++;
                    }
                }
                ShowStatusMessage(UiText.Format("feedback.drop.group",count));
            });
            // A worker group can build too: the first worker places it (quick access, 2026-11-12).
            foreach (var u in units)
                if (u is WorkerUnit builder && !builder.IsDead) { AddBuildButtons(builder); break; }
        }

        // If military units are present in group
        if (militaryCount > 0)
        {
            CreateGridButton("Charge Hostiles\n(Military)", "⚔️", () =>
            {
                string myTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
                Unit[] allUnits = FindObjectsByType<Unit>();
                Unit nearestEnemy = null;
                float minEnemyDist = float.MaxValue;
                Vector3 myAvgPos = Vector3.zero;
                int count = 0;
                foreach (var u in units)
                {
                    if (u != null && !(u is WorkerUnit)) { myAvgPos += u.transform.position; count++; }
                }
                if (count > 0) myAvgPos /= count;
                else myAvgPos = units[0].transform.position;

                foreach (var candidate in allUnits)
                {
                    if (candidate != null && candidate.teamId != myTeam && !candidate.IsDead && VisibilityService.IsEnemyVisible(myTeam, candidate.transform.position))
                    {
                        float d = Vector3.Distance(myAvgPos, candidate.transform.position);
                        if (d < minEnemyDist)
                        {
                            minEnemyDist = d;
                            nearestEnemy = candidate;
                        }
                    }
                }

                if (nearestEnemy != null)
                {
                    int ordered = 0;
                    foreach (var u in units)
                    {
                        if (u != null && !u.IsDead && !(u is WorkerUnit))
                        {
                            if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                NetworkedActionRequest.Instance?.RequestAttackUnitAuthoritative(u.teamId, u.unitId, nearestEnemy.unitId);
                            }
                            else
                            {
                                u.Attack(nearestEnemy);
                            }
                            ordered++;
                        }
                    }
                    ShowStatusMessage(UiText.Format("feedback.attack.group",ordered,GetUnitTitle(nearestEnemy.unitType)));
                }
                else
                {
                    ShowStatusMessage("🛡️ No hostiles found in area.");
                }
            });

            CreateGridButton("Hold Ground\n(Military)", "🛡️", () =>
            {
                foreach (var u in units)
                {
                    if (u != null && !(u is WorkerUnit))
                        IssueStop(u, true);
                }
                ShowStatusMessage("🛡️ Military formation holding defensive ground.");
            });
        }

        // Master Spec Section 22: Formation Commands
        formationButtons.Clear();
        foreach (var (f, label, icon, key) in new[] {
            (FormationType.Line, "Line Formation", "➖", Key.L), (FormationType.Box, "Box Formation", "🔲", Key.B),
            (FormationType.Battle, "Battle Order", "🐎", Key.K), (FormationType.Flank, "Flank Wings", "🦅", Key.F) })
            formationButtons.Add((f, CreateGridButton($"{UiText.Translate(label)}\n({GameSettings.CommandKeyLabel(GameSettings.CommandKey(key))})",
                icon, () => SelectionManager.Instance?.SetFormation(f), key: key, info: UiText.Translate("Right-drag on the ground sets the front and facing."))));

        CreateGridButton("Stop All\n(Halt)", "⏹️", () =>
        {
            foreach (var u in units)
            {
                if (u != null)
                {
                    OrderQueue.Cancel(u);
                    if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                    {
                        NetworkedActionRequest.Instance?.RequestStopAuthoritative(u.teamId, u.unitId);
                    }
                    else
                    {
                        u.Stop();
                    }
                }
            }
            ShowStatusMessage("⏹️ Entire selected group halted.");
        });
        ArrangeCommonCommands();
        int formationSlot = 3; // formations sit right under Stop/Attack/Hold instead of below the operation rows
        foreach (var (_, formationButton) in formationButtons) formationButton.transform.SetSiblingIndex(formationSlot++);
    }

    /// <summary>H1: a command's colour says what kind it is: orders steel, train/research bronze, build emerald, operations violet, demolish/cancel red.</summary>
    private static Color RoleTint(string icon, string iconSprite)
    {
        if (iconSprite != null && iconSprite.StartsWith("Unit_")) return UiTheme.ButtonBronze;
        if (iconSprite != null && iconSprite.StartsWith("Bld_")) return UiTheme.ButtonEmerald;
        if (iconSprite != null && iconSprite.StartsWith("Op_") || icon == "✨") return UiTheme.ButtonViolet;
        if (icon == "🔨" || icon == "❌" || icon == "↩️") return UiTheme.ButtonDanger;
        if (icon == "🔬") return UiTheme.ButtonBronze;
        return UiTheme.ButtonWood;
    }

    private static readonly System.Text.RegularExpressions.Regex costToken = new System.Text.RegularExpressions.Regex(@"(\d+)([FWG])\b");

    /// <summary>H1: cost amounts wear the same colour as that resource in the top bar (Food, Wood, Gold, Essence).</summary>
    private static string ColorCosts(string label) => costToken.Replace(label, m =>
        $"<color={(m.Groups[2].Value == "F" ? "#FFC38A" : m.Groups[2].Value == "W" ? "#B8E89A" : "#FFE08A")}>{m.Value}</color>");

    private readonly List<(Button btn, System.Func<string> blocked)> gatedButtons = new List<(Button, System.Func<string>)>();

    private string CasterIdentity(Unit unit) => GetUnitTitle(unit.unitType) + " V: " + unit.unitValue;

    /// <param name="blocked">Returns why the action cannot run now (null = allowed); disables the button and is shown on hover.</param>
    private Button CreateGridButton(string label, string icon, UnityEngine.Events.UnityAction onClick, System.Func<string> blocked = null,
        string iconSprite = null, Key key = Key.None, string info = null)
    {
        Button btn = UiTheme.Button(commandGridContainer.gameObject, $"CmdBtn_{icon}", Vector2.zero, Vector2.zero, ColorCosts(label),
            RoleTint(icon, iconSprite), () =>
            {
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
            }, 13f);
        btn.onClick.AddListener(() =>
        {
            string reason = blocked?.Invoke();
            if (reason != null) { FlashShortfall(reason); ShowStatusMessage(reason); return; }
            if (pendingOp != null && (icon == "⏹️" || icon == "⚔️" || icon == "🛡️")) EndTargeting("Operation cancelled.");
            onClick?.Invoke();
        });
        btn.GetComponentInChildren<TMP_Text>().fontSizeMin = 13f; // long building names shrink only as far as needed
        if (iconSprite != null) UiTheme.ButtonIcon(btn, iconSprite);
        GameObject btnObj = btn.gameObject;

        if (blocked != null)
        {
            gatedButtons.Add((btn, blocked));
            btn.interactable = blocked() == null;
        }
        var hover = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        hover.callback.AddListener(_ =>
        {
            string why = blocked?.Invoke();
            bool isOp = iconSprite != null && iconSprite.StartsWith("Op_");
            // O4 (2026-11-12): one sentence on what the button does (the catalog's tip.<English label>) and its key.
            string what = !string.IsNullOrEmpty(info) ? info : UiText.Optional("tip." + label.Split('\n')[0]);
            string keyLabel = null;
            foreach (var entry in commandShortcuts) if (entry.Value == btn) { keyLabel = GameSettings.CommandKeyLabel(entry.Key); break; }
            if (why == null && !isOp && what == null && keyLabel == null) return;
            string tip = btn.transform.Find("Label").GetComponent<TMP_Text>().text;
            if (isOp)
            {
                var def = GameData.GetOperation(iconSprite.Substring(3));
                tip += "\n" + UiText.Format("op.tooltip",UiText.Translate(def.target),def.range,def.age);
                tip += def.paramMax == 0 ? " • " + UiText.Translate("no N") : $" • N {def.paramMin}–{def.paramMax}";
            }
            if (what != null) tip += $"\n<size=88%><color=#D8CFB8>{what}</color></size>";
            if (keyLabel != null) tip += $"\n<size=88%><color=#9FB4D6>{UiText.Format("tip.key", keyLabel)}</color></size>";
            HudOverlay.ShowTip(why != null ? $"{tip}\n<color=#E08070>{UiText.Reason(why)}</color>" : tip);
        });
        var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_ => HudOverlay.HideTip());
        var trigger = btnObj.AddComponent<EventTrigger>();
        trigger.triggers.Add(hover);
        trigger.triggers.Add(exit);
        var scroll = commandGridContainer.GetComponentInParent<ScrollRect>();
        if (scroll != null)
        {
            var wheel = new EventTrigger.Entry { eventID = EventTriggerType.Scroll };
            wheel.callback.AddListener(data => scroll.OnScroll((PointerEventData)data));
            trigger.triggers.Add(wheel);
        }

        commandButtons.Add(btnObj);
        if (key != Key.None) BindShortcut(btn, key);
        else if (icon == "🌾") BindShortcut(btn, Key.R);
        else if (icon == "🏛️") BindShortcut(btn, Key.T);
        else if (icon == "📦") BindShortcut(btn, Key.Y);
        return btn;
    }

    private void BindShortcut(Button btn, Key key)
    {
        key = GameSettings.CommandKey(key);
        // Operation shortcuts take priority over worker shortcuts in mixed selections.
        if (commandShortcuts.TryGetValue(key, out var existing) && existing != btn) return;
        commandShortcuts[key] = btn;

    }

    private static string TrainInfo(UnitType type, GameData.UnitDef d)
    {
        string text = UiText.Describe(type.ToString(), d.description);
        // the description already names the counters; the card adds only the time
        return text + "\n" + UiText.Format("tip.train.time", d.trainTime / GameData.ProductionSpeed);
    }

    /// <summary>"Good against X · Weak against Y" from units.json; empty when the unit has neither.</summary>
    public static string Matchups(UnitType type)
    {
        var d = GameData.GetUnit(type);
        string good = Names(d.counters), weak = Names(d.weaknesses);
        string text = good.Length > 0 ? UiText.Format("unit.good", good) : "";
        if (weak.Length > 0) text += (text.Length > 0 ? " · " : "") + UiText.Format("unit.weak", weak);
        return text;
    }

    private static string Names(string[] list) =>
        list == null ? "" : string.Join(", ", System.Array.ConvertAll(list, n => UiText.Translate(n)));

    /// <summary>"SiegeWorkshop" -> "Siege Workshop" so long names wrap instead of truncating.</summary>
    private static string Nice(object e) => System.Text.RegularExpressions.Regex.Replace(e.ToString(), "(?<=[a-z])(?=[A-Z])", " ");

    private float statusHoldUntil;

    /// <summary>Event message; the per-frame selection status cannot overwrite it for 3 s.</summary>
    public void ShowStatusMessage(string msg)
    {
        statusHoldUntil = Time.unscaledTime + 3f;
        if (unitStatusText != null) unitStatusText.text = UiText.Plain(UiText.Reason(msg));
    }

    private void SetStatus(string msg)
    {
        if (unitStatusText != null && Time.unscaledTime >= statusHoldUntil) unitStatusText.text = UiText.Plain(UiText.Reason(msg));
    }
}
