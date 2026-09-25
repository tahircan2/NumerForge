using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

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

    public bool RequestMoveAuthoritative(string requestingPlayerId, string unitNetworkId, Vector3 targetPos)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "MOVE",
                player_id = requestingPlayerId,
                unit_id = unitNetworkId,
                target_x = targetPos.x,
                target_y = targetPos.y,
                target_z = targetPos.z
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostMoveValidation(requestingPlayerId, unitNetworkId, targetPos);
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

    public bool RequestDamageBuildingAuthoritative(string requestingPlayerId, string targetBuildingName, int damage)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "DAMAGE_BUILDING",
                player_id = requestingPlayerId,
                target_id = targetBuildingName,
                op_param = damage
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostDamageBuildingValidation(requestingPlayerId, targetBuildingName, damage);
    }

    public bool RequestDamageUnitAuthoritative(string requestingPlayerId, string targetUnitId, int damage)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "DAMAGE_UNIT",
                player_id = requestingPlayerId,
                target_id = targetUnitId,
                op_param = damage
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostDamageUnitValidation(requestingPlayerId, targetUnitId, damage);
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

    public bool RequestTrainUnitAuthoritative(string requestingPlayerId, BuildingType buildingType)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "TRAIN",
                player_id = requestingPlayerId,
                building_type = buildingType.ToString()
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostTrainValidation(requestingPlayerId, buildingType);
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

    public bool RequestOperationAuthoritative(string requestingPlayerId, string operation, string targetUnitId, int opParam = 0)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            ActionRequestPayload payload = new ActionRequestPayload
            {
                action_type = "CAST_OPERATION",
                player_id = requestingPlayerId,
                unit_id = targetUnitId,
                target_id = operation,
                op_param = opParam
            };
            SendActionRequest(payload);
            return true;
        }

        return ExecuteHostOperationValidation(requestingPlayerId, operation, targetUnitId, opParam);
    }

    // ── Host Execution Authorities ───────────────────────────────────────

    public bool ExecuteHostMoveValidation(string requestingPlayerId, string unitNetworkId, Vector3 targetPos)
    {
        Unit u = FindUnitByIdOrName(unitNetworkId);
        if (u != null)
        {
            if (u.teamId != requestingPlayerId)
            {
                Debug.LogWarning($"[ActionRequest FAIL] Player '{requestingPlayerId}' cannot command unit '{unitNetworkId}' ({u.teamId})!");
                return false;
            }

            if (u is WorkerUnit worker) worker.PlayerMoveCommand(targetPos);
            else u.MoveTo(targetPos);
            Debug.Log($"[ActionRequest PASS] Host moved unit '{unitNetworkId}' to {targetPos}.");
            return true;
        }

        Debug.LogWarning($"[ActionRequest FAIL] Unit '{unitNetworkId}' not found on Host!");
        return false;
    }

    public bool ExecuteHostAttackUnitValidation(string requestingPlayerId, string unitNetworkId, string targetUnitNetworkId)
    {
        Unit attacker = FindUnitByIdOrName(unitNetworkId);
        Unit target = FindUnitByIdOrName(targetUnitNetworkId);

        if (attacker != null && target != null)
        {
            if (attacker.teamId != requestingPlayerId) return false;
            attacker.Attack(target);
            Debug.Log($"[ActionRequest PASS] Host ordered unit '{unitNetworkId}' to attack unit '{targetUnitNetworkId}'.");
            return true;
        }

        return false;
    }

    public bool ExecuteHostAttackBuildingValidation(string requestingPlayerId, string unitNetworkId, string targetBuildingName)
    {
        Unit attacker = FindUnitByIdOrName(unitNetworkId);
        Building targetBuilding = FindBuildingByName(targetBuildingName);

        if (attacker != null && targetBuilding != null)
        {
            if (attacker.teamId != requestingPlayerId) return false;
            attacker.AttackBuilding(targetBuilding);
            Debug.Log($"[ActionRequest PASS] Host ordered unit '{unitNetworkId}' to attack building '{targetBuildingName}'.");
            return true;
        }

        return false;
    }

    public bool ExecuteHostDamageBuildingValidation(string requestingPlayerId, string targetBuildingName, int damage)
    {
        Building targetBuilding = FindBuildingByName(targetBuildingName);
        if (targetBuilding != null && !targetBuilding.IsDestroyed)
        {
            if (targetBuilding.teamId != requestingPlayerId)
            {
                targetBuilding.TakeDamage(damage);
                Debug.Log($"[ActionRequest PASS] Host registered {damage} damage to building '{targetBuildingName}' from {requestingPlayerId}. Remaining HP: {targetBuilding.currentHealth}/{targetBuilding.maxHealth}");
                return true;
            }
        }
        return false;
    }

    public bool ExecuteHostDamageUnitValidation(string requestingPlayerId, string targetUnitId, int damage)
    {
        Unit targetUnit = FindUnitByIdOrName(targetUnitId);
        if (targetUnit != null && !targetUnit.IsDead)
        {
            if (targetUnit.teamId != requestingPlayerId)
            {
                targetUnit.TakeDamage(damage);
                return true;
            }
        }
        return false;
    }

    public bool ExecuteHostGatherValidation(string requestingPlayerId, string unitNetworkId, string resourceNodeName)
    {
        Unit u = FindUnitByIdOrName(unitNetworkId);
        ResourceNode node = FindResourceNodeByName(resourceNodeName);

        if (u is WorkerUnit worker && node != null)
        {
            if (worker.teamId != requestingPlayerId) return false;
            worker.CommandGather(node);
            Debug.Log($"[ActionRequest PASS] Host ordered worker '{unitNetworkId}' to gather '{resourceNodeName}'.");
            return true;
        }

        return false;
    }

    public Building FindBestProductionBuilding(string requestingPlayerId, BuildingType buildingType)
    {
        Building[] buildings = FindObjectsByType<Building>();
        Building bestBuilding = null;
        int lowestQueue = int.MaxValue;

        foreach (var b in buildings)
        {
            if (b == null || b.IsDestroyed || b.teamId != requestingPlayerId || b.buildingType != buildingType)
                continue;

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

    public bool ExecuteHostTrainValidation(string requestingPlayerId, BuildingType buildingType)
    {
        Building best = FindBestProductionBuilding(requestingPlayerId, buildingType);
        if (best != null)
        {
            if (best is TownCenter tc) return tc.TrainWorker();
            if (best is Barracks bk) return bk.TrainSpearman();
            if (best is ArcheryRange ar) return ar.TrainArcher();
            if (best is Stable st) return st.TrainCavalry();
            if (best is SiegeWorkshop sw) return sw.TrainSiege();
            if (best is Observatory ob) return ob.TrainNumericAdept();
        }
        return false;
    }

    public bool ExecuteHostDropOffValidation(string requestingPlayerId, string workerUnitId)
    {
        Unit u = FindUnitByIdOrName(workerUnitId);
        WorkerUnit worker = u as WorkerUnit;
        if (worker == null || worker.teamId != requestingPlayerId)
        {
            WorkerUnit[] allWorkers = FindObjectsByType<WorkerUnit>();
            foreach (var w in allWorkers)
            {
                if (w != null && !w.IsDead && w.teamId == requestingPlayerId && w.carriedAmount > 0)
                {
                    worker = w;
                    break;
                }
            }
        }

        if (worker != null && worker.teamId == requestingPlayerId)
        {
            worker.CommandDropOff();
            Debug.Log($"[ActionRequest PASS] Host ordered worker '{worker.unitId}' ({requestingPlayerId}) to drop off resources.");
            return true;
        }

        return false;
    }

    public bool ExecuteHostHarvestObeliskValidation(string requestingPlayerId, string workerUnitId, string obeliskName)
    {
        Unit u = FindUnitByIdOrName(workerUnitId);
        WorkerUnit worker = u as WorkerUnit;
        if (worker == null || worker.teamId != requestingPlayerId)
        {
            WorkerUnit[] allWorkers = FindObjectsByType<WorkerUnit>();
            foreach (var w in allWorkers)
            {
                if (w != null && !w.IsDead && w.teamId == requestingPlayerId)
                {
                    worker = w;
                    break;
                }
            }
        }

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

        if (worker != null && worker.teamId == requestingPlayerId && obelisk != null)
        {
            worker.CommandHarvestObelisk(obelisk);
            Debug.Log($"[ActionRequest PASS] Host ordered worker '{worker.unitId}' ({requestingPlayerId}) to harvest obelisk '{obelisk.name}'.");
            return true;
        }

        return false;
    }

    public bool ExecuteHostBuildValidation(string requestingPlayerId, string workerUnitId, BuildingType buildingType, Vector3 buildPos)
    {
        Unit u = FindUnitByIdOrName(workerUnitId);
        WorkerUnit worker = u as WorkerUnit;

        // Resilient fallback: If specified worker not found, find nearest worker of requestingPlayerId
        if (worker == null || worker.teamId != requestingPlayerId)
        {
            WorkerUnit[] allWorkers = FindObjectsByType<WorkerUnit>();
            float minDist = float.MaxValue;
            foreach (var w in allWorkers)
            {
                if (w != null && !w.IsDead && w.teamId == requestingPlayerId)
                {
                    float d = Vector3.Distance(w.transform.position, buildPos);
                    if (d < minDist)
                    {
                        minDist = d;
                        worker = w;
                    }
                }
            }
        }

        if (worker != null && worker.teamId == requestingPlayerId)
        {
            bool ok = worker.CommandBuildBuilding(buildingType, buildPos);
            Debug.Log($"[ActionRequest PASS] Host ordered worker '{worker.unitId}' ({requestingPlayerId}) to build {buildingType} at {buildPos}. Result: {ok}");
            return ok;
        }
        return false;
    }

    public bool ExecuteHostResearchValidation(string requestingPlayerId, string techName)
    {
        if (PlayerEconomy.Instance == null) return false;
        string t = techName.ToLowerInvariant();
        if (t.Contains("age_ii") || t.Contains("age2") || t.Contains("feudal"))
            return PlayerEconomy.Instance.UpgradeToAge2(requestingPlayerId);
        if (t.Contains("age_iii") || t.Contains("age3") || t.Contains("imperial"))
            return PlayerEconomy.Instance.UpgradeToAge3(requestingPlayerId);
        if (t.Contains("forging"))
            return PlayerEconomy.Instance.ResearchForging(requestingPlayerId);
        if (t.Contains("scalearmor") || t.Contains("scale_armor"))
            return PlayerEconomy.Instance.ResearchScaleArmor(requestingPlayerId);
        if (t.Contains("ballistics"))
            return PlayerEconomy.Instance.ResearchBallistics(requestingPlayerId);
        if (t.Contains("wheelbarrow"))
            return PlayerEconomy.Instance.ResearchWheelbarrow(requestingPlayerId);
        return false;
    }

    public bool ExecuteHostOperationValidation(string requestingPlayerId, string operation, string targetUnitId, int opParam)
    {
        Unit target = FindUnitByIdOrName(targetUnitId);
        if (target == null || target.IsDead) return false;

        int essenceCost = 30;
        if (operation == "MULTIPLY" || operation == "DIVIDE") essenceCost = 50;
        if (operation == "POWER" || operation == "DERIVATIVE") essenceCost = 80;

        if (PlayerEconomy.Instance != null && !PlayerEconomy.Instance.DeductEssence(essenceCost, requestingPlayerId))
        {
            return false;
        }

        switch (operation.ToUpperInvariant())
        {
            case "ADD": target.ModifyValue(opParam != 0 ? opParam : 2); break;
            case "SUBTRACT": target.ModifyValue(-(opParam != 0 ? opParam : 2)); break;
            case "MULTIPLY": target.SetValue(target.unitValue * (opParam != 0 ? opParam : 2)); break;
            case "DIVIDE": target.SetValue(target.unitValue / Mathf.Max(1, opParam != 0 ? opParam : 2)); target.isValueRevealed = true; break;
            case "POWER": target.SetValue(target.unitValue * target.unitValue); break;
            case "DERIVATIVE": target.SetValue(0); target.isValueRevealed = true; break;
            case "MEASURE": target.isValueRevealed = true; break;
        }

        Debug.Log($"[ActionRequest PASS] Host executed {operation} on {target.unitId} for {requestingPlayerId}.");
        return true;
    }

    // ── Helper Finders ───────────────────────────────────────────────────

    private Unit FindUnitByIdOrName(string id)
    {
        Unit[] allUnits = FindObjectsByType<Unit>();
        foreach (var u in allUnits)
        {
            if (u == null) continue;
            if (u.unitId == id || u.name == id) return u;
            var net = u.GetComponent<NetworkedUnit>();
            if (net != null && net.networkUnitId == id) return u;
        }
        return null;
    }

    private Building FindBuildingByName(string name)
    {
        Building[] allBuildings = FindObjectsByType<Building>();
        // 1. Exact match by name or buildingId
        foreach (var b in allBuildings)
        {
            if (b != null && !b.IsDestroyed && (b.name == name || b.buildingId == name)) return b;
        }
        // 2. Type or partial match
        foreach (var b in allBuildings)
        {
            if (b != null && !b.IsDestroyed && (b.buildingType.ToString() == name || b.name.Contains(name) || name.Contains(b.name))) return b;
        }
        return null;
    }

    private ResourceNode FindResourceNodeByName(string name)
    {
        ResourceNode[] allNodes = FindObjectsByType<ResourceNode>();
        foreach (var n in allNodes)
        {
            if (n != null && n.name == name) return n;
        }
        return null;
    }

    // ── HTTP Dispatcher ──────────────────────────────────────────────────

    public void SendActionRequest(ActionRequestPayload payload)
    {
        string json = JsonUtility.ToJson(payload);
        StartCoroutine(PostActionRequestCoroutine(json));
    }

    private string GetActionRequestUrl()
    {
        string ip = (RTSNetworkManager.Instance != null && !string.IsNullOrEmpty(RTSNetworkManager.Instance.remoteHostIp))
            ? RTSNetworkManager.Instance.remoteHostIp
            : "127.0.0.1";
        int port = (RTSNetworkManager.Instance != null) ? RTSNetworkManager.Instance.networkPort : 8765;
        return $"http://{ip}:{port}/action_request";
    }

    private IEnumerator PostActionRequestCoroutine(string json)
    {
        byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(json);
        string url = GetActionRequestUrl();
        using (UnityWebRequest www = new UnityWebRequest(url, "POST"))
        {
            www.uploadHandler = new UploadHandlerRaw(bodyRaw);
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("Content-Type", "application/json");
            www.timeout = 2;
            yield return www.SendWebRequest();

            if (www.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[NetworkedActionRequest] HTTP POST to {url} failed: {www.error}");
            }
        }
    }
}

[Serializable]
public class ActionRequestPayload
{
    public string action_type; // MOVE, ATTACK_UNIT, ATTACK_BUILDING, GATHER, TRAIN, BUILD, RESEARCH, CAST_OPERATION
    public string player_id;
    public string unit_id;
    public string target_id;
    public float target_x;
    public float target_y;
    public float target_z;
    public string building_type;
    public int op_param;
}
