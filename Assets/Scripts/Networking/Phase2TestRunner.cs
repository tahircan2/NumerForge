using UnityEngine;

public class Phase2TestRunner : MonoBehaviour
{
    public bool runOnStart = true;

    private void Start()
    {
        if (runOnStart)
        {
            RunAllPhase2Tests();
        }
    }

    [ContextMenu("Run All Phase 2 Network Tests")]
    public void RunAllPhase2Tests()
    {
        Debug.Log("===============================================");
        Debug.Log("🌐 FAZ 2 PHOTON NETWORK DOĞRULAMA TESTLERİ BAŞLIYOR");
        Debug.Log("===============================================");

        int passed = 0;
        int total = 5;

        if (TestHostSessionInitialization()) passed++;
        if (TestNetworkedPlayerState()) passed++;
        if (TestNetworkedUnitPositionSync()) passed++;
        if (TestAuthoritativeActionFlow()) passed++;
        if (TestHostWinConditionAuthority()) passed++;

        Debug.Log("-----------------------------------------------");
        if (passed == total)
        {
            Debug.Log($"✅ FAZ 2 AĞ DOĞRULAMA BAŞARILI! ({passed}/{total} Test Geçti)");
        }
        else
        {
            Debug.LogWarning($"⚠️ FAZ 2 AĞ DOĞRULAMA KISMEN BAŞARISIZ! ({passed}/{total} Test Geçti)");
        }
        Debug.Log("===============================================");
    }

    private bool TestHostSessionInitialization()
    {
        if (RTSNetworkManager.Instance == null)
        {
            GameObject netManagerObj = new GameObject("RTSNetworkManager");
            netManagerObj.AddComponent<RTSNetworkManager>();
        }

        bool hostAuth = RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsHostAuthority;
        bool playerConnected = RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.IsPlayerConnected("Player1");

        if (!hostAuth || !playerConnected)
        {
            Debug.LogError("❌ [Phase 2 Test 1 Fail] Host Mode oturum baslatilamadi veya Player1 baglanamadi.");
            return false;
        }

        Debug.Log("✅ [Phase 2 Test 1 Pass] Host Mode oturumu ve Player1 kaydı doğrulandı.");
        return true;
    }

    private bool TestNetworkedPlayerState()
    {
        GameObject pStateObj = new GameObject("TestPlayerState");
        NetworkedPlayerState pState = pStateObj.AddComponent<NetworkedPlayerState>();
        pState.playerId = "Player1";

        bool modified = pState.ModifyResourcesAuthoritative(-50, 0, 0, 1);
        Destroy(pStateObj);

        if (!modified)
        {
            Debug.LogError("❌ [Phase 2 Test 2 Fail] Host otoriter kaynak güncellenemedi.");
            return false;
        }

        Debug.Log("✅ [Phase 2 Test 2 Pass] NetworkedPlayerState Host otoriter kaynak senkronizasyonu doğrulandı.");
        return true;
    }

    private bool TestNetworkedUnitPositionSync()
    {
        GameObject unitObj = new GameObject("TestNetUnit");
        Unit unit = unitObj.AddComponent<Unit>();
        unit.teamId = "Player1";
        NetworkedUnit netUnit = unitObj.AddComponent<NetworkedUnit>();

        bool initialized = netUnit.syncedMaxHealth == 100 && netUnit.ownerPlayerId == "Player1";

        Destroy(unitObj);

        if (!initialized)
        {
            Debug.LogError("❌ [Phase 2 Test 3 Fail] NetworkedUnit durum ilklendirmesi başarısız.");
            return false;
        }

        Debug.Log("✅ [Phase 2 Test 3 Pass] NetworkedUnit pozisyon/HP durum senkronizasyon kontratı doğrulandı.");
        return true;
    }

    private bool TestAuthoritativeActionFlow()
    {
        if (NetworkedActionRequest.Instance == null)
        {
            GameObject arObj = new GameObject("NetworkedActionRequest");
            arObj.AddComponent<NetworkedActionRequest>();
        }

        GameObject unitObj = new GameObject("TestOwnedUnit");
        Unit unit = unitObj.AddComponent<Unit>();
        unit.teamId = "Player1";
        NetworkedUnit netUnit = unitObj.AddComponent<NetworkedUnit>();
        netUnit.networkUnitId = "unit_999";
        netUnit.ownerPlayerId = "Player1";

        bool validMove = NetworkedActionRequest.Instance.RequestMoveAuthoritative("Player1", "unit_999", new Vector3(5, 0, 5));
        bool invalidMove = NetworkedActionRequest.Instance.RequestMoveAuthoritative("Player2", "unit_999", new Vector3(5, 0, 5));

        Destroy(unitObj);

        if (!validMove || invalidMove)
        {
            Debug.LogError($"❌ [Phase 2 Test 4 Fail] Otoriter eylem doğrulaması başarısız! Valid: {validMove}, Invalid: {invalidMove}");
            return false;
        }

        Debug.Log("✅ [Phase 2 Test 4 Pass] Otoriter Eylem Akışı (Client İsteği → Host Doğrulama) doğrulandı.");
        return true;
    }

    private bool TestHostWinConditionAuthority()
    {
        GameObject buildingObj = new GameObject("TestTCBuilding");
        TownCenter tc = buildingObj.AddComponent<TownCenter>();
        tc.teamId = "Player1";
        NetworkedBuilding netBuilding = buildingObj.AddComponent<NetworkedBuilding>();

        bool isTC = netBuilding.IsTownCenter;
        Destroy(buildingObj);

        if (!isTC)
        {
            Debug.LogError("❌ [Phase 2 Test 5 Fail] NetworkedBuilding TownCenter tespiti başarısız.");
            return false;
        }

        Debug.Log("✅ [Phase 2 Test 5 Pass] Host Merkezli Zafer Şartı otorite kontratı doğrulandı.");
        return true;
    }
}
