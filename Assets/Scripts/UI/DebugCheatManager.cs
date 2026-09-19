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
/// - Technology research cheats (Forging, Scale Armor, Ballistics, Wheelbarrow)
/// - Mathematical Value and Operation cheats (ADD, SUB, MUL, DIV, POW, DERIV, MEASURE)
/// - Environmental Weather & Fog-of-War controls
/// Accessible via F1 key or top-right button.
/// </summary>
public class DebugCheatManager : MonoBehaviour
{
    public static DebugCheatManager Instance { get; private set; }

    [Header("State")]
    public bool isOpen = false;

    private Rect windowRect = new Rect(25, 40, 600, 520);
    private int selectedTab = 0;
    private readonly string[] tabNames = new string[] { "💰 Eco/Tech", "⚔️ Selection/Math", "👥 Units", "🏗️ Buildings", "🗺️ Vision/Weather", "🏆 Victory" };

    private string statusMessage = "Press F1 or click top-right button to toggle. Ready.";
    private float statusTimer = 6f;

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
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
        {
            isOpen = !isOpen;
        }

        if (statusTimer > 0)
        {
            statusTimer -= Time.deltaTime;
        }
    }

    private void OnGUI()
    {
        GUI.backgroundColor = isOpen ? new Color(0.9f, 0.3f, 0.3f, 0.95f) : new Color(0.18f, 0.55f, 0.85f, 0.92f);
        if (GUI.Button(new Rect(Screen.width - 180, 8, 170, 32), isOpen ? "❌ CLOSE CHEATS (F1)" : "🛠️ CHEATS / DEBUG (F1)"))
        {
            isOpen = !isOpen;
        }
        GUI.backgroundColor = Color.white;

        if (!isOpen) return;

        windowRect = GUI.Window(8888, windowRect, DrawCheatWindow, "🛠️ RTS CHEAT & DEBUG CONSOLE (CSE-377)");
    }

    private void DrawCheatWindow(int windowId)
    {
        GUILayout.Space(4);

        GUI.color = Color.yellow;
        GUILayout.Label($"[STATUS]: {statusMessage}");
        GUI.color = Color.white;

        GUILayout.Space(4);
        selectedTab = GUILayout.Toolbar(selectedTab, tabNames, GUILayout.Height(28));
        GUILayout.Space(6);

        switch (selectedTab)
        {
            case 0: DrawEconomyTechTab(); break;
            case 1: DrawSelectionMathTab(); break;
            case 2: DrawSpawnUnitsTab(); break;
            case 3: DrawSpawnBuildingsTab(); break;
            case 4: DrawVisionWeatherTab(); break;
            case 5: DrawGameStateTab(); break;
        }

        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Close Window (F1)", GUILayout.Height(24)))
        {
            isOpen = false;
        }

        GUI.DragWindow(new Rect(0, 0, 10000, 30));
    }

    private void SetStatus(string msg)
    {
        statusMessage = msg;
        statusTimer = 5f;
        Debug.Log($"[CheatConsole] {msg}");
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
            GUILayout.Label($"Techs: Forging:{(eco.hasForging ? "✅" : "❌")} | Armor:{(eco.hasScaleArmor ? "✅" : "❌")} | Ballistics:{(eco.hasBallistics ? "✅" : "❌")} | Wheelbarrow:{(eco.hasWheelbarrow ? "✅" : "❌")}");
        }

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
        GUILayout.Label("<b>Age Advancement:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Set Age I (Pop: 20)")) SetAge(selectedEconomyTeam, 1, 20);
        if (GUILayout.Button("Set Age II (Pop: 30)")) SetAge(selectedEconomyTeam, 2, 30);
        if (GUILayout.Button("Set Age III (Pop: 40)")) SetAge(selectedEconomyTeam, 3, 40);
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUILayout.Label("<b>Military & Economy Technologies (Academy):</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Unlock All Techs"))
        {
            if (PlayerEconomy.Instance != null)
            {
                PlayerEconomy.Instance.ResearchForging(selectedEconomyTeam);
                PlayerEconomy.Instance.ResearchScaleArmor(selectedEconomyTeam);
                PlayerEconomy.Instance.ResearchBallistics(selectedEconomyTeam);
                PlayerEconomy.Instance.ResearchWheelbarrow(selectedEconomyTeam);
                SetStatus($"Unlocked all technologies for {selectedEconomyTeam}");
            }
        }
        if (GUILayout.Button("+Forging (+2 ATK)")) PlayerEconomy.Instance?.ResearchForging(selectedEconomyTeam);
        if (GUILayout.Button("+Armor (+2 Arm)")) PlayerEconomy.Instance?.ResearchScaleArmor(selectedEconomyTeam);
        if (GUILayout.Button("+Ballistics (+1.5m)")) PlayerEconomy.Instance?.ResearchBallistics(selectedEconomyTeam);
        if (GUILayout.Button("+Wheelbarrow")) PlayerEconomy.Instance?.ResearchWheelbarrow(selectedEconomyTeam);
        GUILayout.EndHorizontal();
    }

    private void AddResources(string team, int f, int w, int g, int ess)
    {
        if (PlayerEconomy.Instance != null)
        {
            var eco = PlayerEconomy.Instance.GetEconomy(team);
            eco.food += f;
            eco.wood += w;
            eco.gold += g;
            eco.numberEssence += ess;
            PlayerEconomy.Instance.NotifyResourcesChanged();
            SetStatus($"Added +{f}F, +{w}W, +{g}G, +{ess}Ess to {team}");
        }
    }

    private void SetAge(string team, int age, int maxPop)
    {
        if (PlayerEconomy.Instance != null)
        {
            var eco = PlayerEconomy.Instance.GetEconomy(team);
            eco.currentAge = age;
            eco.maxPopulation = maxPop;
            PlayerEconomy.Instance.NotifyResourcesChanged();
            SetStatus($"Set {team} to Age {age} (Pop Cap: {maxPop})");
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
            GUILayout.Label($"<b>Arithmetic Value:</b> {u.unitValue} | Multiplier: {CombatSystem.GetValueMultiplier(u.unitValue):F2}x | Revealed: {u.isValueRevealed}");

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
            if (GUILayout.Button("ADD (+2)")) { foreach (var sel in units) if (sel != null) sel.ModifyValue(2); SetStatus("Cast ADD (+2)"); }
            if (GUILayout.Button("SUBTRACT (-2)")) { foreach (var sel in units) if (sel != null) sel.ModifyValue(-2); SetStatus("Cast SUBTRACT (-2)"); }
            if (GUILayout.Button("MULTIPLY (x2)")) { foreach (var sel in units) if (sel != null) sel.SetValue(sel.unitValue * 2); SetStatus("Cast MULTIPLY (x2)"); }
            if (GUILayout.Button("DIVIDE (/2)")) { foreach (var sel in units) if (sel != null) sel.SetValue(sel.unitValue / 2); SetStatus("Cast DIVIDE (/2)"); }
            if (GUILayout.Button("POWER (^2)")) { foreach (var sel in units) if (sel != null) sel.SetValue(sel.unitValue * sel.unitValue); SetStatus("Cast POWER (^2)"); }
            if (GUILayout.Button("DERIVATIVE (=0)")) { foreach (var sel in units) if (sel != null) sel.SetValue(0); SetStatus("Cast DERIVATIVE (=0)"); }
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
        GUILayout.Label("<b>Instant Unit Creation (Master Spec Section 8.1):</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Worker\n(30HP, 2Atk)")) SpawnUnit(spawnTeam, UnitType.Worker);
        if (GUILayout.Button("Spearman\n(50HP, 6Atk, V:2)")) SpawnUnit(spawnTeam, UnitType.Spearman);
        if (GUILayout.Button("Archer\n(30HP, 5Atk, V:3)")) SpawnUnit(spawnTeam, UnitType.Archer);
        GUILayout.EndHorizontal();

        GUILayout.Space(4);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Cavalry\n(70HP, 7Atk, V:4)")) SpawnUnit(spawnTeam, UnitType.Cavalry);
        if (GUILayout.Button("Siege Engine\n(90HP, 20Atk, V:5)")) SpawnUnit(spawnTeam, UnitType.Siege);
        if (GUILayout.Button("Numeric Adept\n(25HP, 3Atk, V:1)")) SpawnUnit(spawnTeam, UnitType.NumericAdept);
        GUILayout.EndHorizontal();

        GUILayout.Space(8);
        GUILayout.Label("<i>Units spawn near team's Town Center or near camera center.</i>");
    }

    private void SpawnUnit(string team, UnitType type)
    {
        Vector3 spawnPos = FindSpawnLocation(team);
        spawnPos.y = 1f;

        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        obj.name = $"{team}_{type}_CheatSpawned";
        obj.transform.position = spawnPos;

        Unit unit = null;
        if (type == UnitType.Worker)
        {
            unit = obj.AddComponent<WorkerUnit>();
            unit.maxHealth = 30;
            unit.currentHealth = 30;
            unit.attackDamage = 2;
            unit.armor = 0;
            unit.moveSpeed = 3.0f;
            unit.unitValue = 0;
        }
        else
        {
            unit = obj.AddComponent<Unit>();
            unit.unitType = type;
            switch (type)
            {
                case UnitType.Spearman:
                    unit.counterType = CounterType.Spear;
                    unit.maxHealth = 50; unit.currentHealth = 50;
                    unit.attackDamage = 6; unit.armor = 2;
                    unit.attackRange = 1.0f; unit.moveSpeed = 3.0f;
                    unit.unitValue = 2;
                    break;
                case UnitType.Archer:
                    unit.counterType = CounterType.Ranged;
                    unit.maxHealth = 30; unit.currentHealth = 30;
                    unit.attackDamage = 5; unit.armor = 0;
                    unit.attackRange = 5.0f; unit.moveSpeed = 3.0f;
                    unit.unitValue = 3;
                    break;
                case UnitType.Cavalry:
                    unit.counterType = CounterType.Cavalry;
                    unit.maxHealth = 70; unit.currentHealth = 70;
                    unit.attackDamage = 7; unit.armor = 1;
                    unit.attackRange = 1.0f; unit.moveSpeed = 5.5f;
                    unit.unitValue = 4;
                    break;
                case UnitType.Siege:
                    unit.counterType = CounterType.None;
                    unit.maxHealth = 90; unit.currentHealth = 90;
                    unit.attackDamage = 20; unit.armor = 0;
                    unit.attackRange = 6.0f; unit.moveSpeed = 2.0f;
                    unit.unitValue = 5;
                    break;
                case UnitType.NumericAdept:
                    unit.counterType = CounterType.None;
                    unit.maxHealth = 25; unit.currentHealth = 25;
                    unit.attackDamage = 3; unit.armor = 0;
                    unit.attackRange = 4.0f; unit.moveSpeed = 3.0f;
                    unit.unitValue = 1;
                    break;
            }
        }

        unit.teamId = team;
        Renderer r = obj.GetComponent<Renderer>();
        if (r != null)
        {
            Color teamCol = (team == "Player1") ? new Color(0.15f, 0.5f, 0.95f) : new Color(0.9f, 0.2f, 0.2f);
            r.material.color = teamCol;
        }

        obj.AddComponent<NetworkedUnit>();
        if (WorldDecorator.Instance != null)
        {
            WorldDecorator.Instance.DecorateUnit(unit);
        }

        SetStatus($"Spawned {type} for {team} at {spawnPos}");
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
        if (GUILayout.Button("Barracks\n(Kışla)")) SpawnBuilding(spawnTeam, BuildingType.Barracks);
        if (GUILayout.Button("Archery Range\n(Okçu Alanı)")) SpawnBuilding(spawnTeam, BuildingType.ArcheryRange);
        if (GUILayout.Button("Academy\n(Akademi)")) SpawnBuilding(spawnTeam, BuildingType.Academy);
        GUILayout.EndHorizontal();

        GUILayout.Space(4);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Stable\n(Ahır - Age II)")) SpawnBuilding(spawnTeam, BuildingType.Stable);
        if (GUILayout.Button("Siege Workshop\n(Kuşatma - Age II)")) SpawnBuilding(spawnTeam, BuildingType.SiegeWorkshop);
        if (GUILayout.Button("Observatory\n(Gözlemevi)")) SpawnBuilding(spawnTeam, BuildingType.Observatory);
        GUILayout.EndHorizontal();
    }

    private void SpawnBuilding(string team, BuildingType type)
    {
        Vector3 spawnPos = FindSpawnLocation(team);
        spawnPos.y = 1f;

        GameObject bObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bObj.name = $"{team}_{type}_CheatSpawned";
        bObj.transform.position = spawnPos;
        bObj.transform.localScale = new Vector3(2.5f, 2f, 2.5f);

        Building b = null;
        switch (type)
        {
            case BuildingType.Barracks:      b = bObj.AddComponent<Barracks>(); break;
            case BuildingType.ArcheryRange:  b = bObj.AddComponent<ArcheryRange>(); break;
            case BuildingType.Stable:        b = bObj.AddComponent<Stable>(); break;
            case BuildingType.SiegeWorkshop: b = bObj.AddComponent<SiegeWorkshop>(); break;
            case BuildingType.Observatory:   b = bObj.AddComponent<Observatory>(); break;
            case BuildingType.Academy:       b = bObj.AddComponent<Academy>(); break;
            default:                         b = bObj.AddComponent<Barracks>(); break;
        }

        b.teamId = team;
        bObj.AddComponent<NetworkedBuilding>();
        if (WorldDecorator.Instance != null)
        {
            WorldDecorator.Instance.DecorateBuilding(b);
        }
        SetStatus($"Spawned {type} for {team} at {spawnPos}");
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
}
