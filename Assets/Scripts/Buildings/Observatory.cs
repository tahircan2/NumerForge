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
        if (IsDestroyed || IsUnderConstruction || !CombatSystem.IsAuthority || GameVictoryManager.Instance?.IsGameEnded == true) return;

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
        var wm = WeatherManager.Instance;
        return UiText.Format("weather.forecast",UiText.Translate(wm.nextWeather.ToString()),wm.timerRemaining,UiText.Translate(wm.afterNextWeather.ToString()),UiText.Translate(wm.currentWeather.ToString()));
    }
}
