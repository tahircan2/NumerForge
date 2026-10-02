using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Proactive warnings for the local player: derived each second from the player's own state, fog-visible enemies and the
/// public Obelisk/weather state, so it never reads anything the player (or the AI) could not see. New alerts are toasted on the
/// HUD and kept in a short buffer that the bridge serves at /events, where the agent's get_recent_events tool reads them.
/// Runs on every peer for its own team; no host involvement.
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

    private readonly List<AlertDto> alerts = new List<AlertDto>();
    private readonly Dictionary<string, int> lastHp = new Dictionary<string, int>();
    private readonly Dictionary<string, float> lastRaised = new Dictionary<string, float>();
    private float nextCheck;
    private int lastObeliskTarget;
    private int lastWeatherWarnCycleKey = -1;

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
        string team = LocalTeam;
        CheckUnderAttack(team);
        CheckEnemyNearBase(team);
        CheckPopulation(team);
        CheckObelisk(team);
        CheckWeather(team);
    }

    private void CheckUnderAttack(string team)
    {
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.teamId != team) continue;
            if (Dropped(u.unitId, u.currentHealth)) Raise("UNDER_ATTACK", u.transform.position, 15f, $"Your {u.unitType} is under attack");
        }
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || b.teamId != team) continue;
            if (Dropped(b.buildingId, b.currentHealth)) Raise("BUILDING_DAMAGED", b.transform.position, 15f, $"Your {b.buildingType} is being attacked");
        }
    }

    private bool Dropped(string id, int hp)
    {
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
        if (count > 0) Raise("ENEMY_NEAR_BASE", first.transform.position, 30f, $"{count} enemy unit(s) near your base ({first.unitType} spotted)");
    }

    private void CheckPopulation(string team)
    {
        var eco = PlayerEconomy.Instance?.GetEconomy(team);
        if (eco == null || eco.maxPopulation >= GameData.Constants.populationCeiling) return;
        if (eco.currentPopulation >= eco.maxPopulation - 2)
            Raise("POPULATION_CAP_NEAR", null, 60f, $"Population {eco.currentPopulation}/{eco.maxPopulation}: build a House or advance an Age");
    }

    private void CheckObelisk(string team)
    {
        var proof = ObeliskProofManager.Instance;
        if (proof == null || !proof.Active) { lastObeliskTarget = 0; return; }
        if (proof.Target == lastObeliskTarget) return;
        lastObeliskTarget = proof.Target;
        Raise("OBELISK_TARGET", null, 0f, $"The Obelisk asks for {proof.Target}; your units there total {ObeliskProofManager.ValueSum(team)}");
    }

    private void CheckWeather(string team)
    {
        var w = WeatherManager.Instance;
        if (w == null || !w.NextWeatherKnown || !PlayerEconomy.TeamHasBuilding(team, BuildingType.Observatory)) return;
        if (w.timerRemaining > WeatherWarnSeconds || w.nextWeather == w.currentWeather) return;
        int key = Mathf.RoundToInt(Time.time / 30f); // one warning per ~cycle phase
        if (key == lastWeatherWarnCycleKey) return;
        lastWeatherWarnCycleKey = key;
        Raise("WEATHER_SHIFT", null, 0f, $"Weather turns to {w.nextWeather} in {Mathf.CeilToInt(w.timerRemaining)}s");
    }

    private void Raise(string type, Vector3? at, float cooldown, string message)
    {
        if (cooldown > 0f && lastRaised.TryGetValue(type, out float t) && Time.time - t < cooldown) return;
        lastRaised[type] = Time.time;
        alerts.Add(new AlertDto { event_type = type, zone = at.HasValue ? VisibilityService.GetZoneName(at.Value) : "", message = message, time = Time.time });
        if (alerts.Count > MaxAlerts) alerts.RemoveAt(0);
        HudOverlay.Toast("⚠ " + message);
        Debug.Log($"[Alert] {type}: {message}");
    }

    /// <summary>JSON {"events":[...]} for the bridge; main-thread only.</summary>
    public string ToJson()
    {
        var list = new AlertListDto();
        foreach (var a in alerts)
            list.events.Add(new AlertDto { event_type = a.event_type, zone = a.zone, message = a.message, seconds_ago = Mathf.RoundToInt(Time.time - a.time) });
        return JsonUtility.ToJson(list);
    }
}
