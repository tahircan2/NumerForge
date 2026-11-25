using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Proactive warnings for the local player: derived each second from the player's own state, fog-visible enemies and the
/// public Obelisk/weather state, so it never reads anything the player (or the AI) could not see. New alerts are toasted on the
/// HUD and kept in a short buffer that the bridge serves at /events, where the agent's get_recent_events tool reads them.
/// Every peer toasts its own team's alerts; the host also tracks the remote team, whose AI runs on the host (A4).
/// </summary>
public class ProactiveAlertService : MonoBehaviour
{
    public static ProactiveAlertService Instance { get; private set; }

    [Serializable]
    public class AlertDto
    {
        public string event_type;
        public string zone;
        public int seconds_ago;
        public string message;
        public string visibility = "PLAYER_VISIBLE";
        [NonSerialized] public float time;
    }

    [Serializable]
    private class AlertListDto { public List<AlertDto> events = new List<AlertDto>(); }

    private const float CheckSeconds = 1f;
    private const int MaxAlerts = 20;
    private const float NearBaseRange = 18f;
    private const float WeatherWarnSeconds = 10f;

    private class TeamAlerts
    {
        public readonly List<AlertDto> alerts = new List<AlertDto>();
        public readonly Dictionary<string, int> lastHp = new Dictionary<string, int>();
        public readonly Dictionary<string, float> lastRaised = new Dictionary<string, float>();
        public int lastObeliskTarget;
        public int lastWeatherWarnCycleKey = -1;
        public int lastKills, lastLost, battleKills, battleLost, knownArmy, lastGathered;
        public float lastDeath = -1f, threatAt = float.NegativeInfinity;
        public readonly Queue<(float time, int gathered)> income = new Queue<(float, int)>();
        public readonly AdvisorSignals signals = new AdvisorSignals();
    }

    /// <summary>Host-derived adviser signals of one team (bridge snapshot `advisor`); thresholds in game_constants.json advisor.</summary>
    [Serializable]
    public class AdvisorSignals
    {
        public string phase;
        public int own_army;            // own soldier population (not Workers or Scouts)
        public int known_enemy_army;    // enemy soldier population seen now or remembered from the team's fog
        public float army_ratio = -1f;  // own / known enemy; -1 = no enemy soldiers known
        public int income_per_min;      // resources gathered per minute, all types
        public List<string> resource_surplus = new List<string>();
    }

    public AdvisorSignals SignalsFor(string team) => For(team).signals;

    /// <summary>T4.2: the last `count` event types of `team` with their age, for the solo bot's strategy situation.</summary>
    public string[] RecentEvents(string team, int count)
    {
        var alerts = For(team).alerts;
        var list = new List<string>();
        for (int i = Mathf.Max(0, alerts.Count - count); i < alerts.Count; i++)
            list.Add($"{alerts[i].event_type} {Mathf.RoundToInt(Time.time - alerts[i].time)}s ago");
        return list.ToArray();
    }

    public static string Phase(bool underAttack, bool enemyArmyDestroyed, int knownEnemyArmy, float armyRatio, int workers, GameData.AdvisorConstants c)
    {
        if (underAttack) return "UNDER_ATTACK";
        if (knownEnemyArmy == 0 && enemyArmyDestroyed) return "ENEMY_ARMY_DESTROYED";
        if (knownEnemyArmy > 0 && armyRatio >= c.armyAdvantageRatio) return "ARMY_ADVANTAGE";
        return workers < c.earlyEconomyWorkers ? "EARLY_ECONOMY" : "EXPAND";
    }

    // Outcome events feed the AI only; they have no HUD strings.
    private static readonly HashSet<string> Silent = new HashSet<string> { "OBELISK_TARGET", "ENEMY_ARMY_DESTROYED", "BATTLE_WON", "BATTLE_LOST", "BUILDING_LOST" };

    private static readonly string[] BothTeams = { "Player1", "Player2" };
    private readonly Dictionary<string, TeamAlerts> teams = new Dictionary<string, TeamAlerts>();
    private float nextCheck;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private static string LocalTeam => SelectionManager.Instance != null && !string.IsNullOrEmpty(SelectionManager.Instance.playerTeam)
        ? SelectionManager.Instance.playerTeam : "Player1";

    private void Update()
    {
        var net = RTSNetworkManager.Instance;
        if (Time.time < nextCheck || (net != null && net.lobbyState != NetworkLobbyState.InGame)) return;
        if (GameVictoryManager.Instance != null && GameVictoryManager.Instance.IsGameEnded) return;
        nextCheck = Time.time + CheckSeconds;
        if (!CombatSystem.IsAuthority) { Check(LocalTeam); return; }
        foreach (string team in BothTeams) Check(team);
    }

    private void Check(string team)
    {
        CheckUnderAttack(team);
        CheckEnemyNearBase(team);
        CheckPopulation(team);
        CheckObelisk(team);
        CheckWeather(team);
        CheckOutcomes(team);
        UpdateSignals(team);
    }

