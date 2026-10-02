using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// DebugCheatManager — Runtime Cheat Console for CSE-377 RTS.
/// Master Spec Section 8, 13, 26, 27, 29, 32:
/// - Full unit spawning (Worker, Spearman, Archer, Cavalry, Siege, Numeric Adept)
/// - Full building spawning (Barracks, ArcheryRange, Stable, SiegeWorkshop, Observatory, Academy)
/// - Technology research cheats (technologies.json)
/// - Mathematical Value and Operation cheats (ADD, SUB, MUL, DIV, POW, DERIV, MEASURE)
/// - Environmental Weather & Fog-of-War controls
/// Toggle with F1. The host edits its own state; a client sends each cheat to the host over Fusion (team from the connection).
/// </summary>
public class DebugCheatManager : MonoBehaviour
{
    public static DebugCheatManager Instance { get; private set; }

    /// <summary>Lobby setting "Hileler açık": the host toggles it, both players see it; off by default so a release ships without cheats.</summary>
    public static bool CheatsAvailable { get; set; }

    [Header("State")]
    public bool isOpen = false;

    private Rect windowRect = new Rect(25, 40, 600, 520);
    private int selectedTab = 0;
    private readonly string[] tabNames = new string[] { "💰 Eco/Tech", "⚔️ Selection/Math", "👥 Units", "🏗️ Buildings", "🗺️ Vision/Weather", "🏆 Victory" };

    private string statusMessage = "Press F1 to toggle. Ready.";

    // Team Selectors
    private string selectedEconomyTeam = "Player1";
    private string spawnTeam = "Player1";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Update()
    {
        if (!CheatsAvailable) { isOpen = false; return; }
        if (Keyboard.current != null && !SelectionManager.IsTypingInField && Keyboard.current.f1Key.wasPressedThisFrame)
        {
            isOpen = !isOpen;
        }
    }

    private void OnGUI()
    {
        if (!isOpen || !CheatsAvailable) return;

        // A client replica cannot be edited locally (instant desync): its window sends commands to the host instead.
        bool isAuthority = RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.IsHostAuthority;
        if (isAuthority) windowRect = GUI.Window(8888, windowRect, DrawCheatWindow, "🛠️ RTS CHEAT & DEBUG CONSOLE (CSE-377)");
        else windowRect = GUI.Window(8888, windowRect, DrawClientCheatWindow, "🛠️ Hile Menüsü (host uygular) — F1");
    }

    private Vector2 scrollPosition = Vector2.zero;

    private void DrawCheatWindow(int windowId)
    {
        GUILayout.Space(4);

        GUI.color = Color.yellow;
        GUILayout.Label($"[STATUS]: {statusMessage}");
        GUI.color = Color.white;

        GUILayout.Space(4);
        int prevTab = selectedTab;
        selectedTab = GUILayout.Toolbar(selectedTab, tabNames, GUILayout.Height(28));
        if (selectedTab != prevTab)
        {
            scrollPosition = Vector2.zero;
        }
        GUILayout.Space(6);

        scrollPosition = GUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

        switch (selectedTab)
        {
            case 0: DrawEconomyTechTab(); break;
            case 1: DrawSelectionMathTab(); break;
            case 2: DrawSpawnUnitsTab(); break;
            case 3: DrawSpawnBuildingsTab(); break;
            case 4: DrawVisionWeatherTab(); break;
            case 5: DrawGameStateTab(); break;
        }

        GUILayout.EndScrollView();

        GUILayout.Space(4);
        if (GUILayout.Button("Close Window (F1)", GUILayout.Height(24)))
        {
            isOpen = false;
        }

        GUI.DragWindow(new Rect(0, 0, 10000, 30));
    }

    private void SetStatus(string msg)
    {
        statusMessage = msg;
        Debug.Log($"[CheatConsole] {msg}");
    }

    private GUIStyle scrollButtonStyle;
    private GUIStyle scrollLabelStyle;

