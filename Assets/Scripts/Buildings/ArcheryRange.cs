/// <summary>Archery Range — trains Archers (buildings.json).</summary>
public class ArcheryRange : Building
{
    protected override void Awake()
    {
        buildingType = BuildingType.ArcheryRange;
        base.Awake();
    }
}
