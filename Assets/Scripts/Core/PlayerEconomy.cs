using System;
using UnityEngine;

namespace RTS.Core
{
    public class PlayerEconomy : MonoBehaviour
    {
        public static PlayerEconomy Instance { get; private set; }

        [Header("Starting Resources")]
        public int food = 200;
        public int wood = 200;
        public int gold = 100;

        [Header("Population (Age I Cap = 20)")]
        public int currentPopulation = 0;
        public int maxPopulation = 20; // Section 10: Age I cap = 20

        public event Action OnResourcesChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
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
}
