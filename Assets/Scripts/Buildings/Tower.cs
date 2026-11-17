using UnityEngine;

/// <summary>Watchtower — fires arrows at the nearest enemy in range (buildings.json arrow*) and shelters a few own units,
/// each adding an arrow per volley (see GarrisonBuilding). Host-only combat.</summary>
public class Tower : GarrisonBuilding
{
    private float nextVolley;

    protected override void Awake()
    {
        buildingType = BuildingType.Tower;
        base.Awake();
    }

    protected override void Update()
    {
        base.Update();
        if (!HostActive) return;
        nextVolley -= Time.deltaTime;
        if (nextVolley > 0f) return;
        nextVolley = Def.arrowIntervalSeconds;
        FireArrows(Def, VolleyArrows, 5f);
    }
}
