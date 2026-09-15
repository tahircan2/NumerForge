using UnityEngine;

public class NetworkedUnit : MonoBehaviour
{
    [Header("Network Identity")]
    public string networkUnitId;
    public string ownerPlayerId = "Player1";

    [Header("Networked State")]
    public Vector3 syncedPosition;
    public int syncedHealth;
    public int syncedMaxHealth = 100;
    public UnitState syncedState = UnitState.Idle;

    private Unit baseUnit;

    private void Awake()
    {
        baseUnit = GetComponent<Unit>();
        if (string.IsNullOrEmpty(networkUnitId))
        {
            networkUnitId = System.Guid.NewGuid().ToString();
        }
    }

    private void Start()
    {
        if (baseUnit != null)
        {
            syncedHealth = baseUnit.currentHealth;
            syncedMaxHealth = baseUnit.maxHealth;
            ownerPlayerId = baseUnit.teamId;
            syncedPosition = transform.position;
        }
    }

    private void Update()
    {
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority)
        {
            // Host Authority: Broadcast local state to network
            if (baseUnit != null)
            {
                syncedPosition = baseUnit.transform.position;
                syncedHealth = baseUnit.currentHealth;
                syncedState = baseUnit.state;
            }
        }
        else
        {
            // Client Proxy: Interpolate position from Host state
            transform.position = Vector3.Lerp(transform.position, syncedPosition, Time.deltaTime * 10f);
        }
    }

    public void ApplyDamageAuthoritative(int damage)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            Debug.LogWarning("[NetworkedUnit] Only Host Authority can apply damage!");
            return;
        }

        if (baseUnit != null)
        {
            baseUnit.TakeDamage(damage);
            syncedHealth = baseUnit.currentHealth;
        }
    }
}
