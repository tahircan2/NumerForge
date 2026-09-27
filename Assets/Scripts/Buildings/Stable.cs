/// <summary>Stable — Age II, trains Cavalry (buildings.json).</summary>
public class Stable : Building
{
    protected override void Awake()
    {
        buildingType = BuildingType.Stable;
        base.Awake();
    }
}
