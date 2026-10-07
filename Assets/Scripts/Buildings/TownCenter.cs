using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Town Center — starting base, resource drop-off, trains Workers; shoots arrows at nearby enemies and shelters own
/// units (buildings.json arrow*/garrison*). Garrisoned units are hidden and untargetable; each adds an arrow per volley.
/// Combat and garrison logic is host-only; replicas get the garrison state through the unit snapshot.
/// </summary>
public class TownCenter : Building
{
    private const float EnterReach = 2f;
    private const float IncomingTimeoutSeconds = 20f;

    private float nextVolley;
    private readonly List<(Unit unit, float deadline)> incoming = new List<(Unit, float)>();

    protected override void Awake()
    {
        buildingType = BuildingType.TownCenter;
        base.Awake();
    }

    private GameData.BuildingDef Def => GameData.GetBuilding(BuildingType.TownCenter);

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
        if (IsDestroyed || IsUnderConstruction || !CombatSystem.IsAuthority) return;
        UpdateIncoming();
        UpdateVolley();
    }

    /// <summary>Host: sends an own, non-Siege unit to shelter here (it enters on arrival).</summary>
    public bool CommandGarrison(Unit unit)
    {
        if (unit == null || unit.IsDead || unit.teamId != teamId || IsDestroyed || IsUnderConstruction) return false;
        if (unit.unitType == UnitType.Siege || unit.IsGarrisoned) return false;
        if (GarrisonCount + incoming.Count >= Def.garrisonCapacity) return false;

        incoming.RemoveAll(i => i.unit == unit);
        incoming.Add((unit, Time.time + IncomingTimeoutSeconds));
        Vector3 doorstep = unit.GetPerimeterApproachPoint(transform.position, Building.FootprintBounds(BuildingType.TownCenter, Vector3.zero).extents);
        if (unit is WorkerUnit worker) worker.PlayerMoveCommand(doorstep); else unit.MoveTo(doorstep);
        return true;
    }

    /// <summary>Host: everyone inside steps out around the building. Returns how many left.</summary>
    public int Unload()
    {
        int n = 0;
        float ring = Building.FootprintBounds(BuildingType.TownCenter, Vector3.zero).extents.x + 1.2f;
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
        float reach = Building.FootprintBounds(BuildingType.TownCenter, Vector3.zero).extents.x + EnterReach;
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

    private void UpdateVolley()
    {
        nextVolley -= Time.deltaTime;
        if (nextVolley > 0f) return;
        var def = Def;
        nextVolley = def.arrowIntervalSeconds;

        var targets = new List<(float d, Unit u)>();
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned || u.teamId == teamId) continue;
            Vector3 off = u.transform.position - transform.position;
            off.y = 0f;
            if (off.magnitude <= def.arrowRange) targets.Add((off.magnitude, u));
        }
        if (targets.Count == 0) return;
        targets.Sort((a, b) => a.d.CompareTo(b.d));

        int arrows = 1 + GarrisonCount * def.arrowsPerGarrisoned;
        for (int i = 0; i < arrows; i++)
        {
            Unit t = targets[i % targets.Count].u;
            if (t == null || t.IsDead) continue;
            VfxPool.Fly("Arrow", transform.position + Vector3.up * 3f, t.transform.position + Vector3.up * 0.8f, 24f, 0.4f, "Arrow_Impact");
            t.lastAttackerTeam = teamId;
            t.TakeDamage(CombatSystem.ComputeArrowDamage(transform.position, def.arrowDamage, t));
        }
    }
}
