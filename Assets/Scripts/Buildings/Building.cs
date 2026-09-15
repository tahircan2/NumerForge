using System;
using System.Collections.Generic;
using UnityEngine;
using RTS.Core;
using RTS.Units;

namespace RTS.Buildings
{
    public class Building : MonoBehaviour
    {
        [Header("Building Identity")]
        public string buildingId;
        public string teamId = "Player1";
        public BuildingType buildingType = BuildingType.TownCenter;

        [Header("Stats (Section 8.2 Data Contract)")]
        public int maxHealth = 500;
        public int currentHealth = 500;
        public int armor = 5;
        public ResourceCost cost = new ResourceCost(0, 150, 0);

        [Header("Spawn Settings")]
        public Transform spawnPoint;

        protected Queue<UnitType> buildQueue = new Queue<UnitType>();
        protected float buildTimer;
        protected bool isTraining;

        public bool IsDestroyed => currentHealth <= 0;
        public event Action<Building> OnBuildingDestroyed;

        protected virtual void Start()
        {
            if (string.IsNullOrEmpty(buildingId))
                buildingId = System.Guid.NewGuid().ToString();
            currentHealth = maxHealth;
        }

        protected virtual void Update()
        {
            if (IsDestroyed) return;
            ProcessTrainingQueue();
        }

        protected virtual void ProcessTrainingQueue()
        {
            if (buildQueue.Count == 0) return;

            buildTimer -= Time.deltaTime;
            if (buildTimer <= 0)
            {
                UnitType unitToSpawn = buildQueue.Dequeue();
                SpawnUnit(unitToSpawn);

                if (buildQueue.Count > 0)
                {
                    buildTimer = GetUnitTrainTime(buildQueue.Peek());
                }
                else
                {
                    isTraining = false;
                }
            }
        }

        public virtual bool QueueUnit(UnitType type, ResourceCost unitCost, float trainTime)
        {
            if (!PlayerEconomy.Instance.CanAfford(unitCost, 1)) return false;

            if (PlayerEconomy.Instance.DeductResources(unitCost, 1))
            {
                buildQueue.Enqueue(type);
                if (!isTraining)
                {
                    isTraining = true;
                    buildTimer = trainTime;
                }
                return true;
            }

            return false;
        }

        protected virtual float GetUnitTrainTime(UnitType type) => 5.0f;

        protected virtual void SpawnUnit(UnitType type)
        {
            Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2f;
            Debug.Log($"[Building] Spawned {type} at {spawnPos}");
        }

        public virtual void TakeDamage(int damage)
        {
            currentHealth -= damage;
            if (currentHealth <= 0)
            {
                currentHealth = 0;
                DestroyBuilding();
            }
        }

        protected virtual void DestroyBuilding()
        {
            OnBuildingDestroyed?.Invoke(this);
            Destroy(gameObject, 0.2f);
        }
    }
}
