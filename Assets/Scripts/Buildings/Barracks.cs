/// <summary>Barracks — trains Spearmen (buildings.json).</summary>
public class Barracks : Building
{
    protected override void Awake()
    {
        buildingType = BuildingType.Barracks;
        base.Awake();
    }
}
