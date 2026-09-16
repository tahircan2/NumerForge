using System;
using UnityEngine;

public class PlayerEconomy : MonoBehaviour
{
    [Header("Starting Resources")]
    public int food = 200;
    public int wood = 200;
    public int gold = 100;
    public int numberEssence = 0;

    [Header("Population (Age I Cap = 20)")]
    public int currentPopulation = 0;
    public int maxPopulation = 20; // Section 10: Age I cap = 20

    private static PlayerEconomy _instance;
    public static PlayerEconomy Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindAnyObjectByType<PlayerEconomy>();
                if (_instance == null)
                {
                    GameObject go = new GameObject("PlayerEconomy_AutoCreated");
                    _instance = go.AddComponent<PlayerEconomy>();
                }
            }
            return _instance;
        }
        private set
        {
            _instance = value;
        }
    }

    public event Action OnResourcesChanged;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
    }

    public bool CanAfford(ResourceCost cost, int popCost = 0)
    {
        bool hasResources = food >= cost.food && wood >= cost.wood && gold >= cost.gold;
        bool hasPopCap = (currentPopulation + popCost) <= maxPopulation;
        return hasResources && hasPopCap;
    }

    public bool DeductResources(ResourceCost cost, int popCost = 0)
    {
        if (!CanAfford(cost, popCost)) return false;

        food -= cost.food;
        wood -= cost.wood;
        gold -= cost.gold;
        currentPopulation += popCost;

        OnResourcesChanged?.Invoke();
        return true;
    }

    public void AddResource(ResourceType type, int amount)
    {
        switch (type)
        {
            case ResourceType.Food: food += amount; break;
            case ResourceType.Wood: wood += amount; break;
            case ResourceType.Gold: gold += amount; break;
        }
        OnResourcesChanged?.Invoke();
    }

    public void ReleasePopulation(int popCost)
    {
        currentPopulation = Mathf.Max(0, currentPopulation - popCost);
        OnResourcesChanged?.Invoke();
    }
}
