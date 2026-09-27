/// <summary>Academy — researches ages and technologies (technologies.json, via PlayerEconomy.Research).</summary>
public class Academy : Building
{
    protected override void Awake()
    {
        buildingType = BuildingType.Academy;
        base.Awake();
    }
}
