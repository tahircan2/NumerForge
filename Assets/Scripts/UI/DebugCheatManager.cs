using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Development cheat menu (F1 or the key left of 1). Host and client draw the same window; every button becomes a
/// (cmd, arg) command. The host runs it directly, a client sends it to the host, which applies it to the sending
/// connection's team. Available only when the host enables "Hileler" in the lobby.
/// </summary>
public class DebugCheatManager : MonoBehaviour
{
    public static DebugCheatManager Instance { get; private set; }

    /// <summary>Lobby setting "Hileler açık": the host toggles it, both players see it; off by default so a release ships without cheats.</summary>
    public static bool CheatsAvailable { get; set; }

    public static string LastCheatMessage { get; private set; } = "";
    public static string LastClientMessage = "";

    /// <summary>True while the mouse is over the open menu, so world clicks do not fall through the IMGUI window.</summary>
    public static bool BlocksPointer
    {
        get
        {
            if (Instance == null || !Instance.isOpen || !CheatsAvailable || Mouse.current == null) return false;
            Vector2 m = Mouse.current.position.ReadValue();
            float s = GuiScale;
            return Instance.windowRect.Contains(new Vector2(m.x / s, (Screen.height - m.y) / s));
        }
    }

    [Header("State")]
    public bool isOpen;

    private Rect windowRect = new Rect(24, 64, 760, 600);
    private Vector2 scroll;
    private int tab;
    private bool forEnemy;
    private int spawnCount = 1;
    private string localStatus = "";

    private static readonly float[] Speeds = { 1f, 5f, 10f };
    private static readonly int[] ValuePresets = { 0, 2, 3, 4, 5, 10 };
    private static readonly string[] CastOps = { "ADD", "SUBTRACT", "MULTIPLY", "DIVIDE", "POWER", "DERIVATIVE", "MEASURE" };

