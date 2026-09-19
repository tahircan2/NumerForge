using System;
using UnityEngine;

public class NetworkedPlayerState : MonoBehaviour
{
    [Header("Identity")]
    public string playerId = "Player1";

    [Header("Networked Resource State")]
    public int food = 200;
    public int wood = 200;
    public int gold = 100;
    public int currentPopulation = 0;
    public int maxPopulation = 20; // Age I cap = 20, Age II cap = 30, Age III cap = 40
    public int currentAge = 1;

    public event Action OnStateChanged;

    public void SetAgeAuthoritative(int newAge, int newPopCap)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            Debug.LogWarning("[NetworkedPlayerState] Only Host Authority can change Age!");
            return;
        }

        currentAge = newAge;
        maxPopulation = newPopCap;
        OnStateChanged?.Invoke();
    }

    public bool ModifyResourcesAuthoritative(int dFood, int dWood, int dGold, int dPop)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
        {
            Debug.LogWarning("[NetworkedPlayerState] Only Host Authority can modify state!");
            return false;
        }

        if (food + dFood < 0 || wood + dWood < 0 || gold + dGold < 0) return false;
        if (currentPopulation + dPop > maxPopulation) return false;

        food += dFood;
        wood += dWood;
        gold += dGold;
        currentPopulation = Mathf.Max(0, currentPopulation + dPop);

        OnStateChanged?.Invoke();
        return true;
    }
}
