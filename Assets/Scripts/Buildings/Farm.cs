/// <summary>Farm — a finished farm is a food field owned by its team; empty, it is re-sown for wood (buildings.json foodCapacity / reseed* / maxGatherers / gatherYield).</summary>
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
        Field.maxAmount = Field.amountRemaining = def.foodCapacity;
        Field.reseedWood = def.reseedWood;
        Field.reseedSeconds = def.reseedSeconds;
    }
}
