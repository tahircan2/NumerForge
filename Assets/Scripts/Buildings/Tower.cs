using UnityEngine;

/// <summary>Watchtower — fires arrows at the nearest enemy in range (buildings.json arrow*). Host-only combat; no garrison.</summary>
public class Tower : Building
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
        if (IsDestroyed || IsUnderConstruction || !CombatSystem.IsAuthority || GameVictoryManager.Instance?.IsGameEnded == true) return;
        nextVolley -= Time.deltaTime;
        if (nextVolley > 0f) return;
        var def = GameData.GetBuilding(BuildingType.Tower);
        nextVolley = def.arrowIntervalSeconds;
        FireArrows(def, 1, 5f);
    }
}