    /// <summary>
    /// AutoScrollButton: When mouse hovers over a button whose text exceeds the button's visible width,
    /// the text smoothly scrolls horizontally (marquee) so the user can read the entire text without truncation.
    /// </summary>
    private bool AutoScrollButton(string text, params GUILayoutOption[] options)
    {
        if (scrollButtonStyle == null)
        {
            scrollButtonStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip
            };
        }
        if (scrollLabelStyle == null)
        {
            scrollLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 11,
                fontStyle = FontStyle.Normal,
                clipping = TextClipping.Clip
            };
            scrollLabelStyle.normal.textColor = Color.white;
        }

        GUIContent content = new GUIContent(text);
        float textWidth = GUI.skin.button.CalcSize(content).x;
        Rect r = GUILayoutUtility.GetRect(content, scrollButtonStyle, options);

        Vector2 mousePos = Event.current.mousePosition;
        bool isHovered = r.Contains(mousePos);

        // Draw the native button background and detect click
        bool clicked = GUI.Button(r, GUIContent.none, scrollButtonStyle);

        float visibleWidth = Mathf.Max(10f, r.width - 10f);
        GUI.BeginGroup(new Rect(r.x + 5f, r.y, visibleWidth, r.height));

        if (isHovered && textWidth > visibleWidth)
        {
            // Single-direction continuous marquee ticker (strictly one-way scroll with seamless wrapping copy)
            float totalSpan = textWidth + 30f;
            float scrollOffset = (Time.realtimeSinceStartup * 45f) % totalSpan;
            GUI.Label(new Rect(-scrollOffset, 0, textWidth + 10f, r.height), text, scrollLabelStyle);
            if (scrollOffset > (totalSpan - visibleWidth))
            {
                GUI.Label(new Rect(-scrollOffset + totalSpan, 0, textWidth + 10f, r.height), text, scrollLabelStyle);
            }
        }
        else
        {
            if (textWidth <= visibleWidth)
            {
                float centerX = (visibleWidth - textWidth) * 0.5f;
                GUI.Label(new Rect(centerX, 0, textWidth, r.height), text, scrollLabelStyle);
            }
            else
            {
                GUI.Label(new Rect(0, 0, textWidth, r.height), text, scrollLabelStyle);
            }
        }

        GUI.EndGroup();
        return clicked;
    }

    // ==========================================
    // TAB 0: ECONOMY & TECHNOLOGIES
    // ==========================================
    private void DrawEconomyTechTab()
    {
        GUILayout.Label("<b>Select Team to Modify:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(selectedEconomyTeam == "Player1", "Player 1 (Blue)")) selectedEconomyTeam = "Player1";
        if (GUILayout.Toggle(selectedEconomyTeam == "Player2", "Player 2 (Red)")) selectedEconomyTeam = "Player2";
        GUILayout.EndHorizontal();

        if (PlayerEconomy.Instance != null)
        {
            var eco = PlayerEconomy.Instance.GetEconomy(selectedEconomyTeam);
            GUILayout.Label($"Current: 🥩{eco.food} | 🪵{eco.wood} | 🪙{eco.gold} | ⚛️{eco.numberEssence} | 👥{eco.currentPopulation}/{eco.maxPopulation} | Age: {eco.currentAge}");
            GUILayout.Label($"Researched: {(eco.researched.Count > 0 ? string.Join(", ", eco.researched) : "—")}");
        }

        GUILayout.Space(6);
        GUILayout.Label($"<b>Demo production speed (training / construction / research): x{GameData.DevProductionSpeed:0}</b>");
        GUILayout.BeginHorizontal();
        foreach (float speed in new[] { 1f, 5f, 10f })
        {
            if (GUILayout.Button($"x{speed:0}"))
            {
                GameData.DevProductionSpeed = speed;
                SetStatus($"Demo production speed set to x{speed:0} (applies to newly started timers)");
            }
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUILayout.Label("<b>Quick Add Resources:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("+500 All")) AddResources(selectedEconomyTeam, 500, 500, 500, 100);
        if (GUILayout.Button("+100 Food")) AddResources(selectedEconomyTeam, 100, 0, 0, 0);
        if (GUILayout.Button("+100 Wood")) AddResources(selectedEconomyTeam, 0, 100, 0, 0);
        if (GUILayout.Button("+100 Gold")) AddResources(selectedEconomyTeam, 0, 0, 100, 0);
        if (GUILayout.Button("+50 Essence")) AddResources(selectedEconomyTeam, 0, 0, 0, 50);
        GUILayout.EndHorizontal();

        GUILayout.Space(4);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Zero Resources"))
        {
            if (PlayerEconomy.Instance != null)
            {
                var eco = PlayerEconomy.Instance.GetEconomy(selectedEconomyTeam);
                eco.food = 0; eco.wood = 0; eco.gold = 0; eco.numberEssence = 0;
                PlayerEconomy.Instance.NotifyResourcesChanged();
                SetStatus($"Zeroed all resources for {selectedEconomyTeam}");
            }
        }
        if (GUILayout.Button("+10 Max Population"))
        {
            if (PlayerEconomy.Instance != null)
            {
                var eco = PlayerEconomy.Instance.GetEconomy(selectedEconomyTeam);
                eco.maxPopulation += 10;
                PlayerEconomy.Instance.NotifyResourcesChanged();
                SetStatus($"Increased max pop by 10 for {selectedEconomyTeam}");
            }
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUILayout.Label("<b>Ages & Technologies (free, instant — technologies.json):</b>");
        GUILayout.BeginHorizontal();
        foreach (var tech in GameData.Technologies)
        {
            if (tech.IsAge && tech.age <= 1) continue; // Age I is the starting age
            if (AutoScrollButton(tech.IsAge ? $"{tech.key} (Pop {tech.populationCap})" : tech.key)) CheatResearch(tech);
        }
        GUILayout.EndHorizontal();
        if (AutoScrollButton("Unlock All"))
        {
            foreach (var tech in GameData.Technologies)
                if (!tech.IsAge || tech.age > 1) CheatResearch(tech);
        }
    }

    private void CheatResearch(GameData.TechDef tech, string team = null)
    {
        team ??= selectedEconomyTeam;
        // An age implies every earlier age, so the researched list stays consistent with currentAge.
        if (tech.IsAge)
        {
            foreach (var t in GameData.Technologies)
                if (t.IsAge && t.age > 1 && t.age < tech.age) PlayerEconomy.Instance.CompleteResearch(t, team);
        }
        PlayerEconomy.Instance.CompleteResearch(tech, team);
        SetStatus($"Researched {tech.name} for {team}");
    }

    private void AddResources(string team, int f, int w, int g, int ess)
    {
        if (PlayerEconomy.Instance != null)
        {
            var eco = PlayerEconomy.Instance.GetEconomy(team);
            eco.food += f;
            eco.wood += w;
            eco.gold += g;
            eco.numberEssence = Mathf.Min(GameData.Constants.essenceStorageCap, eco.numberEssence + ess);
            PlayerEconomy.Instance.NotifyResourcesChanged();
            SetStatus($"Added +{f}F, +{w}W, +{g}G, +{ess}Ess to {team}");
        }
    }

    // ==========================================
    // TAB 1: SELECTION & VALUE / OPERATIONS
    // ==========================================
    private void DrawSelectionMathTab()
    {
        if (SelectionManager.Instance == null)
        {
            GUILayout.Label("SelectionManager not found in scene.");
            return;
        }

        var units = SelectionManager.Instance.SelectedUnits;
        var building = SelectionManager.Instance.SelectedBuilding;

        if (units != null && units.Count > 0)
        {
            var u = units[0];
            GUILayout.Label($"<b>Selected Unit:</b> {u.name} (Team: {u.teamId}, Type: {u.unitType})");
            GUILayout.Label($"HP: {u.currentHealth}/{u.maxHealth} | ATK: {u.attackDamage} | ARM: {u.armor} | SPD: {u.moveSpeed:F1} | RNG: {u.attackRange:F1}");
            GUILayout.Label($"<b>Arithmetic Value:</b> {u.unitValue} | Multiplier: {GameData.ValueMultiplier(u.unitValue):F2}x | Revealed: {u.isValueRevealed}");

            GUILayout.Space(6);
            GUILayout.Label("<b>Health Cheats:</b>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Heal 100%"))
            {
                foreach (var sel in units) if (sel != null) sel.currentHealth = sel.maxHealth;
                SetStatus($"Healed {units.Count} unit(s) to 100% HP");
            }
            if (GUILayout.Button("Set HP to 1"))
            {
                foreach (var sel in units) if (sel != null) sel.currentHealth = 1;
                SetStatus($"Set {units.Count} unit(s) HP to 1");
            }
            if (GUILayout.Button("Kill Selected"))
            {
                foreach (var sel in units) if (sel != null) sel.TakeDamage(9999);
                SetStatus($"Killed {units.Count} unit(s)");
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.Label("<b>Direct Value Presets (Section 27 Math):</b>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("V = 0 (0.5x)")) { foreach (var sel in units) if (sel != null) sel.SetValue(0); SetStatus("Set Value = 0 (0.5x Dmg)"); }
            if (GUILayout.Button("V = 2 (1.0x)")) { foreach (var sel in units) if (sel != null) sel.SetValue(2); SetStatus("Set Value = 2 (1.0x Dmg)"); }
            if (GUILayout.Button("V = 3 (1.25x)")) { foreach (var sel in units) if (sel != null) sel.SetValue(3); SetStatus("Set Value = 3 (1.25x Dmg)"); }
            if (GUILayout.Button("V = 4 (1.5x)")) { foreach (var sel in units) if (sel != null) sel.SetValue(4); SetStatus("Set Value = 4 (1.5x Dmg)"); }
            if (GUILayout.Button("V = 5 (1.75x)")) { foreach (var sel in units) if (sel != null) sel.SetValue(5); SetStatus("Set Value = 5 (1.75x Dmg)"); }
            if (GUILayout.Button("V = 10 (3.0x)")) { foreach (var sel in units) if (sel != null) sel.SetValue(10); SetStatus("Set Value = 10 (3.0x Dmg)"); }
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Val +1")) { foreach (var sel in units) if (sel != null) sel.ModifyValue(1); SetStatus("Incremented Value"); }
            if (GUILayout.Button("Val -1")) { foreach (var sel in units) if (sel != null) sel.ModifyValue(-1); SetStatus("Decremented Value"); }
            if (GUILayout.Button("Reveal Value [MEASURE]")) { foreach (var sel in units) if (sel != null) sel.isValueRevealed = true; SetStatus("Revealed value on selected unit"); }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.Label("<b>Test Cast Operations (Section 29):</b>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("ADD (+2)")) CheatCast(units, "ADD", 2);
            if (GUILayout.Button("SUBTRACT (-2)")) CheatCast(units, "SUBTRACT", 2);
            if (GUILayout.Button("MULTIPLY (x2)")) CheatCast(units, "MULTIPLY", 2);
            if (GUILayout.Button("DIVIDE (/2)")) CheatCast(units, "DIVIDE", 2);
            if (GUILayout.Button("POWER (^2)")) CheatCast(units, "POWER", 2);
            if (GUILayout.Button("DERIVATIVE (=0)")) CheatCast(units, "DERIVATIVE", 0);
            if (GUILayout.Button("MEASURE")) CheatCast(units, "MEASURE", 0);
            GUILayout.EndHorizontal();
        }
        else if (building != null)
        {
            GUILayout.Label($"<b>Selected Building:</b> {building.name} (Team: {building.teamId}, Type: {building.buildingType})");
            GUILayout.Label($"HP: {building.currentHealth}/{building.maxHealth} | Armor: {building.armor} | Queue: {building.QueueCount}");

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Heal Building (100%)"))
            {
                building.currentHealth = building.maxHealth;
                SetStatus($"Healed {building.name} to 100%");
            }
            if (GUILayout.Button("Set HP to 1"))
            {
                building.currentHealth = 1;
                SetStatus($"Set {building.name} HP to 1");
            }
            if (GUILayout.Button("Destroy Building"))
            {
                building.TakeDamage(999999);
                SetStatus($"Destroyed {building.name}");
            }
            GUILayout.EndHorizontal();
        }
        else
        {
            GUILayout.Label("<i>No unit or building selected. Left-click an entity in the scene first.</i>");
        }

        GUILayout.Space(10);
        GUILayout.Space(10);
        GUILayout.Label("<b>AI Commander Plan Propose & HITL Approval (Phase 3 Step 3.2):</b>");
        GUILayout.BeginHorizontal();
        if (AutoScrollButton("⚡ Plan: DERIVATIVE (enemy -> 0)"))
        {
            ProposeAiPlan("DERIVATIVE", 0, FindCheatTargetId(enemy: true), "Cast DERIVATIVE on a hostile military unit (Value -> 0, damage 0.5x)");
        }
        if (AutoScrollButton("⚡ Plan: SUBTRACT (-3)"))
        {
            ProposeAiPlan("SUBTRACT", 3, FindCheatTargetId(enemy: true), "Cast SUBTRACT (-3) on a hostile military unit");
        }
        if (AutoScrollButton("⚡ Plan: ADD (+2)"))
        {
            ProposeAiPlan("ADD", 2, FindCheatTargetId(enemy: false), "Cast ADD (+2) on a friendly military unit");
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(4);
        GUILayout.BeginHorizontal();
        if (AutoScrollButton("⚡ Plan: TRAIN Worker"))
        {
            ProposeAiTrainPlan("Worker", 1, "Train 1 Worker unit at TownCenter & expand economy");
        }
        if (AutoScrollButton("⚡ Plan: TRAIN Spearman"))
        {
            ProposeAiTrainPlan("Spearman", 1, "Train 1 Spearman at Barracks for defense");
        }
        if (AutoScrollButton("⚡ Toggle AI Panel"))
        {
            var panel = FindAnyObjectByType<AiCommanderPanel>();
            if (panel != null)
            {
                panel.gameObject.SetActive(!panel.gameObject.activeSelf);
            }
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUILayout.Label("<b>AI Commander BUILD & RESEARCH Plans (Phase 3 Step 3.3):</b>");
        GUILayout.BeginHorizontal();
        if (AutoScrollButton("⚡ Plan: BUILD ArcheryRange (-4, -6)"))
        {
            ProposeAiBuildPlan("ArcheryRange", new Vector2Int(-4, -6), "Construct ArcheryRange at (-4, -6) to unlock archery units");
        }
        if (AutoScrollButton("⚡ Plan: BUILD Barracks (-4, -4)"))
        {
            ProposeAiBuildPlan("Barracks", new Vector2Int(-4, -4), "Construct Barracks at (-4, -4) to produce infantry");
        }
        if (AutoScrollButton("⚡ Plan: BUILD Stable (-4, -8)"))
        {
            ProposeAiBuildPlan("Stable", new Vector2Int(-4, -8), "Construct Stable at (-4, -8) to unlock cavalry units");
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(4);
        GUILayout.BeginHorizontal();
        foreach (string key in new[] { "AgeII", "Wheelbarrow", "IronSpears", "Forging" })
        {
            var tech = GameData.FindTechnology(key);
            if (AutoScrollButton($"⚡ Plan: RESEARCH {tech.key}"))
            {
                ProposeAiResearchPlan(tech.key, $"Research {tech.name}");
            }
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUILayout.Label("<b>AI Commander MOVE_GROUP Formations (Phase 3 Step 3.4):</b>");
        GUILayout.BeginHorizontal();
        if (AutoScrollButton("⚡ Plan: MOVE_GROUP (Troops -> Center)"))
        {
            ProposeAiMoveGroupPlan(new Vector2Int(0, 0), "Advance battalion to secure Center Obelisk at (0, 0) in formation.");
        }
        if (AutoScrollButton("⚡ Plan: MOVE_GROUP (Tactical Retreat)"))
        {
            ProposeAiMoveGroupPlan(new Vector2Int(-6, -6), "Tactical retreat: Fall back to home base in formation.");
        }
        if (AutoScrollButton("🎖️ Toggle: Line / Box"))
        {
            if (SelectionManager.Instance != null)
            {
                SelectionManager.Instance.currentFormation = (SelectionManager.Instance.currentFormation == FormationType.Line)
                    ? FormationType.Box
                    : FormationType.Line;
                SelectionManager.Instance.RealignSelectedUnitsInFormation();
                SetStatus($"Formation toggled to: {SelectionManager.Instance.currentFormation}");
            }
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(4);
        GUILayout.BeginHorizontal();
        if (AutoScrollButton("⚡ Execute Now: MOVE_GROUP (Center)"))
        {
            ExecuteNowMoveGroup(new Vector2Int(0, 0));
        }
        if (AutoScrollButton("⚡ Execute Now: MOVE_GROUP (Retreat)"))
        {
            ExecuteNowMoveGroup(new Vector2Int(-6, -6));
        }
        var pendingPlanPanel = AiCommanderPanel.Instance ?? FindAnyObjectByType<AiCommanderPanel>(FindObjectsInactive.Include);
        if (pendingPlanPanel != null && pendingPlanPanel.PendingPlan != null)
        {
            GUI.color = Color.green;
            if (AutoScrollButton("✅ Approve & Execute Pending Plan"))
            {
                pendingPlanPanel.OnApproveClicked();
                SetStatus("Approved and executed pending AI plan!");
            }
            GUI.color = Color.white;
        }
        GUILayout.EndHorizontal();
    }

    // Caster = nearest Adept of the economy team selected in this menu; all operation rules still apply.
    private void CheatCast(IEnumerable<Unit> targets, string op, int n)
    {
        string last = "no target";
        foreach (var t in targets)
        {
            if (t == null) continue;
            var caster = OperationService.NearestAdept(selectedEconomyTeam, t.transform.position, op);
            last = OperationService.TryCast(caster, op, t, n, out string reason) ? $"Value {t.unitValue}" : reason;
        }
        SetStatus($"Cast {op}: {last}");
    }

    private string FindCheatTargetId(bool enemy)
    {
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.unitType == UnitType.Worker) continue;
            if ((u.teamId != selectedEconomyTeam) == enemy) return u.unitId;
        }
        return null;
    }

    private void ProposeAiPlan(string opType, int opVal, string targetId, string desc)
    {
        if (string.IsNullOrEmpty(targetId))
        {
            SetStatus($"No {(opType == "ADD" ? "friendly" : "enemy")} military unit on the map to target.");
            return;
        }
        var panel = AiCommanderPanel.Instance ?? FindAnyObjectByType<AiCommanderPanel>(FindObjectsInactive.Include);
        if (panel == null)
        {
            SetStatus("AiCommanderPanel not found in scene!");
            return;
        }

        var plan = new ActionPlanData
        {
            summary = $"Execute strategic operation: {opType} on target {targetId}.",
            confidence = 0.95f,
            snapshotVersion = 1,
            actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "CAST_OPERATION",
                    operationType = opType,
                    operationValue = opVal,
                    targetUnitId = targetId,
                    description = desc
                }
            }
        };

        panel.ShowPlan(plan, selectedEconomyTeam);
        SetStatus($"Proposed AI Plan: {opType} on {targetId}");
    }

    private void ProposeAiTrainPlan(string unitType, int count, string desc)
    {
        var panel = AiCommanderPanel.Instance ?? FindAnyObjectByType<AiCommanderPanel>(FindObjectsInactive.Include);
        if (panel == null)
        {
            SetStatus("AiCommanderPanel not found in scene!");
            return;
        }

        var plan = new ActionPlanData
        {
            summary = $"Reinforce army: {count}x {unitType}.",
            confidence = 0.92f,
            snapshotVersion = 1,
            actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "TRAIN_UNIT",
                    unitType = unitType,
                    count = count,
                    description = desc
                }
            }
        };

        panel.ShowPlan(plan, selectedEconomyTeam);
        SetStatus($"Proposed AI Plan: TRAIN {count}x {unitType}");
    }

    // Cheat buttons name world X/Z; an ActionPlan target_tile is a grid tile.
    private static Vector2Int WorldXZToTile(Vector2Int worldXZ)
    {
        var gm = GridManager.Instance;
        var world = new Vector3(worldXZ.x, 0f, worldXZ.y);
        return gm != null
            ? CoordinateUtility.WorldToGrid(world, gm.gridSizeX, gm.gridSizeY, gm.nodeRadius * 2f)
            : CoordinateUtility.WorldToGrid(world, 112, 112);
    }

    private void ProposeAiBuildPlan(string buildingType, Vector2Int worldXZ, string desc)
    {
        Vector2Int targetTile = WorldXZToTile(worldXZ);
        var panel = AiCommanderPanel.Instance ?? FindAnyObjectByType<AiCommanderPanel>(FindObjectsInactive.Include);
        if (panel == null)
        {
            SetStatus("AiCommanderPanel not found in scene!");
            return;
        }

        var plan = new ActionPlanData
        {
            summary = $"Construct {buildingType} at position ({targetTile.x}, {targetTile.y}).",
            confidence = 0.94f,
            snapshotVersion = 1,
            actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "BUILD",
                    buildingType = buildingType,
                    targetTile = targetTile,
                    description = desc
                }
            }
        };

        panel.ShowPlan(plan, selectedEconomyTeam);
        SetStatus($"Proposed AI Plan: BUILD {buildingType} at ({targetTile.x}, {targetTile.y})");
    }

    private void ProposeAiResearchPlan(string techId, string desc)
    {
        var panel = AiCommanderPanel.Instance ?? FindAnyObjectByType<AiCommanderPanel>(FindObjectsInactive.Include);
        if (panel == null)
        {
            SetStatus("AiCommanderPanel not found in scene!");
            return;
        }

        var plan = new ActionPlanData
        {
            summary = $"Advance technology: Research {techId}.",
            confidence = 0.96f,
            snapshotVersion = 1,
            actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "RESEARCH",
                    technologyId = techId,
                    description = desc
                }
            }
        };

        panel.ShowPlan(plan, selectedEconomyTeam);
        SetStatus($"Proposed AI Plan: RESEARCH {techId}");
    }

    private void ProposeAiMoveGroupPlan(Vector2Int worldXZ, string desc)
    {
        Vector2Int targetTile = WorldXZToTile(worldXZ);
        var panel = AiCommanderPanel.Instance ?? FindAnyObjectByType<AiCommanderPanel>(FindObjectsInactive.Include);
        if (panel == null)
        {
            SetStatus("AiCommanderPanel not found in scene!");
            return;
        }

        List<string> unitIds = new List<string>();
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            if (u != null && u.teamId == selectedEconomyTeam && !u.IsDead)
            {
                unitIds.Add(!string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name);
            }
        }

        if (unitIds.Count == 0)
        {
            SetStatus($"No units found for {selectedEconomyTeam} to move!");
            return;
        }

        var plan = new ActionPlanData
        {
            summary = $"Maneuver battalion: Advance {unitIds.Count} units to ({targetTile.x}, {targetTile.y}) in formation.",
            confidence = 0.93f,
            snapshotVersion = 1,
            actions = new List<ActionData>
            {
                new ActionData
                {
                    actionType = "MOVE_GROUP",
                    unitIds = unitIds,
                    targetTile = targetTile,
                    description = desc
                }
            }
        };

        panel.ShowPlan(plan, selectedEconomyTeam);
        SetStatus($"Proposed AI Plan: MOVE_GROUP ({unitIds.Count} units) to ({targetTile.x}, {targetTile.y})");
    }

    private void ExecuteNowMoveGroup(Vector2Int targetTile)
    {
        Unit[] units = FindObjectsByType<Unit>();
        List<Unit> teamUnits = new List<Unit>();
        float groupSpeed = float.MaxValue;

        foreach (var u in units)
        {
            if (u != null && u.teamId == selectedEconomyTeam && !u.IsDead)
            {
                teamUnits.Add(u);
                if (u.moveSpeed < groupSpeed) groupSpeed = u.moveSpeed;
            }
        }

        if (teamUnits.Count == 0)
        {
            SetStatus($"No units found for {selectedEconomyTeam} to move!");
            return;
        }

        Vector3 targetPos = new Vector3(targetTile.x, 0, targetTile.y);
        FormationType formation = (SelectionManager.Instance != null)
            ? SelectionManager.Instance.currentFormation
            : FormationType.Line;

        Vector3 avgPos = Vector3.zero;
        foreach (var u in teamUnits) avgPos += u.transform.position;
        avgPos /= teamUnits.Count;

        Vector3 moveDir = targetPos - avgPos;
        moveDir.y = 0;
        if (moveDir.sqrMagnitude > 0.001f) moveDir.Normalize();
        else moveDir = Vector3.forward;

        for (int i = 0; i < teamUnits.Count; i++)
        {
            var u = teamUnits[i];
            u.formationMoveSpeed = groupSpeed;
            Vector3 offset = SelectionManager.GetFormationOffset(i, teamUnits.Count, formation, moveDir);
            Vector3 unitTarget = targetPos + offset;
            if (u is WorkerUnit worker) worker.PlayerMoveCommand(unitTarget);
            else u.MoveTo(unitTarget);
        }

        if (WorldClickFeedback.Instance != null)
        {
            WorldClickFeedback.Instance.PlayMovePing(targetPos);
        }
        SetStatus($"Dispatched {teamUnits.Count} units to ({targetTile.x}, {targetTile.y}) in {formation} formation!");
    }

    // ==========================================
    // TAB 2: INSTANT UNIT SPAWNING
    // ==========================================
    private void DrawSpawnUnitsTab()
    {
        GUILayout.Label("<b>Spawn For Team:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(spawnTeam == "Player1", "Player 1 (Blue)")) spawnTeam = "Player1";
        if (GUILayout.Toggle(spawnTeam == "Player2", "Player 2 (Red)")) spawnTeam = "Player2";
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUILayout.Label("<b>Instant Unit Creation (stats from units.json):</b>");
        GUILayout.BeginHorizontal();
        int column = 0;
        foreach (UnitType type in Enum.GetValues(typeof(UnitType)))
        {
            var d = GameData.GetUnit(type);
            if (GUILayout.Button($"{type}\n({d.hp}HP, {d.baseDamage}Atk, V:{d.baseValue})")) SpawnUnit(spawnTeam, type);
            if (++column % 3 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(8);
        GUILayout.Label("<i>Units spawn near team's Town Center or near camera center.</i>");
    }

    private void SpawnUnit(string team, UnitType type)
    {
        Unit unit = Unit.Create(type, team, FindSpawnLocation(team));
        SetStatus($"Spawned {type} for {team} at {unit.transform.position:F1}");
    }

    // ==========================================
    // TAB 3: INSTANT BUILDING SPAWNING
    // ==========================================
    private void DrawSpawnBuildingsTab()
    {
        GUILayout.Label("<b>Spawn Building For Team:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(spawnTeam == "Player1", "Player 1 (Blue)")) spawnTeam = "Player1";
        if (GUILayout.Toggle(spawnTeam == "Player2", "Player 2 (Red)")) spawnTeam = "Player2";
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUILayout.Label("<b>Instant Building Construction:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Barracks\n(Infantry)")) SpawnBuilding(spawnTeam, BuildingType.Barracks);
        if (GUILayout.Button("Archery Range\n(Archers)")) SpawnBuilding(spawnTeam, BuildingType.ArcheryRange);
        if (GUILayout.Button("Academy\n(Tech & Math)")) SpawnBuilding(spawnTeam, BuildingType.Academy);
        GUILayout.EndHorizontal();

        GUILayout.Space(4);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Stable\n(Cavalry - Age II)")) SpawnBuilding(spawnTeam, BuildingType.Stable);
        if (GUILayout.Button("Siege Workshop\n(Siege - Age II)")) SpawnBuilding(spawnTeam, BuildingType.SiegeWorkshop);
        if (GUILayout.Button("Observatory\n(Numeric Adept)")) SpawnBuilding(spawnTeam, BuildingType.Observatory);
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("House\n(+5 pop cap)")) SpawnBuilding(spawnTeam, BuildingType.House);
        if (GUILayout.Button("Gathering Camp\n(drop-off)")) SpawnBuilding(spawnTeam, BuildingType.GatheringCamp);
        GUILayout.EndHorizontal();
    }

    private bool SpawnBuilding(string team, BuildingType type)
    {
        var gm = GridManager.Instance;
        if (gm == null) return false;
        int w = gm.gridSizeX, h = gm.gridSizeY;
        float cell = gm.nodeRadius * 2f;
        Vector2Int near = CoordinateUtility.WorldToGrid(FindSpawnLocation(team), w, h, cell);
        Vector2Int? found = null;
        foreach (var t in BuildingPlacementManager.ValidTilesAround(type, team, near, 30)) { found = t; break; }
        if (found == null)
        {
            SetStatus($"No free {type} site near {team}'s base.");
            return false;
        }
        Vector3 spawnPos = BuildingPlacementManager.SnapToFootprint(type, CoordinateUtility.GridToWorld(found.Value, w, h, cell));
        spawnPos.y = MapVisualBuilder.GetTerrainHeightAtWorld(spawnPos);

        Building b = Building.Create(type, team, spawnPos);
        b.name = $"{team}_{type}_CheatSpawned";
        GridManager.Instance?.StampBuildingObstacle(b);
        SetStatus($"Spawned {type} for {team} at {spawnPos}");
        return true;
    }

    private Vector3 FindSpawnLocation(string team)
    {
        TownCenter[] tcs = FindObjectsByType<TownCenter>();
        foreach (var tc in tcs)
        {
            if (tc != null && tc.teamId == team && !tc.IsDestroyed)
            {
                return tc.transform.position + new Vector3(UnityEngine.Random.Range(-4f, 4f), 0, UnityEngine.Random.Range(-4f, 4f));
            }
        }

        Camera cam = Camera.main;
        if (cam != null)
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
            Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
            if (groundPlane.Raycast(ray, out float enter))
            {
                return ray.GetPoint(enter) + new Vector3(UnityEngine.Random.Range(-2f, 2f), 0, UnityEngine.Random.Range(-2f, 2f));
            }
        }
        return Vector3.zero;
    }

    // ==========================================
    // TAB 4: VISION & ENVIRONMENTAL WEATHER
    // ==========================================
    private void DrawVisionWeatherTab()
    {
        GUILayout.Label("<b>Fog of War & Vision:</b>");
        if (FogOfWarManager.Instance != null)
        {
            bool cur = FogOfWarManager.Instance.revealAllMap;
            if (GUILayout.Button(cur ? "🗺️ Fog of War: REVEALED (Click to Enable Fog)" : "🗺️ Fog of War: NORMAL (Click to Reveal All Map)"))
            {
                FogOfWarManager.Instance.revealAllMap = !cur;
                SetStatus($"Fog of War revealAllMap: {FogOfWarManager.Instance.revealAllMap}");
            }
        }

        GUILayout.Space(6);
        GUILayout.Label("<b>Perspective Switch:</b>");
        if (GUILayout.Button("🔄 Switch Player Perspective (Player 1 <-> Player 2) [Hotkey: F2]"))
        {
            if (SelectionManager.Instance != null)
            {
                SelectionManager.Instance.playerTeam = (SelectionManager.Instance.playerTeam == "Player1") ? "Player2" : "Player1";
                SelectionManager.Instance.DeselectAll();
                if (FogOfWarManager.Instance != null) FogOfWarManager.Instance.localPlayerTeam = SelectionManager.Instance.playerTeam;
                if (PlayerEconomy.Instance != null) PlayerEconomy.Instance.NotifyResourcesChanged();
                SetStatus($"Switched perspective to {SelectionManager.Instance.playerTeam}");
            }
        }

        GUILayout.Space(6);
        GUILayout.Label("<b>Value Visibility Cheats (Master Spec Section 26):</b>");
        if (GUILayout.Button("👁️ Reveal All Enemy Values (MEASURE All on Map)"))
        {
            Unit[] allUnits = FindObjectsByType<Unit>();
            int count = 0;
            foreach (var u in allUnits)
            {
                if (u != null) { u.isValueRevealed = true; count++; }
            }
            SetStatus($"Revealed Value badges on {count} units on field!");
        }

        GUILayout.Space(6);
        GUILayout.Label("<b>Environmental Weather Control:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("☀️ Clear")) SetWeather(WeatherType.Clear);
        if (GUILayout.Button("🌧️ Rain")) SetWeather(WeatherType.Rain);
        if (GUILayout.Button("⛈️ Storm")) SetWeather(WeatherType.Storm);
        if (GUILayout.Button("🔥 Heatwave")) SetWeather(WeatherType.Heatwave);
        GUILayout.EndHorizontal();
    }

    private void SetWeather(WeatherType type)
    {
        if (WeatherManager.Instance != null)
        {
            WeatherManager.Instance.SetWeather(type);
            SetStatus($"Forced environmental weather to: {type}");
        }
    }

    // ==========================================
    // TAB 5: GAME STATE & VICTORY / DEFEAT
    // ==========================================
    private void DrawGameStateTab()
    {
        GUILayout.Label("<b>Instant Victory / Defeat Testing:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("🏆 Destroy Enemy TownCenter (Trigger Victory)"))
        {
            TriggerTownCenterDestruction(isEnemy: true);
        }
        if (GUILayout.Button("💀 Destroy Own TownCenter (Trigger Defeat)"))
        {
            TriggerTownCenterDestruction(isEnemy: false);
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(8);
        GUILayout.Label("<b>Scene Control:</b>");
        if (GUILayout.Button("🔄 Reload Current Scene"))
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            SetStatus("Reloading scene...");
        }
    }

    private void TriggerTownCenterDestruction(bool isEnemy)
    {
        string localTeam = (SelectionManager.Instance != null) ? SelectionManager.Instance.playerTeam : "Player1";
        string targetTeam = isEnemy ? ((localTeam == "Player1") ? "Player2" : "Player1") : localTeam;

        TownCenter[] tcs = FindObjectsByType<TownCenter>();
        bool found = false;
        foreach (var tc in tcs)
        {
            if (tc != null && tc.teamId == targetTeam && !tc.IsDestroyed)
            {
                tc.TakeDamage(999999);
                found = true;
                SetStatus($"Destroyed {targetTeam} TownCenter -> Victory condition will trigger!");
                break;
            }
        }
        if (!found)
        {
            SetStatus($"Could not find active TownCenter for {targetTeam}");
        }
    }

    // ==========================================
    // CLIENT CHEATS: host-side executor and the client's request window
    // ==========================================
    public static string LastCheatMessage { get; private set; } = "";
    public static string LastClientMessage = "";

    // Host only. `team` comes from the sending connection, never from the request body.
    public bool ExecuteForTeam(string cmd, string arg, string team, out string message)
    {
        bool ok = RunCheat(cmd, arg, team, out message);
        LastCheatMessage = message;
        return ok;
    }

    private bool RunCheat(string cmd, string arg, string team, out string message)
    {
        message = "ok";
        if (!CheatsAvailable || !CombatSystem.IsAuthority || (team != "Player1" && team != "Player2")) { message = "cheats unavailable"; return false; }
        var eco = PlayerEconomy.Instance;
        switch (cmd)
        {
            case "resources":
                AddResources(team, 500, 500, 500, 100);
                message = "+500 food/wood/gold, +100 essence";
                return true;
            case "pop":
                eco.GetEconomy(team).maxPopulation += 10;
                eco.NotifyResourcesChanged();
                message = "+10 max population";
                return true;
            case "tech":
            {
                var tech = GameData.FindTechnology(arg);
                if (tech == null) { message = $"unknown technology '{arg}'"; return false; }
                CheatResearch(tech, team);
                message = $"Researched {tech.name}";
                return true;
            }
            case "unlock_all":
                foreach (var tech in GameData.Technologies)
                    if (!tech.IsAge || tech.age > 1) CheatResearch(tech, team);
                message = "All ages and technologies unlocked";
                return true;
            case "unit":
                if (!Enum.TryParse(arg, out UnitType unitType)) { message = $"unknown unit '{arg}'"; return false; }
                SpawnUnit(team, unitType);
                message = $"Spawned {unitType}";
                return true;
            case "building":
                if (!Enum.TryParse(arg, out BuildingType buildingType)) { message = $"unknown building '{arg}'"; return false; }
                bool placed = SpawnBuilding(team, buildingType);
                message = placed ? $"Spawned {buildingType}" : $"No free {buildingType} site near your base";
                return placed;
            case "weather":
                if (!Enum.TryParse(arg, out WeatherType weather)) { message = $"unknown weather '{arg}'"; return false; }
                SetWeather(weather);
                message = $"Weather: {weather}";
                return true;
            case "speed":
                if (!float.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float speed) || (speed != 1f && speed != 5f && speed != 10f))
                { message = "speed must be 1, 5 or 10"; return false; }
                GameData.DevProductionSpeed = speed;
                message = $"Production speed x{speed:0}";
                return true;
            case "heal_all":
                int healed = 0;
                foreach (var u in FogOfWarManager.RegisteredUnits)
                    if (u != null && !u.IsDead && u.teamId == team) { u.currentHealth = u.maxHealth; healed++; }
                message = $"Healed {healed} units";
                return true;
            case "win":
                foreach (var tc in FindObjectsByType<TownCenter>())
                    if (tc != null && tc.teamId != team && !tc.IsDestroyed) { tc.TakeDamage(999999); message = "Enemy Town Center destroyed"; return true; }
                message = "no enemy Town Center";
                return false;
            default:
                message = $"unknown cheat '{cmd}'";
                return false;
        }
    }

    private void DrawClientCheatWindow(int windowId)
    {
        GUILayout.Space(4);
        GUI.color = Color.yellow;
        GUILayout.Label(string.IsNullOrEmpty(LastClientMessage) ? "Komutlar host'a gider ve senin takımına uygulanır." : LastClientMessage);
        GUI.color = Color.white;
        scrollPosition = GUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

        GUILayout.Label("<b>Ekonomi</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("+500 Kaynak")) SendCheat("resources");
        if (GUILayout.Button("+10 Nüfus")) SendCheat("pop");
        if (GUILayout.Button("Tüm Çağlar/Teknolojiler")) SendCheat("unlock_all");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        foreach (float speed in new[] { 1f, 5f, 10f })
            if (GUILayout.Button($"Üretim x{speed:0}")) SendCheat("speed", speed.ToString(System.Globalization.CultureInfo.InvariantCulture));
        GUILayout.EndHorizontal();

        GUILayout.Label("<b>Birim üret</b>");
        GUILayout.BeginHorizontal();
        int column = 0;
        foreach (UnitType type in Enum.GetValues(typeof(UnitType)))
        {
            if (GUILayout.Button(type.ToString())) SendCheat("unit", type.ToString());
            if (++column % 3 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
        }
        GUILayout.EndHorizontal();

        GUILayout.Label("<b>Bina kur</b>");
        GUILayout.BeginHorizontal();
        column = 0;
        foreach (BuildingType type in new[] { BuildingType.Barracks, BuildingType.ArcheryRange, BuildingType.Academy, BuildingType.Stable, BuildingType.SiegeWorkshop, BuildingType.Observatory, BuildingType.House, BuildingType.GatheringCamp })
        {
            if (GUILayout.Button(type.ToString())) SendCheat("building", type.ToString());
            if (++column % 3 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
        }
        GUILayout.EndHorizontal();

        GUILayout.Label("<b>Hava</b>");
        GUILayout.BeginHorizontal();
        foreach (WeatherType weather in new[] { WeatherType.Clear, WeatherType.Rain, WeatherType.Storm, WeatherType.Heatwave })
            if (GUILayout.Button(weather.ToString())) SendCheat("weather", weather.ToString());
        GUILayout.EndHorizontal();

        GUILayout.Label("<b>Savaş</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Tüm Birimleri İyileştir")) SendCheat("heal_all");
        if (GUILayout.Button("Rakip Town Center'ı Yık (Zafer)")) SendCheat("win");
        GUILayout.EndHorizontal();

        GUILayout.EndScrollView();
        if (GUILayout.Button("Kapat (F1)", GUILayout.Height(24))) isOpen = false;
        GUI.DragWindow(new Rect(0, 0, 10000, 30));
    }

    private static void SendCheat(string cmd, string arg = "")
    {
        if (!FusionCommands.SendCheat(cmd, arg)) LastClientMessage = "Host'a bağlı değilsin.";
    }
}
