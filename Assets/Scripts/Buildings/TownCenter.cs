using UnityEngine;

/// <summary>
/// Town Center — starting base, resource drop-off, trains Workers; shoots arrows at nearby enemies and shelters own
/// units (buildings.json arrow*/garrison*, see GarrisonBuilding). Combat is host-only.
/// </summary>
public class TownCenter : GarrisonBuilding
{
    private float nextVolley;

    protected override void Awake()
    {
        buildingType = BuildingType.TownCenter;
        base.Awake();
    }

    protected override void Update()
    {
        base.Update();
        if (!HostActive) return;
        nextVolley -= Time.deltaTime;
        if (nextVolley > 0f) return;
        nextVolley = Def.arrowIntervalSeconds;
        FireArrows(Def, VolleyArrows, 3f);
    }
}
