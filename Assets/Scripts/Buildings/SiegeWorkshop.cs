/// <summary>Siege Workshop — Age II, trains Siege (buildings.json).</summary>
public class SiegeWorkshop : Building
{
    protected override void Awake()
    {
        buildingType = BuildingType.SiegeWorkshop;
        base.Awake();
    }
}