    // Own units and economy, plus the known enemy army from CheckOutcomes: nothing the team has not seen.
    private void UpdateSignals(string team)
    {
        var t = For(team);
        var s = t.signals;
        var c = GameData.Constants.advisor;
        int own = 0, workers = 0;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.teamId != team) continue;
            if (u.unitType == UnitType.Worker) workers++;
            else if (IsArmy(u.unitType)) own += GameData.GetUnit(u.unitType).populationCost;
        }
        s.own_army = own;
        s.known_enemy_army = t.knownArmy;
        s.army_ratio = t.knownArmy > 0 ? (float)Math.Round(own / (double)t.knownArmy, 2) : -1f;
        bool destroyed = t.lastRaised.TryGetValue("ENEMY_ARMY_DESTROYED", out float at) && Time.time - at <= c.enemyArmyDestroyedSeconds;
        s.phase = Phase(Time.time - t.threatAt <= c.underAttackSeconds, destroyed, t.knownArmy, s.army_ratio, workers, c);

        int gathered = MatchStats.Current.gathered[team == "Player2" ? 1 : 0];
        if (gathered < t.lastGathered) t.income.Clear(); // new match
        t.lastGathered = gathered;
        t.income.Enqueue((Time.time, gathered));
        while (Time.time - t.income.Peek().time > c.incomeWindowSeconds) t.income.Dequeue();
        var first = t.income.Peek();
        float span = Time.time - first.time;
        s.income_per_min = span > 0f ? Mathf.RoundToInt((gathered - first.gathered) * 60f / span) : 0;

        s.resource_surplus.Clear();
        var eco = PlayerEconomy.Instance?.GetEconomy(team);
        if (eco == null) return;
        if (eco.food >= c.surplusStock) s.resource_surplus.Add("food");
        if (eco.wood >= c.surplusStock) s.resource_surplus.Add("wood");
        if (eco.gold >= c.surplusStock) s.resource_surplus.Add("gold");
    }

    /// <summary>Population of enemy soldiers (not Workers or Scouts) the team sees or remembers: its own fog memory only.</summary>
    public static int KnownEnemyArmy(string team)
    {
        var fog = FogOfWarManager.Instance;
        if (fog == null) return 0;
        int pop = 0;
        foreach (var s in fog.LastSeenUnits(team).Values)
            if (IsArmy(s.type)) pop += GameData.GetUnit(s.type).populationCost;
        return pop;
    }

    public static bool IsArmy(UnitType type) => type != UnitType.Worker && type != UnitType.Scout;

    // Reads only the team's own kill/loss counters and its fog memory, so a fight the player never saw cannot show up.
    // MatchStats records on the authority only: clients raise none, and their AI runs on the host anyway.
    private void CheckOutcomes(string team)
    {
        var t = For(team);
        int i = team == "Player2" ? 1 : 0;
        int kills = MatchStats.Current.kills[i], lost = MatchStats.Current.lost[i];
        if (kills < t.lastKills || lost < t.lastLost) { t.battleKills = t.battleLost = t.knownArmy = 0; t.lastDeath = -1f; } // new match
        else if (kills > t.lastKills || lost > t.lastLost)
        {
            t.battleKills += kills - t.lastKills;
            t.battleLost += lost - t.lastLost;
            t.lastDeath = Time.time;
        }
        t.lastKills = kills;
        t.lastLost = lost;

        // Fog memory forgets an enemy only after its timeout or once the team sees where it died; the recent kill rules out the timeout.
        int known = KnownEnemyArmy(team);
        if (known == 0 && t.knownArmy > 0 && t.battleKills > 0)
            Raise(team, "ENEMY_ARMY_DESTROYED", null, 0f, $"No enemy soldiers are known any more: the enemy army you saw is destroyed ({t.battleKills} enemy units killed in this fight)");
        t.knownArmy = known;

        var c = GameData.Constants.advisor;
        if (t.lastDeath < 0f || Time.time - t.lastDeath < c.battleQuietSeconds) return;
        if (t.battleKills + t.battleLost >= c.battleMinDeaths && t.battleKills != t.battleLost)
        {
            bool won = t.battleKills > t.battleLost;
            Raise(team, won ? "BATTLE_WON" : "BATTLE_LOST", null, 0f, $"Battle {(won ? "won" : "lost")}: the enemy lost {t.battleKills} units, you lost {t.battleLost}");
        }
        t.battleKills = t.battleLost = 0;
        t.lastDeath = -1f;
    }

    /// <summary>Building.DestroyBuilding: the owner's own loss, never fogged.</summary>
    public void BuildingLost(Building b)
    {
        if (b.teamId != "Player1" && b.teamId != "Player2") return;
        For(b.teamId).threatAt = Time.time;
        Raise(b.teamId, "BUILDING_LOST", b.transform.position, 0f, $"Your {b.buildingType} was destroyed");
    }

    private TeamAlerts For(string team)
    {
        if (!teams.TryGetValue(team, out var t)) teams[team] = t = new TeamAlerts();
        return t;
    }

    private void CheckUnderAttack(string team)
    {
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.teamId != team) continue;
            if (Dropped(team, u.unitId, u.currentHealth)) Raise(team, "UNDER_ATTACK", u.transform.position, 15f, $"Your {u.unitType} is under attack", UiText.Translate(u.unitType.ToString()));
        }
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || b.teamId != team) continue;
            if (!Dropped(team, b.buildingId, b.currentHealth)) continue;
            For(team).threatAt = Time.time;
            Raise(team, "BUILDING_DAMAGED", b.transform.position, 15f, $"Your {b.buildingType} is being attacked", UiText.Translate(b.buildingType.ToString()));
        }
    }

    private bool Dropped(string team, string id, int hp)
    {
        var lastHp = For(team).lastHp;
        bool dropped = lastHp.TryGetValue(id, out int prev) && hp < prev;
        lastHp[id] = hp;
        return dropped;
    }

    private void CheckEnemyNearBase(string team)
    {
        TownCenter tc = null;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is TownCenter t && t.teamId == team && !t.IsDestroyed) { tc = t; break; }
        if (tc == null) return;

        int count = 0;
        Unit first = null;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned || u.teamId == team || !VisibilityService.IsEnemyVisible(team, u.transform.position)) continue;
            Vector3 d = u.transform.position - tc.transform.position;
            d.y = 0f;
            if (d.magnitude > NearBaseRange) continue;
            count++;
            first ??= u;
        }
        if (count == 0) return;
        For(team).threatAt = Time.time;
        Raise(team, "ENEMY_NEAR_BASE", first.transform.position, 30f, $"{count} enemy unit(s) near your base ({first.unitType} spotted)", count, UiText.Translate(first.unitType.ToString()));
    }

    private void CheckPopulation(string team)
    {
        var eco = PlayerEconomy.Instance?.GetEconomy(team);
        if (eco == null || eco.maxPopulation >= GameData.Constants.populationCeiling) return;
        if (eco.currentPopulation >= eco.maxPopulation - 2)
            Raise(team, "POPULATION_CAP_NEAR", null, 60f, $"Population {eco.currentPopulation}/{eco.maxPopulation}: build a House or advance an Age", eco.currentPopulation, eco.maxPopulation);
    }

    private void CheckObelisk(string team)
    {
        var proof = ObeliskProofManager.Instance;
        var t = For(team);
        if (proof == null || !proof.Active) { t.lastObeliskTarget = 0; return; }
        if (proof.Target == t.lastObeliskTarget) return;
        t.lastObeliskTarget = proof.Target;
        Raise(team, "OBELISK_TARGET", null, 0f, $"The Obelisk asks for {proof.Target}; your units there total {ObeliskProofManager.ValueSum(team)}", proof.Target, ObeliskProofManager.ValueSum(team));
    }

    private void CheckWeather(string team)
    {
        var w = WeatherManager.Instance;
        if (w == null || !w.NextWeatherKnown || !PlayerEconomy.TeamHasBuilding(team, BuildingType.Observatory)) return;
        if (w.timerRemaining > WeatherWarnSeconds || w.nextWeather == w.currentWeather) return;
        int key = Mathf.RoundToInt(Time.time / 30f); // one warning per ~cycle phase
        var t = For(team);
        if (key == t.lastWeatherWarnCycleKey) return;
        t.lastWeatherWarnCycleKey = key;
        Raise(team, "WEATHER_SHIFT", null, 0f, $"Weather turns to {w.nextWeather} in {Mathf.CeilToInt(w.timerRemaining)}s", UiText.Translate(w.nextWeather.ToString()), Mathf.CeilToInt(w.timerRemaining));
    }

    private void Raise(string team, string type, Vector3? at, float cooldown, string message, params object[] displayValues)
    {
        var state = For(team);
        if (cooldown > 0f && state.lastRaised.TryGetValue(type, out float t) && Time.time - t < cooldown) return;
        state.lastRaised[type] = Time.time;
        state.alerts.Add(new AlertDto { event_type = type, zone = at.HasValue ? VisibilityService.GetZoneName(at.Value) : "", message = message, time = Time.time });
        if (state.alerts.Count > MaxAlerts) state.alerts.RemoveAt(0);
        // The remote team's alerts only feed its AI on the host; they never show on the host's screen.
        if (team != LocalTeam) return;
        // The Obelisk already announces its public task on both peers; keep one player-facing card.
        if (!Silent.Contains(type)) HudOverlay.Toast(UiText.Format("alert." + type, displayValues), NotificationGroup.General, at);
        Debug.Log($"[Alert] {type}: {message}");
    }

    /// <summary>JSON {"events":[...]} of `team` for the bridge; main-thread only.</summary>
    public string ToJson(string team)
    {
        var list = new AlertListDto();
        foreach (var a in For(team).alerts)
            list.events.Add(new AlertDto { event_type = a.event_type, zone = a.zone, message = a.message, seconds_ago = Mathf.RoundToInt(Time.time - a.time) });
        return JsonUtility.ToJson(list);
    }
}
