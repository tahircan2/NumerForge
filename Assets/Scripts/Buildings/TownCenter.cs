using UnityEngine;
using RTS.Core;
using RTS.Units;

namespace RTS.Buildings
{
    public class TownCenter : Building
    {
        public GameObject workerPrefab;

        protected override void Start()
        {
            buildingType = BuildingType.TownCenter;
            maxHealth = 1000;
            currentHealth = 1000;
            base.Start();
        }

        public bool TrainWorker()
        {
            ResourceCost workerCost = new ResourceCost(50, 0, 0); // 50 Food
            return QueueUnit(UnitType.Worker, workerCost, 5.0f);
        }

        protected override void SpawnUnit(UnitType type)
        {
            Vector3 spawnPos = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.forward * 2.5f;

            if (workerPrefab != null)
            {
                GameObject obj = Instantiate(workerPrefab, spawnPos, Quaternion.identity);
                WorkerUnit worker = obj.GetComponent<WorkerUnit>();
                if (worker != null)
                {
                    worker.teamId = teamId;
                }
            }
            else
            {
                // Fallback primitive spawn if no prefab assigned
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                cube.transform.position = spawnPos;
                WorkerUnit worker = cube.AddComponent<WorkerUnit>();
                worker.teamId = teamId;
            }

            Debug.Log($"[TownCenter] Trained worker for {teamId}");
        }
    }
}
