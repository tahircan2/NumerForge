using System;
using UnityEngine;

public class NetworkedActionRequest : MonoBehaviour
{
    public static NetworkedActionRequest Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    /// <summary>
    /// Client sends move request to Host Authority.
    /// Host validates and executes movement.
    /// </summary>
    public bool RequestMoveAuthoritative(string requestingPlayerId, string unitNetworkId, Vector3 targetPos)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            Debug.Log($"[ActionRequest] Client '{requestingPlayerId}' routed move request to Host for unit '{unitNetworkId}'.");
            // RPC Simulation: Route request to Host
            return ExecuteHostMoveValidation(requestingPlayerId, unitNetworkId, targetPos);
        }

        return ExecuteHostMoveValidation(requestingPlayerId, unitNetworkId, targetPos);
    }

    private bool ExecuteHostMoveValidation(string requestingPlayerId, string unitNetworkId, Vector3 targetPos)
    {
        NetworkedUnit[] units = FindObjectsByType<NetworkedUnit>();
        foreach (var nu in units)
        {
            if (nu.networkUnitId == unitNetworkId)
            {
                if (nu.ownerPlayerId != requestingPlayerId)
                {
                    Debug.LogWarning($"[ActionRequest FAIL] Player '{requestingPlayerId}' attempted to move unit owned by '{nu.ownerPlayerId}'!");
                    return false;
                }

                Unit baseUnit = nu.GetComponent<Unit>();
                if (baseUnit != null)
                {
                    baseUnit.MoveTo(targetPos);
                    Debug.Log($"[ActionRequest PASS] Host validated move for unit '{unitNetworkId}' to {targetPos}.");
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Client sends train unit request to Host Authority.
    /// Host validates resources & pop cap, then queues training.
    /// </summary>
    public bool RequestTrainUnitAuthoritative(string requestingPlayerId, BuildingType buildingType)
    {
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            if (b.teamId == requestingPlayerId && b.buildingType == buildingType)
            {
                if (b is TownCenter tc) return tc.TrainWorker();
                if (b is Barracks bk) return bk.TrainSpearman();
                if (b is ArcheryRange ar) return ar.TrainArcher();
                if (b is Stable st) return st.TrainCavalry();
                if (b is SiegeWorkshop sw) return sw.TrainSiege();
                if (b is Observatory ob) return ob.TrainNumericAdept();
            }
        }
        return false;
    }
}
