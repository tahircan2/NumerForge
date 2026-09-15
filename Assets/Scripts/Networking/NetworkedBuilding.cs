using UnityEngine;

public class NetworkedBuilding : MonoBehaviour
{
    [Header("Network Identity")]
    public string networkBuildingId;
    public string ownerPlayerId = "Player1";

    [Header("Networked State")]
    public int syncedHealth;
    public int syncedMaxHealth = 500;
    public bool isTownCenter = false;

    private Building baseBuilding;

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
        if (baseBuilding != null)
        {
            syncedHealth = baseBuilding.currentHealth;
            syncedMaxHealth = baseBuilding.maxHealth;
            ownerPlayerId = baseBuilding.teamId;
            isTownCenter = baseBuilding is TownCenter;
            baseBuilding.OnBuildingDestroyed += OnBuildingDestroyedHost;
        }
    }

    private void OnBuildingDestroyedHost(Building b)
    {
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority)
        {
            Debug.Log($"[NetworkedBuilding] Host confirmed destruction of {b.buildingType} for {ownerPlayerId}");
            if (isTownCenter && GameManager.Instance != null)
            {
                string winner = ownerPlayerId == "Player1" ? "Player2" : "Player1";
                GameManager.Instance.EndGame(winner);
            }
        }
    }
}
