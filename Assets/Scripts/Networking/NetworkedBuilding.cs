using UnityEngine;

public class NetworkedBuilding : MonoBehaviour
{
    [Header("Network Identity")]
    public string networkBuildingId;
    public string ownerPlayerId = "Player1";

    [Header("Networked State")]
    public int syncedHealth;
    public int syncedMaxHealth = 500;

    private Building baseBuilding;

    public bool IsTownCenter
    {
        get
        {
            if (baseBuilding == null) baseBuilding = GetComponent<Building>();
            return baseBuilding is TownCenter;
        }
    }

    private void Awake()
    {
        baseBuilding = GetComponent<Building>();
        if (string.IsNullOrEmpty(networkBuildingId))
        {
            networkBuildingId = System.Guid.NewGuid().ToString();
        }
    }

    private void Start()
    {
        if (baseBuilding == null) baseBuilding = GetComponent<Building>();
        if (baseBuilding != null)
        {
            syncedHealth = baseBuilding.currentHealth;
            syncedMaxHealth = baseBuilding.maxHealth;
            ownerPlayerId = baseBuilding.teamId;
            baseBuilding.OnBuildingDestroyed += OnBuildingDestroyedHost;
        }
    }

    private void OnBuildingDestroyedHost(Building b)
    {
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority)
        {
            Debug.Log($"[NetworkedBuilding] Host confirmed destruction of {b.buildingType} for {ownerPlayerId}");
            if (IsTownCenter && GameManager.Instance != null)
            {
                string winner = ownerPlayerId == "Player1" ? "Player2" : "Player1";
                GameManager.Instance.EndGame(winner);
            }
        }
    }
}
