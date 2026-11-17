using System;
using UnityEngine;

public class NetworkedActionRequest : MonoBehaviour
{
    private static NetworkedActionRequest instance;
    public static NetworkedActionRequest Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<NetworkedActionRequest>();
            }
            return instance;
        }
        private set => instance = value;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // ── Client Request Senders ───────────────────────────────────────────

    public bool RequestMoveAuthoritative(string requestingPlayerId, string unitNetworkId, Vector3 targetPos, bool attackMove = false, float? formationSpeed = null)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = attackMove ? "ATTACK_MOVE" : "MOVE",
                player_id = requestingPlayerId,
                unit_id = unitNetworkId,
                formation_speed = formationSpeed ?? 0f,
                target_x = targetPos.x,
                target_y = targetPos.y,
                target_z = targetPos.z
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostMoveValidation(requestingPlayerId, unitNetworkId, targetPos, attackMove, formationSpeed);
    }

    /// <summary>NAV-01: the client sends only intent (ids, anchor, formation, facing); the host plans slots and speed.</summary>
    public bool RequestGroupMoveAuthoritative(string requestingPlayerId, System.Collections.Generic.List<Unit> units, Vector3 anchor,
        FormationType formation, bool attackMove, Vector3 facing = default, int frontFiles = 0)
    {
        var ids = new System.Collections.Generic.List<string>(units.Count);
        foreach (var u in units)
            if (u != null && !u.IsDead && !string.IsNullOrEmpty(u.unitId)) ids.Add(u.unitId);
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendActionRequest(new ActionRequestPayload
            {
                action_type = attackMove ? "ATTACK_MOVE_GROUP" : "MOVE_GROUP",
                player_id = requestingPlayerId,
                unit_ids = ids.ToArray(),
                op_param = (int)formation,
                target_x = anchor.x, target_y = anchor.y, target_z = anchor.z,
                facing_x = facing.x, facing_z = facing.z,
                front_files = frontFiles
            });
            return true;
        }
        return ExecuteHostGroupMoveValidation(requestingPlayerId, ids, anchor, formation, attackMove, facing, frontFiles);
    }

    public bool RequestStopAuthoritative(string requestingPlayerId, string unitNetworkId, bool? holdGround = null)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendActionRequest(new ActionRequestPayload
            {
                action_type = holdGround.HasValue ? "HOLD_GROUND" : "STOP",
                player_id = requestingPlayerId,
                unit_id = unitNetworkId,
                op_param = holdGround == true ? 1 : 0
            });
            return true;
        }

        return ExecuteHostStopValidation(requestingPlayerId, unitNetworkId, holdGround);
    }

    public void RequestSurrender(string requestingPlayerId)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendActionRequest(new ActionRequestPayload { action_type = "SURRENDER", player_id = requestingPlayerId });
            return;
        }
        GameVictoryManager.Instance?.Surrender(requestingPlayerId);
    }

    public bool RequestAttackUnitAuthoritative(string requestingPlayerId, string unitNetworkId, string targetUnitNetworkId)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "ATTACK_UNIT",
                player_id = requestingPlayerId,
                unit_id = unitNetworkId,
                target_id = targetUnitNetworkId
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostAttackUnitValidation(requestingPlayerId, unitNetworkId, targetUnitNetworkId);
    }

    public bool RequestAttackBuildingAuthoritative(string requestingPlayerId, string unitNetworkId, string targetBuildingName)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "ATTACK_BUILDING",
                player_id = requestingPlayerId,
                unit_id = unitNetworkId,
                target_id = targetBuildingName
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostAttackBuildingValidation(requestingPlayerId, unitNetworkId, targetBuildingName);
    }

    public bool RequestGatherAuthoritative(string requestingPlayerId, string unitNetworkId, string resourceNodeName)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "GATHER",
                player_id = requestingPlayerId,
                unit_id = unitNetworkId,
                target_id = resourceNodeName
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostGatherValidation(requestingPlayerId, unitNetworkId, resourceNodeName);
    }

    public bool RequestDropOffAuthoritative(string requestingPlayerId, string workerUnitId)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "DROP_OFF",
                player_id = requestingPlayerId,
                unit_id = workerUnitId
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostDropOffValidation(requestingPlayerId, workerUnitId);
    }

    public bool RequestHarvestObeliskAuthoritative(string requestingPlayerId, string workerUnitId, string obeliskName)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "HARVEST_OBELISK",
                player_id = requestingPlayerId,
                unit_id = workerUnitId,
                target_id = obeliskName
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostHarvestObeliskValidation(requestingPlayerId, workerUnitId, obeliskName);
    }

    /// <summary>unitType null = the building's first "produces" entry (pre-Scout behaviour).</summary>
    public bool RequestTrainUnitAuthoritative(string requestingPlayerId, BuildingType buildingType, string buildingId = null, UnitType? unitType = null)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "TRAIN",
                player_id = requestingPlayerId,
                unit_id = buildingId,
                target_id = unitType?.ToString(),
                building_type = buildingType.ToString()
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostTrainValidation(requestingPlayerId, buildingType, buildingId, unitType);
    }

    public bool RequestBuildAuthoritative(string requestingPlayerId, string workerUnitId, BuildingType buildingType, Vector3 buildPos)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "BUILD",
                player_id = requestingPlayerId,
                unit_id = workerUnitId,
                building_type = buildingType.ToString(),
                target_x = buildPos.x,
                target_y = buildPos.y,
                target_z = buildPos.z
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostBuildValidation(requestingPlayerId, workerUnitId, buildingType, buildPos);
    }

    public bool RequestResearchAuthoritative(string requestingPlayerId, string techName)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "RESEARCH",
                player_id = requestingPlayerId,
                target_id = techName
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostResearchValidation(requestingPlayerId, techName);
    }

    public bool RequestOperationAuthoritative(string requestingPlayerId, string operation, string targetUnitId, int opParam = 0, string casterId = null)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "CAST_OPERATION",
                player_id = requestingPlayerId,
                unit_id = targetUnitId,
                target_id = operation,
                op_param = opParam,
                caster_id = casterId
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostOperationValidation(requestingPlayerId, operation, targetUnitId, opParam, casterId, allowApproach: true);
    }

    public bool RequestGarrisonAuthoritative(string requestingPlayerId, string unitId, string buildingId)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendActionRequest(new ActionRequestPayload { action_type = "GARRISON", player_id = requestingPlayerId, unit_id = unitId, target_id = buildingId });
            return true;
        }
        return ExecuteHostGarrisonValidation(requestingPlayerId, unitId, buildingId);
    }

    public bool RequestUnloadAuthoritative(string requestingPlayerId, string buildingId)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendActionRequest(new ActionRequestPayload { action_type = "UNLOAD", player_id = requestingPlayerId, unit_id = buildingId });
            return true;
        }
        return ExecuteHostUnloadValidation(requestingPlayerId, buildingId);
    }

    public bool RequestCancelTrainAuthoritative(string requestingPlayerId, string buildingId)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendActionRequest(new ActionRequestPayload { action_type = "CANCEL_TRAIN", player_id = requestingPlayerId, unit_id = buildingId });
            return true;
        }
        return ExecuteHostCancelTrainValidation(requestingPlayerId, buildingId);
    }

    public bool RequestDemolishAuthoritative(string requestingPlayerId, string buildingId)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendActionRequest(new ActionRequestPayload { action_type = "DEMOLISH", player_id = requestingPlayerId, unit_id = buildingId });
            return true;
        }
        return ExecuteHostDemolishValidation(requestingPlayerId, buildingId);
    }

    public bool RequestSetRallyAuthoritative(string requestingPlayerId, string buildingId, Vector3 point)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendActionRequest(new ActionRequestPayload
            {
                action_type = "SET_RALLY", player_id = requestingPlayerId, unit_id = buildingId,
                target_x = point.x, target_y = point.y, target_z = point.z
            });
            return true;
        }
        return ExecuteHostSetRallyValidation(requestingPlayerId, buildingId, point);
    }

    public bool RequestHelpBuildAuthoritative(string requestingPlayerId, string workerUnitId, string buildingId)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            SendActionRequest(new ActionRequestPayload { action_type = "HELP_BUILD", player_id = requestingPlayerId, unit_id = workerUnitId, target_id = buildingId });
            return true;
        }
        return ExecuteHostHelpBuildValidation(requestingPlayerId, workerUnitId, buildingId);
    }

    // ── Host Execution Authorities ───────────────────────────────────────

    public bool ExecuteHostMoveValidation(string requestingPlayerId, string unitNetworkId, Vector3 targetPos, bool attackMove = false, float? formationSpeed = null)
    {
        if (RejectEndedMatch()) return false;
        Unit u = FindUnitById(unitNetworkId);
        if (u != null)
        {
            if (u.teamId != requestingPlayerId)
            {
                Debug.LogWarning($"[ActionRequest FAIL] Player '{requestingPlayerId}' cannot command unit '{unitNetworkId}' ({u.teamId})!");
                return false;
            }
            OrderMove(u, targetPos, attackMove, formationSpeed);
            return true;
        }

        Debug.LogWarning($"[ActionRequest FAIL] Unit '{unitNetworkId}' not found on Host!");
        return false;
    }

    /// <summary>NAV-01: the one host group move for manual, client and AI orders. A foreign id rejects the whole
    /// order; dead or missing units are skipped. Slots and the shared speed come from the host's own state.</summary>
    public bool ExecuteHostGroupMoveValidation(string requestingPlayerId, System.Collections.Generic.IList<string> unitIds, Vector3 anchor,
        FormationType formation, bool attackMove, Vector3 facing = default, int frontFiles = 0)
    {
        if (RejectEndedMatch()) return false;
        if (unitIds == null || !Enum.IsDefined(typeof(FormationType), formation)) return false;
        var units = new System.Collections.Generic.List<Unit>(unitIds.Count);
        var seen = new System.Collections.Generic.HashSet<string>();
        foreach (var id in unitIds)
        {
            if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
            Unit u = FindUnitById(id);
            if (u == null || u.IsDead) continue;
            if (u.teamId != requestingPlayerId)
            {
                Debug.LogWarning($"[ActionRequest FAIL] Player '{requestingPlayerId}' cannot command unit '{id}' ({u.teamId})!");
                HostRejectReason = "not your unit";
                return false;
            }
            units.Add(u);
        }
        if (units.Count == 0) return false;
        var plan = SelectionManager.PlanGroupMove(units, formation, anchor, facing, out float? speed, Mathf.Clamp(frontFiles, 0, units.Count));
        foreach (var (u, slot) in plan) OrderMove(u, slot, attackMove, speed);
        FormationMarch.Begin(plan, facing, speed);
        return true;
    }

    /// <summary>AI orders and AI rally spawns: the target means what `u`'s team knows is there. A worker gathers an
    /// explored resource or helps build an own site there, else walks; a soldier attacks a known enemy building there,
    /// else attack-moves (fights on the way and where it stops). `slot` is the unit's formation spot near `target`.</summary>
    public static void OrderAt(Unit u, Vector3 slot, Vector3 target, float? formationSpeed = null)
    {
        if (u is WorkerUnit worker)
        {
            ResourceNode node = KnownResourceAt(u.teamId, target);
            if (node != null) { worker.CommandGather(node); return; }
            Building site = OwnBuildingAt(u.teamId, target);
            if (site != null && site.IsUnderConstruction && worker.CommandHelpBuild(site)) return;
            OrderMove(u, slot, false, formationSpeed);
            return;
        }
        if (u.unitType == UnitType.Scout) { OrderMove(u, slot, false, formationSpeed); return; } // scouts look, they do not fight
        Building enemy = KnownEnemyBuildingAt(u.teamId, target);
        if (enemy != null)
        {
            u.AttackBuilding(enemy);
            if (u.attackTargetBuilding == enemy) return;
        }
        OrderMove(u, slot, true, formationSpeed);
    }

    /// <summary>What `team` knows to be at `pos`, for player-facing text (never a tile coordinate): the same lookups
    /// OrderAt uses, so the row names what the order will actually do there.</summary>
    public static string PlaceName(string team, Vector3 pos)
    {
        ResourceNode node = KnownResourceAt(team, pos);
        if (node != null) return UiText.Format("ai.place.resource", UiText.Translate(node.resourceType.ToString()));
        Building b = OwnBuildingAt(team, pos);
        if (b != null) return UiText.Translate(GameData.GetBuilding(b.buildingType).name);
        b = KnownEnemyBuildingAt(team, pos);
        if (b != null) return UiText.Format("ai.place.enemy", UiText.Translate(GameData.GetBuilding(b.buildingType).name));
        string zone = VisibilityService.GetZoneName(pos);
        return zone != "Unknown" ? zone : UiText.Format("ai.place.open");
    }

    // Explored by `team` only: an AI order never reveals or uses a node the team has not seen.
    private static ResourceNode KnownResourceAt(string team, Vector3 pos)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b is not Farm farm || b.teamId != team || b.IsDestroyed || b.IsUnderConstruction || farm.Field == null) continue;
            var bounds = Building.FootprintBounds(b.buildingType, b.transform.position);
            if (bounds.Contains(new Vector3(pos.x, bounds.center.y, pos.z))) return farm.Field;
        }
        ResourceNode best = null;
        float bestSq = 3f * 3f;
        foreach (var n in FogOfWarManager.RegisteredResources)
        {
            if (n == null || n.IsDepleted || !VisibilityService.IsPositionExplored(team, n.transform.position)) continue;
            Vector3 d = n.transform.position - pos;
            d.y = 0f;
            if (d.sqrMagnitude < bestSq) { bestSq = d.sqrMagnitude; best = n; }
        }
        return best;
    }

    private static Building OwnBuildingAt(string team, Vector3 pos)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || b.teamId != team) continue;
            var area = Building.FootprintBounds(b.buildingType, b.transform.position);
            area.Expand(new Vector3(2f, 0f, 2f));
            if (area.Contains(new Vector3(pos.x, area.center.y, pos.z))) return b;
        }
        return null;
    }

    /// <summary>An enemy building `team` sees or remembers (last seen) whose footprint, plus a 3 m margin, holds `pos`.</summary>
    public static Building KnownEnemyBuildingAt(string team, Vector3 pos)
    {
        var seen = FogOfWarManager.Instance != null ? FogOfWarManager.Instance.LastSeenBuildings(team) : null;
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || string.IsNullOrEmpty(b.teamId) || b.teamId == team) continue;
            if (!VisibilityService.IsBuildingVisible(team, b) && (seen == null || !seen.ContainsKey(b.buildingId))) continue;
            var area = Building.FootprintBounds(b.buildingType, b.transform.position);
            area.Expand(new Vector3(6f, 0f, 6f));
            if (area.Contains(new Vector3(pos.x, area.center.y, pos.z))) return b;
        }
        return null;
    }

    private static void OrderMove(Unit u, Vector3 targetPos, bool attackMove, float? formationSpeed)
    {
        u.formationMoveSpeed = formationSpeed.HasValue && formationSpeed.Value > 0f
            ? Mathf.Min(formationSpeed.Value, u.moveSpeed) : (float?)null;
        if (u is WorkerUnit worker) worker.PlayerMoveCommand(targetPos); // workers just move (plan 8.6)
        else if (attackMove) u.AttackMove(targetPos);
        else u.MoveTo(targetPos);
    }

    public bool ExecuteHostStopValidation(string requestingPlayerId, string unitNetworkId, bool? holdGround)
    {
        if (RejectEndedMatch()) return false;
        Unit u = FindUnitById(unitNetworkId);
        if (u == null || u.teamId != requestingPlayerId) return false;

        if (holdGround.HasValue) u.holdGround = holdGround.Value;
        u.Stop();
        return true;
    }

    public bool ExecuteHostAttackUnitValidation(string requestingPlayerId, string unitNetworkId, string targetUnitNetworkId)
    {
        if (RejectEndedMatch()) return false;
        Unit attacker = FindUnitById(unitNetworkId);
        Unit target = FindUnitById(targetUnitNetworkId);

        if (attacker != null && target != null)
        {
            if (attacker.teamId != requestingPlayerId) return false;
            attacker.Attack(target);
            if (attacker.attackTarget != target)
            {
                Debug.LogWarning($"[ActionRequest FAIL] Unit '{unitNetworkId}' cannot attack '{targetUnitNetworkId}' (hidden or invalid).");
                return false;
            }
            return true;
        }

        return false;
    }

    public bool ExecuteHostAttackBuildingValidation(string requestingPlayerId, string unitNetworkId, string targetBuildingName)
    {
        if (RejectEndedMatch()) return false;
        Unit attacker = FindUnitById(unitNetworkId);
        Building targetBuilding = FindBuildingByName(targetBuildingName);

        if (attacker != null && targetBuilding != null)
        {
            if (attacker.teamId != requestingPlayerId) return false;
            attacker.AttackBuilding(targetBuilding);
            if (attacker.attackTargetBuilding != targetBuilding) return false;
            return true;
        }

        return false;
    }

    public bool ExecuteHostGatherValidation(string requestingPlayerId, string unitNetworkId, string resourceNodeName)
    {
        if (RejectEndedMatch()) return false;
        Unit u = FindUnitById(unitNetworkId);
        ResourceNode node = FindResourceNodeByName(requestingPlayerId, resourceNodeName);

        if (u is WorkerUnit worker && node != null)
        {
            if (worker.teamId != requestingPlayerId || worker.IsDead || worker.IsGarrisoned || node.IsDepleted || !node.UsableBy(requestingPlayerId)) return false;
            worker.CommandGather(node);
            Debug.Log($"[ActionRequest PASS] Host ordered worker '{unitNetworkId}' to gather '{resourceNodeName}'.");
            return true;
        }

        return false;
    }

    public Building FindBestProductionBuilding(string requestingPlayerId, BuildingType buildingType, UnitType? unitType = null)
    {
        Building bestBuilding = null;
        int lowestQueue = int.MaxValue;

        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b == null || b.IsDestroyed || b.IsUnderConstruction || b.teamId != requestingPlayerId || b.buildingType != buildingType)
                continue;

            UnitType? unit = unitType ?? b.ProducedUnit;
            if (!unit.HasValue || !b.CanTrain(unit.Value, out _)) continue;

            int q = b.QueueCount + (b.IsTraining ? 1 : 0);
            if (q < lowestQueue)
            {
                lowestQueue = q;
                bestBuilding = b;
            }
            else if (q == lowestQueue && bestBuilding != null)
            {
                // Deterministic tie-breaker: sort by building name / ID
                if (string.CompareOrdinal(b.name, bestBuilding.name) < 0)
                {
                    bestBuilding = b;
                }
            }
        }

        return bestBuilding;
    }

    // Explicit selection must either succeed there or fail; never silently train in another building.
    public bool ExecuteHostTrainValidation(string requestingPlayerId, BuildingType buildingType, string buildingId = null, UnitType? unitType = null, Vector3? target = null, string planId = null, int actionIndex = -1)
    {
        if (RejectEndedMatch()) return false;
        Building best = string.IsNullOrEmpty(buildingId) ? FindBestProductionBuilding(requestingPlayerId, buildingType, unitType) : FindBuildingByName(buildingId);
        if (best == null || best.teamId != requestingPlayerId || best.buildingType != buildingType || best.IsUnderConstruction) return false;
        UnitType? unit = unitType ?? best.ProducedUnit;
        return unit.HasValue && best.TrainUnit(unit.Value, target, planId, actionIndex);
    }

    public bool ExecuteHostDropOffValidation(string requestingPlayerId, string workerUnitId)
    {
        if (RejectEndedMatch()) return false;
        WorkerUnit worker = FindUnitById(workerUnitId) as WorkerUnit;
        if (worker != null && !worker.IsDead && worker.teamId == requestingPlayerId)
        {
            worker.CommandDropOff();
            Debug.Log($"[ActionRequest PASS] Host ordered worker '{worker.unitId}' ({requestingPlayerId}) to drop off resources.");
            return true;
        }

        return false;
    }

    public bool ExecuteHostHarvestObeliskValidation(string requestingPlayerId, string workerUnitId, string obeliskName)
    {
        if (RejectEndedMatch()) return false;
        WorkerUnit worker = FindUnitById(workerUnitId) as WorkerUnit;
        if (worker == null || worker.IsDead || worker.teamId != requestingPlayerId) return false;

        ArithmeticObelisk obelisk = null;
        ArithmeticObelisk[] allObelisks = FindObjectsByType<ArithmeticObelisk>();
        foreach (var o in allObelisks)
        {
            if (o != null && (o.name == obeliskName || string.IsNullOrEmpty(obeliskName)))
            {
                obelisk = o;
                break;
            }
        }

        if (obelisk != null)
        {
            worker.CommandHarvestObelisk(obelisk);
            Debug.Log($"[ActionRequest PASS] Host ordered worker '{worker.unitId}' ({requestingPlayerId}) to harvest obelisk '{obelisk.name}'.");
            return true;
        }

        return false;
    }

    public bool ExecuteHostBuildValidation(string requestingPlayerId, string workerUnitId, BuildingType buildingType, Vector3 buildPos, string planId = null, int actionIndex = -1)
    {
        if (RejectEndedMatch()) return false;
        WorkerUnit worker = FindUnitById(workerUnitId) as WorkerUnit;
        if (worker != null && !worker.IsDead && worker.teamId == requestingPlayerId)
        {
            bool ok = worker.CommandBuildBuilding(buildingType, buildPos, planId, actionIndex);
            Debug.Log($"[ActionRequest PASS] Host ordered worker '{worker.unitId}' ({requestingPlayerId}) to build {buildingType} at {buildPos}. Result: {ok}");
            return ok;
        }
        return false;
    }

    public bool ExecuteHostResearchValidation(string requestingPlayerId, string techName)
    {
        if (RejectEndedMatch()) return false;
        if (!PlayerEconomy.Instance.CanResearch(techName, requestingPlayerId, out string reason)) { HostRejectReason = reason; return false; }
        return PlayerEconomy.Instance.Research(techName, requestingPlayerId);
    }

    public bool ExecuteHostGarrisonValidation(string requestingPlayerId, string unitId, string buildingId)
    {
        if (RejectEndedMatch()) return false;
        var tc = FindBuildingByName(buildingId) as GarrisonBuilding;
        Unit unit = FindUnitById(unitId);
        if (tc == null || unit == null || tc.teamId != requestingPlayerId || unit.teamId != requestingPlayerId) { HostRejectReason = "unit or shelter (Town Center/Tower) not found"; return false; }
        if (!tc.CommandGarrison(unit)) { HostRejectReason = "cannot garrison (full, Siege, or under construction)"; return false; }
        return true;
    }

    public bool ExecuteHostUnloadValidation(string requestingPlayerId, string buildingId)
    {
        if (RejectEndedMatch()) return false;
        var tc = FindBuildingByName(buildingId) as GarrisonBuilding;
        if (tc == null || tc.teamId != requestingPlayerId) { HostRejectReason = "shelter (Town Center/Tower) not found"; return false; }
        tc.Unload();
        return true;
    }

    public bool ExecuteHostCancelTrainValidation(string requestingPlayerId, string buildingId)
    {
        if (RejectEndedMatch()) return false;
        Building b = FindBuildingByName(buildingId);
        if (b == null || b.teamId != requestingPlayerId) { HostRejectReason = "building not found"; return false; }
        return b.CancelLastQueuedUnit();
    }

    public bool ExecuteHostDemolishValidation(string requestingPlayerId, string buildingId)
    {
        if (RejectEndedMatch()) return false;
        Building b = FindBuildingByName(buildingId);
        if (b == null || b.teamId != requestingPlayerId || !b.Demolish()) { HostRejectReason = "cannot demolish"; return false; }
        return true;
    }

    public bool ExecuteHostSetRallyValidation(string requestingPlayerId, string buildingId, Vector3 point)
    {
        if (RejectEndedMatch()) return false;
        Building b = FindBuildingByName(buildingId);
        if (b == null || b.teamId != requestingPlayerId || b.IsUnderConstruction || b.ProducedUnit == null) { HostRejectReason = "cannot set rally point"; return false; }
        b.RallyPoint = point;
        b.HasRallyPoint = true;
        return true;
    }

    public bool ExecuteHostHelpBuildValidation(string requestingPlayerId, string workerUnitId, string buildingId)
    {
        if (RejectEndedMatch()) return false;
        var worker = FindUnitById(workerUnitId) as WorkerUnit;
        Building site = FindBuildingByName(buildingId);
        if (worker == null || worker.IsDead || worker.teamId != requestingPlayerId || site == null) { HostRejectReason = "worker or site not found"; return false; }
        return worker.CommandHelpBuild(site);
    }

    public bool ExecuteHostOperationValidation(string requestingPlayerId, string operation, string targetUnitId, int opParam, string casterId = null, bool allowApproach = false)
    {
        if (RejectEndedMatch()) return false;
        Unit target = FindUnitById(targetUnitId);
        if (target == null) return false;

        Unit caster = string.IsNullOrEmpty(casterId)
            ? OperationService.NearestAdept(requestingPlayerId, target.transform.position, operation)
            : FindUnitById(casterId);
        if (caster != null && caster.teamId != requestingPlayerId) { HostRejectReason = "caster is not yours"; return false; }
        // Manual orders approach like the host HUD; validated atomic AI plans retain the strict cast boundary.
        string reason;
        bool ok = allowApproach
            ? OperationService.TryCastOrApproach(caster, operation, target, opParam, out reason)
            : OperationService.TryCast(caster, operation, target, opParam, out reason);
        if (!ok) HostRejectReason = reason;
        return ok;
    }

    // ── Helper Finders ───────────────────────────────────────────────────

    // Exact unitId only: every worker's GameObject is named "{team}_Worker", which is also the
    // starting worker's unitId, so a name match sent orders to the wrong worker.
    private Unit FindUnitById(string id)
    {
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u != null && u.unitId == id) return u;
        }
        return null;
    }

    // F3.8: exact buildingId match only — two buildings of the same type/team share the same
    // "{team}_{type}" GameObject name, so name-based or fuzzy Contains matching could target
    // the wrong one. Callers now always pass Building.buildingId, not target.name.
    private Building FindBuildingByName(string buildingId)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
        {
            if (b != null && !b.IsDestroyed && b.buildingId == buildingId) return b;
        }
        return null;
    }

    private ResourceNode FindResourceNodeByName(string team, string name)
    {
        foreach (var b in FogOfWarManager.RegisteredBuildings)
            if (b is Farm farm && b.teamId == team && !b.IsDestroyed && !b.IsUnderConstruction
                && farm.Field != null && farm.Field.name == name) return farm.Field;
        foreach (var n in FogOfWarManager.RegisteredResources)
        {
            if (n != null && n.name == name) return n;
        }
        return null;
    }

    // ── Dispatch ─────────────────────────────────────────────────────────

    public void SendActionRequest(ActionRequestPayload payload)
    {
        if (!FusionCommands.TrySend(payload))
            Debug.LogWarning($"[NetworkedActionRequest] No Fusion client session; {payload.action_type} dropped.");
    }

    // Host side of a remote command; `team` comes from the connection (FusionCommands), never from the payload.
    /// <summary>Why the last host-side command was refused; sent back to the asking client.</summary>
    public static string HostRejectReason;

    private static bool RejectEndedMatch()
    {
        if (GameVictoryManager.Instance?.IsGameEnded != true) return false;
        HostRejectReason = "match ended";
        return true;
    }

    public bool ExecuteOnHost(ActionRequestPayload req, string team)
    {
        HostRejectReason = null;
        if (RejectEndedMatch()) return false;
        Vector3 target = new Vector3(req.target_x, req.target_y, req.target_z);
        switch (req.action_type)
        {
            case "MOVE": return ExecuteHostMoveValidation(team, req.unit_id, target, formationSpeed: req.formation_speed);
            case "ATTACK_MOVE": return ExecuteHostMoveValidation(team, req.unit_id, target, attackMove: true, formationSpeed: req.formation_speed);
            case "MOVE_GROUP":
            case "ATTACK_MOVE_GROUP":
                return ExecuteHostGroupMoveValidation(team, req.unit_ids, target, (FormationType)req.op_param,
                    req.action_type == "ATTACK_MOVE_GROUP", new Vector3(req.facing_x, 0f, req.facing_z), req.front_files);
            case "STOP": return ExecuteHostStopValidation(team, req.unit_id, null);
            case "HOLD_GROUND": return ExecuteHostStopValidation(team, req.unit_id, req.op_param != 0);
            case "SURRENDER":
                if (RTSNetworkManager.Instance == null || RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame) return false;
                GameVictoryManager.Instance?.Surrender(team);
                return true;
            case "ATTACK_UNIT": return ExecuteHostAttackUnitValidation(team, req.unit_id, req.target_id);
            case "ATTACK_BUILDING": return ExecuteHostAttackBuildingValidation(team, req.unit_id, req.target_id);
            case "GATHER": return ExecuteHostGatherValidation(team, req.unit_id, req.target_id);
            case "DROP_OFF": return ExecuteHostDropOffValidation(team, req.unit_id);
            case "HARVEST_OBELISK": return ExecuteHostHarvestObeliskValidation(team, req.unit_id, req.target_id);
            case "TRAIN":
                if (!Enum.TryParse<BuildingType>(req.building_type, out var trainType)) return false;
                UnitType? trainUnit = null;
                if (!string.IsNullOrEmpty(req.target_id))
                {
                    if (!Enum.TryParse<UnitType>(req.target_id, out var parsed) || !Enum.IsDefined(typeof(UnitType), parsed)) return false;
                    trainUnit = parsed;
                }
                return ExecuteHostTrainValidation(team, trainType, req.unit_id, trainUnit);
            case "BUILD":
                return Enum.TryParse<BuildingType>(req.building_type, out var buildType) && ExecuteHostBuildValidation(team, req.unit_id, buildType, target);
            case "RESEARCH": return ExecuteHostResearchValidation(team, req.target_id);
            case "CAST_OPERATION": return ExecuteHostOperationValidation(team, req.target_id, req.unit_id, req.op_param, req.caster_id, allowApproach: true);
            case "GARRISON": return ExecuteHostGarrisonValidation(team, req.unit_id, req.target_id);
            case "UNLOAD": return ExecuteHostUnloadValidation(team, req.unit_id);
            case "CANCEL_TRAIN": return ExecuteHostCancelTrainValidation(team, req.unit_id);
            case "DEMOLISH": return ExecuteHostDemolishValidation(team, req.unit_id);
            case "SET_RALLY": return ExecuteHostSetRallyValidation(team, req.unit_id, target);
            case "HELP_BUILD": return ExecuteHostHelpBuildValidation(team, req.unit_id, req.target_id);
            default: return false;
        }
    }
}

[Serializable]
public class ActionRequestPayload
{
    public string action_type; // MOVE, MOVE_GROUP, ATTACK_MOVE_GROUP, STOP, HOLD_GROUND, SURRENDER, ATTACK_UNIT, ATTACK_BUILDING, GATHER, TRAIN, BUILD, RESEARCH, CAST_OPERATION, CANCEL_TRAIN, DEMOLISH, SET_RALLY, HELP_BUILD, GARRISON, UNLOAD
    public string player_id;
    public string unit_id;
    public string target_id;
    public float target_x;
    public float target_y;
    public float target_z;
    public float formation_speed; // 0 clears formation; positive values are capped to the host unit's speed.
    public string[] unit_ids; // MOVE_GROUP / ATTACK_MOVE_GROUP members; op_param carries the FormationType.
    public float facing_x;
    public float facing_z;
    public int front_files; // NAV-03b right-drag front width; 0 = the formation's own width, host clamps to the group.
    public string building_type;
    public int op_param;
    public string caster_id;
    public int request_id;
}