    private static float GuiScale => Mathf.Clamp(Screen.height / 1080f, 0.75f, 2f);
    private static bool En => GameSettings.Language == 1;
    private static string L(string tr, string en) => En ? en : tr;
    private static string LocalTeam => SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam)
        ? SelectionManager.Instance.playerTeam : "Player1";
    private static string Opponent(string team) => team == "Player1" ? "Player2" : "Player1";
    private static bool IsAuthority => CombatSystem.IsAuthority;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void Update()
    {
        if (!CheatsAvailable) { isOpen = false; return; }
        var kb = Keyboard.current;
        if (kb == null || SelectionManager.IsTypingInField) return;
        if (kb.f1Key.wasPressedThisFrame || kb.backquoteKey.wasPressedThisFrame) isOpen = !isOpen;
    }

    // ==========================================
    // Window
    // ==========================================
    private void OnGUI()
    {
        if (!isOpen || !CheatsAvailable) return;
        EnsureStyles();
        float s = GuiScale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        windowRect = GUI.Window(8888, windowRect, DrawWindow, L("HİLE MENÜSÜ", "CHEAT MENU"), sWindow);
        windowRect.x = Mathf.Clamp(windowRect.x, 0, Screen.width / s - windowRect.width);
        windowRect.y = Mathf.Clamp(windowRect.y, 0, Screen.height / s - windowRect.height);
        GUI.matrix = Matrix4x4.identity;
    }

    private void DrawWindow(int id)
    {
        string team = LocalTeam;
        GUILayout.Label(IsAuthority
            ? L($"{TeamColors.PlayerLabel(team)} takımı • host olarak doğrudan uygulanır", $"Team {TeamColors.PlayerLabel(team)} • applied directly as host")
            : L($"{TeamColors.PlayerLabel(team)} takımı • komutlar host'a gider", $"Team {TeamColors.PlayerLabel(team)} • commands go to the host"), sMuted);

        string[] tabs = { L("Ekonomi", "Economy"), L("Birimler", "Units"), L("Binalar", "Buildings"), L("Seçim", "Selection"), L("Harita & Maç", "Map & Match") };
        int prev = tab;
        tab = GUILayout.Toolbar(tab, tabs, sTab, GUILayout.Height(32));
        if (tab != prev) scroll = Vector2.zero;

        scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
        switch (tab)
        {
            case 0: DrawEconomy(team); break;
            case 1: DrawUnits(); break;
            case 2: DrawBuildings(); break;
            case 3: DrawSelection(); break;
            case 4: DrawMapMatch(); break;
        }
        GUILayout.EndScrollView();

        GUILayout.BeginHorizontal(sStatusBar);
        string status = IsAuthority ? localStatus : LastClientMessage;
        GUILayout.Label(string.IsNullOrEmpty(status) ? L("Hazır.", "Ready.") : status, sStatus, GUILayout.ExpandWidth(true));
        if (GUILayout.Button(L("Kapat  (F1 / `)", "Close  (F1 / `)"), sButton, GUILayout.Width(150), GUILayout.Height(26))) isOpen = false;
        GUILayout.EndHorizontal();

        GUI.DragWindow(new Rect(0, 0, 10000, 28));
    }

    private void DrawEconomy(string team)
    {
        var eco = PlayerEconomy.Instance != null ? PlayerEconomy.Instance.GetEconomy(team) : null;
        if (eco != null)
            GUILayout.Label(L($"Yemek {eco.food}   Odun {eco.wood}   Altın {eco.gold}   Öz {eco.numberEssence}   Nüfus {eco.currentPopulation}/{eco.maxPopulation}   Çağ {eco.currentAge}",
                              $"Food {eco.food}   Wood {eco.wood}   Gold {eco.gold}   Essence {eco.numberEssence}   Pop {eco.currentPopulation}/{eco.maxPopulation}   Age {eco.currentAge}"), sInfo);

        Section(L("Kaynaklar", "Resources"));
        Row(4,
            (L("+500 hepsi", "+500 all"), () => Send("res", "all")),
            (L("+100 yemek", "+100 food"), () => Send("res", "food")),
            (L("+100 odun", "+100 wood"), () => Send("res", "wood")),
            (L("+100 altın", "+100 gold"), () => Send("res", "gold")),
            (L("+50 öz", "+50 essence"), () => Send("res", "essence")),
            (L("+10 nüfus", "+10 population"), () => Send("pop")),
            (L("Kaynakları sıfırla", "Zero resources"), () => Send("res", "zero")));

        Section(L($"Üretim hızı (eğitim / inşa / araştırma): x{GameData.DevProductionSpeed:0}", $"Production speed (train / build / research): x{GameData.DevProductionSpeed:0}"));
        var speeds = new List<(string, Action)>();
        foreach (float sp in Speeds) { float v = sp; speeds.Add(($"x{v:0}", () => Send("speed", v.ToString(CultureInfo.InvariantCulture)))); }
        Row(3, speeds.ToArray());

        Section(L("Çağlar ve teknolojiler (anında, bedava)", "Ages and technologies (instant, free)"));
        var techs = new List<(string, Action)>();
        foreach (var tech in GameData.Technologies)
        {
            if (tech.IsAge && tech.age <= 1) continue;
            string key = tech.key;
            bool done = eco != null && eco.researched.Contains(key);
            techs.Add(((done ? "✓ " : "") + UiText.Translate(tech.name), () => Send("tech", key)));
        }
        Row(3, techs.ToArray());
        Row(1, (L("Tüm çağ ve teknolojileri aç", "Unlock every age and technology"), () => Send("unlock_all")));
    }

    private void DrawUnits()
    {
        TargetAndCount(true);
        Section(L("Birim üret (units.json değerleri)", "Spawn units (units.json stats)"));
        var items = new List<(string, Action)>();
        foreach (UnitType type in Enum.GetValues(typeof(UnitType)))
        {
            var d = GameData.GetUnit(type);
            string arg = $"{type}*{spawnCount}";
            items.Add(($"{UiText.Translate(d.name)}\n<size=11>{d.hp} HP • {d.baseDamage} ATK • V{d.baseValue}</size>", () => Send(Scoped("unit"), arg)));
        }
        Row(3, 46f, items.ToArray());
        GUILayout.Label(L("Birimler Town Center'ın yanında doğar.", "Units appear next to the Town Center."), sMuted);
    }

    private void DrawBuildings()
    {
        TargetAndCount(false);
        Section(L("Anında bina (Town Center yakınındaki ilk boş yer)", "Instant building (first free site near the Town Center)"));
        var items = new List<(string, Action)>();
        foreach (BuildingType type in Enum.GetValues(typeof(BuildingType)))
        {
            if (type == BuildingType.TownCenter) continue;
            var d = GameData.GetBuilding(type);
            string arg = type.ToString();
            items.Add(($"{UiText.Translate(d.name)}\n<size=11>{d.hp} HP</size>", () => Send(Scoped("building"), arg)));
        }
        Row(3, 46f, items.ToArray());
    }

    private void DrawSelection()
    {
        var sel = SelectionManager.Instance;
        var units = sel != null ? sel.SelectedUnits : null;
        var building = sel != null ? sel.SelectedBuilding : null;

        if (units != null && units.Count > 0)
        {
            var u = units[0];
            GUILayout.Label($"{UiText.Translate(GameData.GetUnit(u.unitType).name)} ×{units.Count}   HP {u.currentHealth}/{u.maxHealth}   ATK {u.attackDamage}   " +
                            L($"Değer {u.unitValue} ({GameData.ValueMultiplier(u.unitValue):0.00}x)", $"Value {u.unitValue} ({GameData.ValueMultiplier(u.unitValue):0.00}x)"), sInfo);

            Section(L("Can", "Health"));
            Row(3, (L("Tam can", "Full health"), () => SendSel("heal", units)),
                   (L("Can = 1", "Health = 1"), () => SendSel("hp1", units)),
                   (L("Öldür", "Kill"), () => SendSel("kill", units)));

            Section(L("Değer", "Value"));
            var presets = new List<(string, Action)>();
            foreach (int v in ValuePresets) { int n = v; presets.Add(($"V = {n}  ({GameData.ValueMultiplier(n):0.##}x)", () => SendSel("set", units, n))); }
            Row(3, presets.ToArray());
            Row(3, (L("Değer +1", "Value +1"), () => SendSel("inc", units)),
                   (L("Değer −1", "Value −1"), () => SendSel("dec", units)),
                   (L("Değeri göster", "Reveal value"), () => SendSel("reveal", units)));

            Section(L("Operasyon (en yakın Sayısal Adept'in, kurallar geçerli)", "Operation (nearest own Numeric Adept, rules apply)"));
            var ops = new List<(string, Action)>();
            foreach (string op in CastOps)
            {
                string o = op;
                int n = o == "ADD" || o == "SUBTRACT" || o == "MULTIPLY" || o == "DIVIDE" || o == "POWER" ? 2 : 0;
                ops.Add((n > 0 ? $"{o} {n}" : o, () => SendSel("cast." + o, units, n)));
            }
            Row(4, ops.ToArray());
        }
        else if (building != null)
        {
            GUILayout.Label($"{UiText.Translate(GameData.GetBuilding(building.buildingType).name)}   HP {building.currentHealth}/{building.maxHealth}", sInfo);
            Section(L("Bina", "Building"));
            string bid = building.buildingId;
            Row(3, (L("Tam can", "Full health"), () => Send("bsel.heal", bid)),
                   (L("Can = 1", "Health = 1"), () => Send("bsel.hp1", bid)),
                   (L("Yık", "Destroy"), () => Send("bsel.kill", bid)));
        }
        else GUILayout.Label(L("Önce sahnede bir birim veya bina seç.", "Select a unit or building in the scene first."), sMuted);
    }

    private void DrawMapMatch()
    {
        Section(L("Görüş", "Vision"));
        var fog = FogOfWarManager.Instance;
        Row(2,
            (fog != null && fog.revealAllMap ? L("Sis: AÇIK HARİTA (kapat)", "Fog: MAP REVEALED (restore)") : L("Sis: normal (haritayı aç)", "Fog: normal (reveal map)"), () =>
            {
                if (fog == null) return;
                fog.revealAllMap = !fog.revealAllMap;
                SetStatus(fog.revealAllMap ? L("Harita açıldı (yalnız bu ekranda).", "Map revealed (this screen only).") : L("Sis geri geldi.", "Fog restored."));
            }),
            (L("Tüm birim değerlerini göster", "Reveal every unit value"), () => { RevealValues(); Send("reveal_values"); }));

        Section(L("Hava", "Weather"));
        Row(4,
            (L("Açık", "Clear"), () => Send("weather", nameof(WeatherType.Clear))),
            (L("Yağmur", "Rain"), () => Send("weather", nameof(WeatherType.Rain))),
            (L("Fırtına", "Storm"), () => Send("weather", nameof(WeatherType.Storm))),
            (L("Sıcak dalga", "Heatwave"), () => Send("weather", nameof(WeatherType.Heatwave))));

        Section(L("Obelisk ispatları", "Obelisk proofs"));
        var proof = ObeliskProofManager.Instance;
        if (proof != null) GUILayout.Label(proof.HudLine(LocalTeam), sMuted);
        Row(2,
            (L("İspat olayını şimdi başlat", "Start a proof event now"), () => Send("proof_start")),
            (L("Bana bir ispat yaz", "Score one proof for me"), () => Send("proof_score")));

        Section(L("Savaş ve maç sonu", "Combat and match end"));
        Row(3,
            (L("Birimlerimi iyileştir", "Heal my units"), () => Send("heal_all")),
            (L("Zafer (rakip TC yıkılır)", "Victory (enemy TC falls)"), () => Send("win")),
            (L("Yenilgi (kendi TC'm yıkılır)", "Defeat (own TC falls)"), () => Send("lose")));
    }

    private void TargetAndCount(bool withCount)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(L("Hedef takım:", "Target team:"), sInfo, GUILayout.Width(110));
        if (GUILayout.Toggle(!forEnemy, L(" Ben", " Me"), sToggle, GUILayout.Width(90))) forEnemy = false;
        if (GUILayout.Toggle(forEnemy, L(" Rakip", " Opponent"), sToggle, GUILayout.Width(110))) forEnemy = true;
        if (withCount)
        {
            GUILayout.Space(24);
            GUILayout.Label(L("Adet:", "Count:"), sInfo, GUILayout.Width(52));
            foreach (int n in new[] { 1, 5, 10 })
                if (GUILayout.Toggle(spawnCount == n, $" {n}", sToggle, GUILayout.Width(52))) spawnCount = n;
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
    }

    private string Scoped(string cmd) => forEnemy ? "foe." + cmd : cmd;

    // ==========================================
    // Command routing
    // ==========================================
    private void Send(string cmd, string arg = "")
    {
        if (IsAuthority)
        {
            ExecuteForTeam(cmd, arg, LocalTeam, out string msg);
            SetStatus(msg);
        }
        else if (!FusionCommands.SendCheat(cmd, arg)) LastClientMessage = L("Host'a bağlı değilsin.", "Not connected to the host.");
        else LastClientMessage = L("Host'a gönderildi…", "Sent to the host…");
    }

    private void SendSel(string op, IReadOnlyList<Unit> units, int n = 0)
    {
        foreach (var u in new List<Unit>(units))
            if (u != null && !string.IsNullOrEmpty(u.unitId)) Send("sel." + op, $"{u.unitId}:{n}");
    }

    private void SetStatus(string msg)
    {
        localStatus = msg;
        Debug.Log($"[CheatConsole] {msg}");
    }

    private static void RevealValues()
    {
        foreach (var u in FogOfWarManager.RegisteredUnits) if (u != null) u.isValueRevealed = true;
    }

    /// <summary>Host only. `team` comes from the sending connection (or the local host player), never from the request body.</summary>
    public bool ExecuteForTeam(string cmd, string arg, string team, out string message)
    {
        bool ok = RunCheat(cmd ?? "", arg ?? "", team, out message);
        LastCheatMessage = message;
        Debug.Log($"[CheatConsole] {team} {cmd} {arg}: {(ok ? "OK" : "FAIL")} {message}");
        return ok;
    }

    private bool RunCheat(string cmd, string arg, string team, out string message)
    {
        message = "ok";
        if (!CheatsAvailable || !CombatSystem.IsAuthority || (team != "Player1" && team != "Player2")) { message = "cheats unavailable"; return false; }
        if (cmd.StartsWith("foe.", StringComparison.Ordinal)) { cmd = cmd.Substring(4); team = Opponent(team); }
        var eco = PlayerEconomy.Instance;
        switch (cmd)
        {
            case "res":
                switch (arg)
                {
                    case "all": AddResources(team, 500, 500, 500, 100); message = "+500 food/wood/gold, +100 essence"; return true;
                    case "food": AddResources(team, 100, 0, 0, 0); message = "+100 food"; return true;
                    case "wood": AddResources(team, 0, 100, 0, 0); message = "+100 wood"; return true;
                    case "gold": AddResources(team, 0, 0, 100, 0); message = "+100 gold"; return true;
                    case "essence": AddResources(team, 0, 0, 0, 50); message = "+50 essence"; return true;
                    case "zero":
                        var e = eco.GetEconomy(team);
                        e.food = e.wood = e.gold = e.numberEssence = 0;
                        eco.NotifyResourcesChanged();
                        message = "Resources zeroed";
                        return true;
                }
                message = $"unknown resource '{arg}'";
                return false;
            case "resources": // older clients
                AddResources(team, 500, 500, 500, 100);
                message = "+500 food/wood/gold, +100 essence";
                return true;
            case "pop":
                eco.GetEconomy(team).maxPopulation += 10;
                eco.NotifyResourcesChanged();
                message = "+10 max population";
                return true;
            case "speed":
                if (!float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out float speed) || Array.IndexOf(Speeds, speed) < 0)
                { message = "speed must be 1, 5 or 10"; return false; }
                GameData.DevProductionSpeed = speed;
                message = $"Production speed x{speed:0}";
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
            {
                string[] parts = arg.Split('*');
                int count = 1;
                if (!Enum.TryParse(parts[0], out UnitType unitType) || (parts.Length > 1 && (!int.TryParse(parts[1], out count) || count < 1 || count > 10)))
                { message = $"unknown unit '{arg}'"; return false; }
                for (int i = 0; i < count; i++) Unit.Create(unitType, team, FindSpawnLocation(team));
                message = $"Spawned {count}× {unitType} for {TeamColors.PlayerLabel(team)}";
                return true;
            }
            case "building":
                if (!Enum.TryParse(arg, out BuildingType buildingType) || buildingType == BuildingType.TownCenter) { message = $"unknown building '{arg}'"; return false; }
                bool placed = SpawnBuilding(team, buildingType);
                message = placed ? $"Spawned {buildingType} for {TeamColors.PlayerLabel(team)}" : $"No free {buildingType} site near the base";
                return placed;
            case "weather":
                if (!Enum.TryParse(arg, out WeatherType weather) || WeatherManager.Instance == null) { message = $"unknown weather '{arg}'"; return false; }
                WeatherManager.Instance.SetWeather(weather);
                message = $"Weather: {weather}";
                return true;
            case "reveal_values":
                RevealValues();
                message = "All unit values revealed";
                return true;
            case "heal_all":
                int healed = 0;
                foreach (var u in FogOfWarManager.RegisteredUnits)
                    if (u != null && !u.IsDead && u.teamId == team) { u.currentHealth = u.maxHealth; healed++; }
                message = $"Healed {healed} units";
                return true;
            case "win":
            case "lose":
            {
                string target = cmd == "win" ? Opponent(team) : team;
                foreach (var tc in FindObjectsByType<TownCenter>())
                    if (tc != null && tc.teamId == target && !tc.IsDestroyed) { tc.TakeDamage(999999); message = $"{TeamColors.PlayerLabel(target)} Town Center destroyed"; return true; }
                message = "no Town Center found";
                return false;
            }
            case "proof_start":
                if (ObeliskProofManager.Instance == null || !ObeliskProofManager.Instance.CheatStartEvent()) { message = "no Obelisk event possible now"; return false; }
                message = "Obelisk proof event started";
                return true;
            case "proof_score":
                if (ObeliskProofManager.Instance == null || !ObeliskProofManager.Instance.CheatScore(team)) { message = "no Obelisk on this map"; return false; }
                message = $"Proof scored for {TeamColors.PlayerLabel(team)}";
                return true;
        }
        if (cmd.StartsWith("sel.", StringComparison.Ordinal)) return RunUnitCheat(cmd.Substring(4), arg, team, out message);
        if (cmd.StartsWith("bsel.", StringComparison.Ordinal)) return RunBuildingCheat(cmd.Substring(5), arg, out message);
        message = $"unknown cheat '{cmd}'";
        return false;
    }

    private static bool RunUnitCheat(string op, string arg, string team, out string message)
    {
        int colon = arg.LastIndexOf(':');
        string id = colon >= 0 ? arg.Substring(0, colon) : arg;
        int.TryParse(colon >= 0 ? arg.Substring(colon + 1) : "0", out int n);
        Unit unit = null;
        foreach (var u in FogOfWarManager.RegisteredUnits) if (u != null && u.unitId == id) { unit = u; break; }
        if (unit == null || unit.IsDead) { message = "unit not found"; return false; }
        switch (op)
        {
            case "heal": unit.currentHealth = unit.maxHealth; message = "Healed"; return true;
            case "hp1": unit.currentHealth = 1; message = "Health set to 1"; return true;
            case "kill": unit.TakeDamage(999999); message = "Killed"; return true;
            case "set": unit.SetValue(n); message = $"Value = {unit.unitValue}"; return true;
            case "inc": unit.ModifyValue(1); message = $"Value = {unit.unitValue}"; return true;
            case "dec": unit.ModifyValue(-1); message = $"Value = {unit.unitValue}"; return true;
            case "reveal": unit.isValueRevealed = true; message = "Value revealed"; return true;
        }
        if (op.StartsWith("cast.", StringComparison.Ordinal))
        {
            string castOp = op.Substring(5);
            if (Array.IndexOf(CastOps, castOp) < 0) { message = $"unknown operation '{castOp}'"; return false; }
            var caster = OperationService.NearestAdept(team, unit.transform.position, castOp);
            bool ok = OperationService.TryCast(caster, castOp, unit, n, out string reason);
            message = ok ? $"{castOp}: value {unit.unitValue}" : $"{castOp}: {reason}";
            return ok;
        }
        message = $"unknown unit cheat '{op}'";
        return false;
    }

    private static bool RunBuildingCheat(string op, string id, out string message)
    {
        Building building = null;
        foreach (var b in FogOfWarManager.RegisteredBuildings) if (b != null && b.buildingId == id) { building = b; break; }
        if (building == null || building.IsDestroyed) { message = "building not found"; return false; }
        switch (op)
        {
            case "heal": building.currentHealth = building.maxHealth; message = "Building repaired"; return true;
            case "hp1": building.currentHealth = 1; message = "Building health set to 1"; return true;
            case "kill": building.TakeDamage(999999); message = "Building destroyed"; return true;
        }
        message = $"unknown building cheat '{op}'";
        return false;
    }

    private static void CheatResearch(GameData.TechDef tech, string team)
    {
        // An age implies every earlier age, so the researched list stays consistent with currentAge.
        if (tech.IsAge)
            foreach (var t in GameData.Technologies)
                if (t.IsAge && t.age > 1 && t.age < tech.age) PlayerEconomy.Instance.CompleteResearch(t, team);
        PlayerEconomy.Instance.CompleteResearch(tech, team);
    }

    private static void AddResources(string team, int f, int w, int g, int ess)
    {
        var eco = PlayerEconomy.Instance.GetEconomy(team);
        eco.food += f;
        eco.wood += w;
        eco.gold += g;
        eco.numberEssence = Mathf.Min(GameData.Constants.essenceStorageCap, eco.numberEssence + ess);
        PlayerEconomy.Instance.NotifyResourcesChanged();
    }

    private static bool SpawnBuilding(string team, BuildingType type)
    {
        var gm = GridManager.Instance;
        if (gm == null) return false;
        int w = gm.gridSizeX, h = gm.gridSizeY;
        float cell = gm.nodeRadius * 2f;
        Vector2Int near = CoordinateUtility.WorldToGrid(FindSpawnLocation(team), w, h, cell);
        Vector2Int? found = null;
        foreach (var t in BuildingPlacementManager.ValidTilesAround(type, team, near, 30)) { found = t; break; }
        if (found == null) return false;
        Vector3 pos = BuildingPlacementManager.SnapToFootprint(type, CoordinateUtility.GridToWorld(found.Value, w, h, cell));
        pos.y = MapVisualBuilder.GetTerrainHeightAtWorld(pos);
        Building b = Building.Create(type, team, pos);
        b.name = $"{team}_{type}_CheatSpawned";
        gm.StampBuildingObstacle(b);
        return true;
    }

    private static Vector3 FindSpawnLocation(string team)
    {
        foreach (var tc in FindObjectsByType<TownCenter>())
            if (tc != null && tc.teamId == team && !tc.IsDestroyed)
                return tc.transform.position + new Vector3(UnityEngine.Random.Range(-4f, 4f), 0, UnityEngine.Random.Range(-4f, 4f));
        Camera cam = Camera.main;
        if (cam != null && new Plane(Vector3.up, Vector3.zero).Raycast(cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0)), out float enter))
            return cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0)).GetPoint(enter);
        return Vector3.zero;
    }

    // ==========================================
    // Layout helpers and styles
    // ==========================================
    private void Section(string title)
    {
        GUILayout.Space(8);
        GUILayout.Label(title, sSection);
    }

    private void Row(int columns, params (string label, Action act)[] items) => Row(columns, 30f, items);

    private void Row(int columns, float height, params (string label, Action act)[] items)
    {
        float colW = (windowRect.width - 52f) / columns - 6f; // window padding + scrollbar, minus button margins
        for (int i = 0; i < items.Length; i += columns)
        {
            GUILayout.BeginHorizontal();
            for (int c = 0; c < columns; c++)
            {
                if (i + c < items.Length)
                {
                    if (GUILayout.Button(items[i + c].label, sButton, GUILayout.Height(height), GUILayout.Width(colW))) items[i + c].act();
                }
            }
            GUILayout.EndHorizontal();
        }
    }

    private static GUIStyle sWindow, sTab, sSection, sButton, sToggle, sInfo, sMuted, sStatus, sStatusBar;

    private static Texture2D Solid(Color c)
    {
        var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    private static void EnsureStyles()
    {
        if (sWindow != null && sWindow.normal.background != null) return;
        var gold = new Color(0.95f, 0.78f, 0.38f);
        var text = new Color(0.93f, 0.9f, 0.84f);
        var muted = new Color(0.68f, 0.64f, 0.58f);

        sWindow = new GUIStyle(GUI.skin.window) { fontSize = 16, fontStyle = FontStyle.Bold, padding = new RectOffset(14, 14, 34, 12), alignment = TextAnchor.UpperCenter };
        sWindow.normal.background = sWindow.onNormal.background = Solid(new Color(0.11f, 0.1f, 0.09f, 0.97f));
        sWindow.normal.textColor = sWindow.onNormal.textColor = gold;

        sTab = new GUIStyle(GUI.skin.button) { fontSize = 14, fontStyle = FontStyle.Bold };
        sTab.normal.background = Solid(new Color(0.2f, 0.18f, 0.15f));
        sTab.hover.background = Solid(new Color(0.28f, 0.25f, 0.2f));
        sTab.onNormal.background = sTab.onHover.background = sTab.active.background = sTab.onActive.background = Solid(new Color(0.55f, 0.42f, 0.18f));
        sTab.normal.textColor = sTab.hover.textColor = muted;
        sTab.onNormal.textColor = sTab.onHover.textColor = sTab.active.textColor = Color.white;

        sSection = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, margin = new RectOffset(2, 2, 4, 4) };
        sSection.normal.textColor = gold;

        sButton = new GUIStyle(GUI.skin.button) { fontSize = 13, wordWrap = true, richText = true, alignment = TextAnchor.MiddleCenter, margin = new RectOffset(3, 3, 3, 3) };
        sButton.normal.background = Solid(new Color(0.24f, 0.21f, 0.17f));
        sButton.hover.background = Solid(new Color(0.34f, 0.29f, 0.22f));
        sButton.active.background = Solid(new Color(0.55f, 0.42f, 0.18f));
        sButton.normal.textColor = sButton.hover.textColor = sButton.active.textColor = text;

        sToggle = new GUIStyle(GUI.skin.toggle) { fontSize = 13 };
        sToggle.normal.textColor = sToggle.onNormal.textColor = sToggle.hover.textColor = sToggle.onHover.textColor = text;

        sInfo = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, richText = true };
        sInfo.normal.textColor = text;
        sMuted = new GUIStyle(sInfo) { fontStyle = FontStyle.Italic };
        sMuted.normal.textColor = muted;
        sStatus = new GUIStyle(sInfo) { alignment = TextAnchor.MiddleLeft };
        sStatus.normal.textColor = gold;
        sStatusBar = new GUIStyle { padding = new RectOffset(8, 4, 4, 4), margin = new RectOffset(0, 0, 8, 0) };
        sStatusBar.normal.background = Solid(new Color(0.07f, 0.065f, 0.06f));
    }
}
