using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// DebugCheatManager (Adım 0 / Master Spec Section 99: Debug Mode)
/// Provides an in-game cheat and debugging interface for rapid prototyping,
/// testing combat math, resources, age advancement, vision, weather, and victory triggers.
/// Accessible via F1 or the persistent on-screen button [🛠️ CHEATS / DEBUG].
/// </summary>
public class DebugCheatManager : MonoBehaviour
{
    public static DebugCheatManager Instance { get; private set; }

    [Header("State")]
    public bool isOpen = false;

    private Rect windowRect = new Rect(25, 45, 540, 500);
    private int selectedTab = 0;
    private readonly string[] tabNames = new string[] { "💰 Economy", "⚔️ Selection", "👥 Spawn", "🗺️ Vision/Weather", "🏆 Victory/Defeat" };

    private string statusMessage = "Press F1 or click top-right button to toggle. Ready.";
    private float statusTimer = 6f;

    // Tab 1: Economy
    private string selectedEconomyTeam = "Player1";

    // Tab 3: Spawn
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
        // 1. Persistent Quick-Access Button at Top Right
        GUI.backgroundColor = isOpen ? new Color(0.9f, 0.3f, 0.3f, 0.95f) : new Color(0.18f, 0.55f, 0.85f, 0.92f);
        if (GUI.Button(new Rect(Screen.width - 180, 8, 170, 32), isOpen ? "❌ CLOSE CHEATS (F1)" : "🛠️ CHEATS / DEBUG (F1)"))
        {
            isOpen = !isOpen;
        }
        GUI.backgroundColor = Color.white;

        if (!isOpen) return;

