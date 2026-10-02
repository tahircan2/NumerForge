/// <summary>GatheringCamp — extra worker drop-off point (WorkerUnit.FindNearestDropOff); trains nothing.</summary>
public class GatheringCamp : Building
{
    protected override void Awake()
    {
        buildingType = BuildingType.GatheringCamp;
        base.Awake();
    }
}
