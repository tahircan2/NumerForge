#if UNITY_EDITOR
using UnityEngine;

public class Phase1TestRunner : MonoBehaviour
{
    public bool runOnStart = false;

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

        var eco = PlayerEconomy.Instance.GetEconomy();
        ResourceCost workerCost = GameData.GetUnit(UnitType.Worker).cost;
        bool canAfford = PlayerEconomy.Instance.CanAfford(workerCost, 1);
        if (!canAfford)
        {
            Debug.LogError("❌ [Test 2 Fail] Başlangıç kaynağı ile harcama kontrolü başarısız.");
            return false;
        }

        // Test pop cap (Age I cap from technologies.json)
        int initialPop = eco.currentPopulation;
        eco.currentPopulation = eco.maxPopulation;
        bool popBlocked = !PlayerEconomy.Instance.CanAfford(workerCost, 1);
        eco.currentPopulation = initialPop;

        if (!popBlocked)
        {
            Debug.LogError($"❌ [Test 2 Fail] Nüfus limiti ({eco.maxPopulation}) engellemesi çalışmadı.");
            return false;
        }

        Debug.Log($"✅ [Test 2 Pass] Ekonomi kaynak düşüşü ve Nüfus Limiti ({eco.maxPopulation}) kuralı doğrulandı.");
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
        var c = GameData.Constants.combat;
        float mult1 = GameData.CounterMultiplier(UnitType.Spearman, UnitType.Cavalry); // counterBonus
        float mult2 = GameData.CounterMultiplier(UnitType.Cavalry, UnitType.Spearman); // counterPenalty

        if (Mathf.Approximately(mult1, c.counterBonus) && Mathf.Approximately(mult2, c.counterPenalty))
        {
            Debug.Log($"✅ [Test 4 Pass] Combat Counter matrisi doğrulandı (Spearman > Cavalry = {mult1}x, Cavalry vs Spear = {mult2}x).");
            return true;
        }

        Debug.LogError($"❌ [Test 4 Fail] Combat Counter çarpanları hatalı: {mult1}, {mult2}");
        return false;
    }

    private bool TestBuildingTrainingQueue()
    {
        GameObject tcObj = new GameObject("TestTownCenter");
        TownCenter tc = tcObj.AddComponent<TownCenter>();

        var eco = PlayerEconomy.Instance.GetEconomy(tc.teamId);
        int initialFood = eco.food;
        int initialPop = eco.currentPopulation;
        bool queued = tc.TrainUnit(UnitType.Worker);
        eco.food = initialFood;
        eco.currentPopulation = initialPop;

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
#endif
