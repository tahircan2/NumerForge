using UnityEngine;
using RTS.Core;
using RTS.Units;

namespace RTS.Buildings
{
    public class ArcheryRange : Building
    {
        public GameObject archerPrefab;

        protected override void Start()
        {
            buildingType = BuildingType.ArcheryRange;
            maxHealth = 500;
            currentHealth = 500;
            cost = new ResourceCost(0, 150, 0); // 150 Wood
            base.Start();
        }

        public bool TrainArcher()
        {
            ResourceCost cost = new ResourceCost(50, 40, 0); // 50 Food, 40 Wood
            return QueueUnit(UnitType.Archer, cost, 7.0f);
        }

        protected override void SpawnUnit(UnitType type)
        {
            Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.5f;

            if (archerPrefab != null)
            {
                GameObject obj = Instantiate(archerPrefab, spawnPos, Quaternion.identity);
                Unit unit = obj.GetComponent<Unit>();
                if (unit != null)
                {
                    unit.teamId = teamId;
                    unit.unitType = UnitType.Archer;
                    unit.counterType = CounterType.Ranged;
                }
            }
            else
            {
                GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                capsule.transform.position = spawnPos;
                Unit unit = capsule.AddComponent<Unit>();
                unit.teamId = teamId;
                unit.unitType = UnitType.Archer;
                unit.counterType = CounterType.Ranged;
            }

            Debug.Log($"[ArcheryRange] Trained Archer for {teamId}");
        }
    }
}
