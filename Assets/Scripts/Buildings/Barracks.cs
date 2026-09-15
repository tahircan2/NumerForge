using UnityEngine;
using RTS.Core;
using RTS.Units;

namespace RTS.Buildings
{
    public class Barracks : Building
    {
        public GameObject spearmanPrefab;

        protected override void Start()
        {
            buildingType = BuildingType.Barracks;
            maxHealth = 600;
            currentHealth = 600;
            cost = new ResourceCost(0, 150, 0); // 150 Wood
            base.Start();
        }

        public bool TrainSpearman()
        {
            ResourceCost cost = new ResourceCost(60, 20, 0); // 60 Food, 20 Wood
            return QueueUnit(UnitType.Spearman, cost, 6.0f);
        }

        protected override void SpawnUnit(UnitType type)
        {
            Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.5f;

            if (spearmanPrefab != null)
            {
                GameObject obj = Instantiate(spearmanPrefab, spawnPos, Quaternion.identity);
                Unit unit = obj.GetComponent<Unit>();
                if (unit != null)
                {
                    unit.teamId = teamId;
                    unit.unitType = UnitType.Spearman;
                    unit.counterType = CounterType.Spear;
                }
            }
            else
            {
                GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.transform.position = spawnPos;
                Unit unit = capsule.AddComponent<Unit>();
                unit.teamId = teamId;
                unit.unitType = UnitType.Spearman;
                unit.counterType = CounterType.Spear;
            }

            Debug.Log($"[Barracks] Trained Spearman for {teamId}");
        }
    }
}
