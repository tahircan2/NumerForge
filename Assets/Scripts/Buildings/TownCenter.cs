/// <summary>Town Center — starting base and resource drop-off; trains Workers (buildings.json).</summary>
public class TownCenter : Building
{
    protected override void Awake()
    {
        buildingType = BuildingType.TownCenter;
        base.Awake();
    }
}
