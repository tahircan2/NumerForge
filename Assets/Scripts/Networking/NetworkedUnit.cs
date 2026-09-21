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

    public Unit BaseUnit => baseUnit != null ? baseUnit : (baseUnit = GetComponent<Unit>());
    private Unit baseUnit;

    private void Awake()
    {
        baseUnit = GetComponent<Unit>();
        if (baseUnit != null && !string.IsNullOrEmpty(baseUnit.unitId))
        {
            networkUnitId = baseUnit.unitId;
        }
        else if (string.IsNullOrEmpty(networkUnitId))
        {
            networkUnitId = !string.IsNullOrEmpty(name) ? name : System.Guid.NewGuid().ToString();
        }
    }

    private void Start()
    {
        if (baseUnit != null)
        {
            if (!string.IsNullOrEmpty(baseUnit.unitId))
            {
                networkUnitId = baseUnit.unitId;
            }
            syncedHealth = baseUnit.currentHealth;
            syncedMaxHealth = baseUnit.maxHealth;
            ownerPlayerId = baseUnit.teamId;
            syncedPosition = transform.position;
        }
    }

    private void Update()
    {
        if (baseUnit != null)
        {
            syncedPosition = baseUnit.transform.position;
            syncedHealth = baseUnit.currentHealth;
            syncedState = baseUnit.state;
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
