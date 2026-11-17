using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A building that shelters own units (buildings.json garrisonCapacity / arrowsPerGarrisoned): Town Center and Tower.
/// Garrisoned units are hidden and untargetable; each adds arrows per volley. Host-only; replicas get the garrison state
/// through the unit snapshot.
/// </summary>
public abstract class GarrisonBuilding : Building
{
    private const float EnterReach = 2f;
    private const float IncomingTimeoutSeconds = 20f;

    private readonly List<(Unit unit, float deadline)> incoming = new List<(Unit, float)>();

    protected GameData.BuildingDef Def => GameData.GetBuilding(buildingType);
    protected int VolleyArrows => 1 + GarrisonCount * Def.arrowsPerGarrisoned;
    protected bool HostActive => !IsDestroyed && !IsUnderConstruction && CombatSystem.IsAuthority && GameVictoryManager.Instance?.IsGameEnded != true;

    public int GarrisonCount
    {
        get
        {
            int n = 0;
            foreach (var u in FogOfWarManager.RegisteredUnits) if (u != null && u.garrisonedIn == buildingId) n++;
            return n;
        }
    }

    protected override void Update()
    {
        base.Update();
        if (HostActive) UpdateIncoming();
    }

    /// <summary>Host: sends an own, non-Siege unit to shelter here (it enters on arrival).</summary>
    public bool CommandGarrison(Unit unit)
    {
        if (unit == null || unit.IsDead || unit.teamId != teamId || IsDestroyed || IsUnderConstruction) return false;
        if (unit.unitType == UnitType.Siege || unit.IsGarrisoned) return false;
        if (GarrisonCount + incoming.Count >= Def.garrisonCapacity) return false;

        incoming.RemoveAll(i => i.unit == unit);
        incoming.Add((unit, Time.time + IncomingTimeoutSeconds));
        Vector3 doorstep = unit.GetPerimeterApproachPoint(transform.position, Building.FootprintBounds(buildingType, Vector3.zero).extents);
        if (unit is WorkerUnit worker) worker.PlayerMoveCommand(doorstep); else unit.MoveTo(doorstep);
        return true;
    }

    /// <summary>Host: everyone inside steps out around the building. Returns how many left.</summary>
    public int Unload()
    {
        int n = 0;
        float ring = Building.FootprintBounds(buildingType, Vector3.zero).extents.x + 1.2f;
        foreach (var u in new List<Unit>(FogOfWarManager.RegisteredUnits))
        {
            if (u == null || u.garrisonedIn != buildingId) continue;
            float angle = n++ * Mathf.PI * 2f / Mathf.Max(1, Def.garrisonCapacity);
            Vector3 pos = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ring;
            u.SetGarrisoned(null, pos);
        }
        return n;
    }

    protected override void DestroyBuilding()
    {
        if (CombatSystem.IsAuthority) Unload();
        base.DestroyBuilding();
    }

    private void UpdateIncoming()
    {
        float reach = Building.FootprintBounds(buildingType, Vector3.zero).extents.x + EnterReach;
        for (int i = incoming.Count - 1; i >= 0; i--)
        {
            var (unit, deadline) = incoming[i];
            if (unit == null || unit.IsDead || Time.time > deadline) { incoming.RemoveAt(i); continue; }
            Vector3 d = unit.transform.position - transform.position;
            d.y = 0f;
            if (GridManager.Instance != null ? !GridManager.Instance.IsWithinObstacleReach(this, unit.transform.position) : d.magnitude > reach) continue;
            incoming.RemoveAt(i);
            if (GarrisonCount < Def.garrisonCapacity) unit.SetGarrisoned(buildingId, transform.position);
        }
    }
}