        // 2. Draggable Console Window
        windowRect = GUI.Window(8888, windowRect, DrawCheatWindow, "🛠️ RTS CHEAT & DEBUG CONSOLE (CSE377)");
    }

    private void DrawCheatWindow(int windowId)
    {
        GUILayout.Space(6);

        // Status banner
        GUI.color = Color.yellow;
        GUILayout.Label($"[STATUS]: {statusMessage}");
        GUI.color = Color.white;

        GUILayout.Space(4);

        // Navigation Tabs
        selectedTab = GUILayout.Toolbar(selectedTab, tabNames, GUILayout.Height(28));
        GUILayout.Space(8);

        switch (selectedTab)
        {
            case 0: DrawEconomyTab(); break;
            case 1: DrawSelectionTab(); break;
            case 2: DrawSpawnTab(); break;
            case 3: DrawVisionWeatherTab(); break;
            case 4: DrawGameStateTab(); break;
        }

        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Close Window (F1)", GUILayout.Height(26)))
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
    // TAB 1: ECONOMY & AGE
    // ==========================================
    private void DrawEconomyTab()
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
        if (GUILayout.Button("Zero Resources (Test Shortage)"))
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
        GUILayout.Label("<b>Age Advancement & Pop Cap Override:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Set Age I (Pop: 20)")) SetAge(selectedEconomyTeam, 1, 20);
        if (GUILayout.Button("Set Age II (Pop: 30)")) SetAge(selectedEconomyTeam, 2, 30);
        if (GUILayout.Button("Set Age III (Pop: 40)")) SetAge(selectedEconomyTeam, 3, 40);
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
    // TAB 2: SELECTION SYSTEM & COMBAT VALUES
    // ==========================================
    private void DrawSelectionTab()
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
            GUILayout.Label($"HP: {u.currentHealth} / {u.maxHealth} | Atk: {u.attackDamage} | Armor: {u.armor} | Range: {u.attackRange:F1}");
            GUILayout.Label($"<b>Arithmetic Value:</b> {u.unitValue} (Range: 0–10 | Factor: {(u.unitValue == 0 ? "0.5x (Derivative)" : u.unitValue >= 10 ? "2.0x (Overload)" : "1.0x (Standard)")})");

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
            GUILayout.Label("<b>Arithmetic Value Cheats (Section 27 Math):</b>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Val = 0 (0.5x Dmg)"))
            {
                foreach (var sel in units) if (sel != null) sel.unitValue = 0;
                SetStatus("Set value = 0 (Derivative 0.5x combat state)");
            }
            if (GUILayout.Button("Val = 5 (1.0x)"))
            {
                foreach (var sel in units) if (sel != null) sel.unitValue = 5;
                SetStatus("Set value = 5 (Standard combat state)");
            }
            if (GUILayout.Button("Val = 10 (2.0x Dmg)"))
            {
                foreach (var sel in units) if (sel != null) sel.unitValue = 10;
                SetStatus("Set value = 10 (Overload 2.0x combat state)");
            }
            if (GUILayout.Button("Val +1"))
            {
                foreach (var sel in units) if (sel != null && sel.unitValue < 10) sel.unitValue++;
                SetStatus("Incremented arithmetic value");
            }
            if (GUILayout.Button("Val -1"))
            {
                foreach (var sel in units) if (sel != null && sel.unitValue > 0) sel.unitValue--;
                SetStatus("Decremented arithmetic value");
            }
            GUILayout.EndHorizontal();
        }
        else if (building != null)
        {
            GUILayout.Label($"<b>Selected Building:</b> {building.name} (Team: {building.teamId}, Type: {building.buildingType})");
            GUILayout.Label($"HP: {building.currentHealth} / {building.maxHealth} | Armor: {building.armor} | Queue: {building.QueueCount}");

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
    // TAB 3: INSTANT UNIT SPAWNING
    // ==========================================
    private void DrawSpawnTab()
    {
        GUILayout.Label("<b>Spawn For Team:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(spawnTeam == "Player1", "Player 1 (Blue)")) spawnTeam = "Player1";
        if (GUILayout.Toggle(spawnTeam == "Player2", "Player 2 (Red)")) spawnTeam = "Player2";
        GUILayout.EndHorizontal();

        GUILayout.Space(6);
        GUILayout.Label("<b>Instant Unit Creation:</b>");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Spawn Worker")) SpawnUnit(spawnTeam, UnitType.Worker);
        if (GUILayout.Button("Spawn Spearman")) SpawnUnit(spawnTeam, UnitType.Spearman);
        if (GUILayout.Button("Spawn Archer")) SpawnUnit(spawnTeam, UnitType.Archer);
        if (GUILayout.Button("Spawn Cavalry")) SpawnUnit(spawnTeam, UnitType.Cavalry);
        GUILayout.EndHorizontal();

        GUILayout.Space(8);
        GUILayout.Label("<i>Units spawn near team's Town Center or near current camera focus.</i>");
    }

    private void SpawnUnit(string team, UnitType type)
    {
        Vector3 spawnPos = Vector3.zero;

        // Try locating team TownCenter
        TownCenter[] tcs = FindObjectsByType<TownCenter>();
        foreach (var tc in tcs)
        {
            if (tc != null && tc.teamId == team && !tc.IsDestroyed)
            {
                spawnPos = tc.transform.position + new Vector3(UnityEngine.Random.Range(-3f, 3f), 0, UnityEngine.Random.Range(-3f, 3f));
                break;
            }
        }

        if (spawnPos == Vector3.zero)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
                Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
                if (groundPlane.Raycast(ray, out float enter))
                {
                    spawnPos = ray.GetPoint(enter) + new Vector3(UnityEngine.Random.Range(-2f, 2f), 0, UnityEngine.Random.Range(-2f, 2f));
                }
            }
        }
        spawnPos.y = 1f;

        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        obj.name = $"{team}_{type}_CheatSpawned";
        obj.transform.position = spawnPos;

        Unit unit = null;
        if (type == UnitType.Worker)
        {
            unit = obj.AddComponent<WorkerUnit>();
            unit.maxHealth = 100;
            unit.currentHealth = 100;
            unit.unitValue = 5;
        }
        else
        {
            unit = obj.AddComponent<Unit>();
            unit.unitType = type;
            if (type == UnitType.Spearman)
            {
                unit.counterType = CounterType.Spear;
                unit.maxHealth = 120; unit.currentHealth = 120;
                unit.attackDamage = 14; unit.armor = 2;
                unit.attackRange = 1.8f; unit.moveSpeed = 3.6f;
                unit.unitValue = 6;
            }
            else if (type == UnitType.Archer)
            {
                unit.counterType = CounterType.Ranged;
                unit.maxHealth = 80; unit.currentHealth = 80;
                unit.attackDamage = 12; unit.armor = 0;
                unit.attackRange = 5.5f; unit.moveSpeed = 3.4f;
                unit.unitValue = 5;
            }
            else if (type == UnitType.Cavalry)
            {
                unit.counterType = CounterType.Cavalry;
                unit.maxHealth = 180; unit.currentHealth = 180;
                unit.attackDamage = 18; unit.armor = 3;
                unit.attackRange = 1.5f; unit.moveSpeed = 4.8f;
                unit.unitValue = 8;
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
        else
        {
            GUILayout.Label("FogOfWarManager not found.");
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
