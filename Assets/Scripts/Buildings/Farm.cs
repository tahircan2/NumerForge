/// <summary>Farm — a finished farm is a renewable food node owned by its team (buildings.json renewableFood / maxGatherers / gatherYield).</summary>
public class Farm : Building
{
    public ResourceNode Field { get; private set; }

    protected override void Awake()
    {
        buildingType = BuildingType.Farm;
        base.Awake();
        var def = GameData.GetBuilding(BuildingType.Farm);
        gameObject.name = $"{teamId}_Farm_{buildingId}";   // gather orders find nodes by name, so every field needs its own
        Field = gameObject.AddComponent<ResourceNode>();
        Field.resourceType = ResourceType.Food;
        Field.renewable = def.renewableFood;
        Field.ownerTeam = teamId;
        Field.maxGatherers = def.maxGatherers;
        Field.gatherYield = def.gatherYield;
    }
}
