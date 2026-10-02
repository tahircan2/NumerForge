using UnityEngine;

/// <summary>
/// Observatory — passive Number Essence production (game_constants.json, boosted by Essence Focus),
/// weather forecast telemetry, trains Numeric Adepts (buildings.json).
/// </summary>
public class Observatory : Building
{
    private float nextEssenceTick;

    protected override void Awake()
    {
        buildingType = BuildingType.Observatory;
        nextEssenceTick = GameData.Constants.observatoryEssenceIntervalSeconds;
        base.Awake();
    }

    protected override void Update()
    {
        base.Update();
        if (IsDestroyed || IsUnderConstruction || !CombatSystem.IsAuthority) return;

        nextEssenceTick -= Time.deltaTime;
        if (nextEssenceTick <= 0f)
        {
            var c = GameData.Constants;
            nextEssenceTick = c.observatoryEssenceIntervalSeconds;
            int amount = Mathf.RoundToInt(c.observatoryEssenceAmount * PlayerEconomy.Instance.GetEconomyMultiplier(teamId, "essenceRate"));
            PlayerEconomy.Instance.AddResource(ResourceType.NumberEssence, amount, teamId);
        }
    }

    public string GetWeatherForecastText()
    {
        if (WeatherManager.Instance == null) return "Weather telemetry offline";
        if (!WeatherManager.Instance.NextWeatherKnown) return "Forecast unavailable";
        return $"Forecast: {WeatherManager.Instance.nextWeather} approaching in {WeatherManager.Instance.timerRemaining:F0}s (Current: {WeatherManager.Instance.currentWeather})";
    }
}
