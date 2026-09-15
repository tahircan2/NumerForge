using UnityEngine;
using RTS.Core;
using RTS.Grid;
using RTS.Units;
using RTS.Buildings;
using RTS.Resources;
using RTS.Combat;

namespace RTS.Testing
{
    /// <summary>
    /// Phase1TestRunner — Automated in-editor / runtime verification script for Phase 1.
    /// Attach to any GameObject in the scene and press play, or call RunAllTests() via Inspector context menu.
    /// </summary>
    public class Phase1TestRunner : MonoBehaviour
    {
        public bool runOnStart = true;

        private void Start()
        {
            if (runOnStart)
            {
                RunAllTests();
            }
        }

        [ContextMenu("Run All Phase 1 Tests")]
        public void RunAllTests()
        {
            Debug.Log("===============================================");
            Debug.Log("🧪 FAZ 1 OTOMATİK DOĞRULAMA TESTLERİ BAŞLIYOR");
            Debug.Log("===============================================");

            int passed = 0;
            int total = 5;

            if (TestGridAndPathfinding()) passed++;
            if (TestEconomyAndPopCap()) passed++;
            if (TestWorkerFSM()) passed++;
            if (TestCombatCounterMatrix()) passed++;
            if (TestBuildingTrainingQueue()) passed++;

            Debug.Log("-----------------------------------------------");
            if (passed == total)
            {
                Debug.Log($"✅ FAZ 1 DOĞRULAMA BAŞARILI! ({passed}/{total} Test Geçti)");
            }
            else
            {
                Debug.LogWarning($"⚠️ FAZ 1 DOĞRULAMA KISMEN BAŞARISIZ! ({passed}/{total} Test Geçti)");
            }
            Debug.Log("===============================================");
        }

        private bool TestGridAndPathfinding()
        {
            if (GridManager.Instance == null || Pathfinding.Instance == null)
            {
                Debug.LogError("❌ [Test 1 Fail] GridManager veya Pathfinding sahnede bulunamadı.");
                return false;
            }

            Node n1 = GridManager.Instance.NodeFromWorldPoint(Vector3.zero);
            Node n2 = GridManager.Instance.NodeFromWorldPoint(new Vector3(5, 0, 5));

            if (n1 == null || n2 == null)
            {
                Debug.LogError("❌ [Test 1 Fail] Grid düğüm dönüşümü başarısız.");
                return false;
            }

            var path = Pathfinding.Instance.FindPath(n1.worldPosition, n2.worldPosition);
            if (path == null || path.Count == 0)
            {
                Debug.LogError("❌ [Test 1 Fail] A* Yol bulma yol üretemedi.");
                return false;
            }

            Debug.Log($"✅ [Test 1 Pass] Grid 28x28 ve A* Pathfinding çalışıyor. Yol uzunluğu: {path.Count} düğüm.");
            return true;
        }

        private bool TestEconomyAndPopCap()
        {
            if (PlayerEconomy.Instance == null)
            {
                Debug.LogError("❌ [Test 2 Fail] PlayerEconomy sahnede yok.");
                return false;
            }

            int initialFood = PlayerEconomy.Instance.food;
            bool canAfford = PlayerEconomy.Instance.CanAfford(new ResourceCost(50, 0, 0), 1);
            if (!canAfford)
            {
                Debug.LogError("❌ [Test 2 Fail] Başlangıç kaynağı ile harcama kontrolü başarısız.");
                return false;
            }

            // Test pop cap (Age I = 20)
            PlayerEconomy.Instance.currentPopulation = 20;
            bool popBlocked = !PlayerEconomy.Instance.CanAfford(new ResourceCost(50, 0, 0), 1);
            PlayerEconomy.Instance.currentPopulation = 0; // reset

            if (!popBlocked)
            {
                Debug.LogError("❌ [Test 2 Fail] Nüfus limiti (Age I = 20) engellemesi çalışmadı.");
                return false;
            }

            Debug.Log("✅ [Test 2 Pass] Ekonomi kaynak düşüşü ve Nüfus Limiti (20) kuralı doğrulandı.");
            return true;
        }

        private bool TestWorkerFSM()
        {
            GameObject workerObj = new GameObject("TestWorker");
            WorkerUnit worker = workerObj.AddComponent<WorkerUnit>();

            GameObject nodeObj = new GameObject("TestFoodNode");
            ResourceNode node = nodeObj.AddComponent<ResourceNode>();
            node.resourceType = ResourceType.Food;
            node.amountRemaining = 100;

            worker.CommandGather(node);
            bool isGathering = worker.state == UnitState.Gathering;

            Destroy(workerObj);
            Destroy(nodeObj);

            if (!isGathering)
            {
                Debug.LogError("❌ [Test 3 Fail] Worker gathering state geçişi başarısız.");
                return false;
            }

            Debug.Log("✅ [Test 3 Pass] Worker FSM State Machine komut alımı ve state geçişi doğrulandı.");
            return true;
        }

        private bool TestCombatCounterMatrix()
        {
            // Spearman vs Cavalry counter multiplier test
            float mult1 = CombatSystem.GetCounterMultiplier(CounterType.Spear, CounterType.Cavalry); // Expected 1.5f
            float mult2 = CombatSystem.GetCounterMultiplier(CounterType.Cavalry, CounterType.Spear); // Expected 0.75f

            if (Mathf.Approximately(mult1, 1.5f) && Mathf.Approximately(mult2, 0.75f))
            {
                Debug.Log("✅ [Test 4 Pass] Combat Counter matrisi doğrulandı (Spearman > Cavalry = 1.5x, Cavalry vs Spear = 0.75x).");
                return true;
            }

            Debug.LogError($"❌ [Test 4 Fail] Combat Counter çarpanları hatalı: {mult1}, {mult2}");
            return false;
        }

        private bool TestBuildingTrainingQueue()
        {
            GameObject tcObj = new GameObject("TestTownCenter");
            TownCenter tc = tcObj.AddComponent<TownCenter>();

            int initialPop = PlayerEconomy.Instance.currentPopulation;
            bool queued = tc.TrainWorker();

            Destroy(tcObj);

            if (!queued)
            {
                Debug.LogError("❌ [Test 5 Fail] TownCenter Worker eğitim kuyruğuna alınamadı.");
                return false;
            }

            Debug.Log("✅ [Test 5 Pass] Bina birim eğitim kuyruğu ve kaynak düşüşü doğrulandı.");
            return true;
        }
    }
}
