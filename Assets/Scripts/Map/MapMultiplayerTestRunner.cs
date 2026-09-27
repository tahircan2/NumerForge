#if UNITY_EDITOR
using System;
using UnityEngine;

/// <summary>
/// Gate G6 Verification Test Runner.
/// Tests Host/Client independent generation, MapReadyAck handshake, hash equality,
/// MAP_HASH_MISMATCH detection, and late join rejection policy.
/// </summary>
public class MapMultiplayerTestRunner : MonoBehaviour
{
    public bool runOnStart = false;

    private void Start()
    {
        if (runOnStart)
        {
            RunAllTests();
        }
    }

    [ContextMenu("Run Gate G6 Tests")]
    public static bool RunAllTests()
    {
        Debug.Log("<b><color=#00FFAA>[MapMultiplayerTestRunner]</color> Starting Gate G6 Verification Tests...</b>");
        int passed = 0;
        int failed = 0;

        void Assert(bool condition, string testName)
        {
            if (condition)
            {
                passed++;
                Debug.Log($"<color=#00FF00>✔ PASS:</color> {testName}");
            }
            else
            {
                failed++;
                Debug.LogError($"<color=#FF0000>✘ FAIL:</color> {testName}");
            }
        }

        // 1. Host Generates Map
        var hostConfig = MatchMapConfig.CreateDefaultSmall1v1(777);
        var hostResult = MapGenerator.GenerateMap(hostConfig);
        Assert(hostResult.success && !string.IsNullOrEmpty(hostResult.context.Config.mapHash), "Host generated authoritative map and hash");
        string hostHash = hostResult.context.Config.mapHash;

        // 2. Client Receives Host Config and Generates Locally
        var clientAck = MapNetworkHandshake.ProcessHostConfigOnClient("Player2", hostResult.context.Config, out var clientContext);
        Assert(clientAck != null && clientAck.isReady, "Client locally generated map and reported isReady == true");
        Assert(clientAck.mapHash == hostHash, "Client mapHash equals Host mapHash (Bit-for-bit identical)");

        // 3. Host Verifies Client Ack
        bool hostAcceptsClient = MapNetworkHandshake.VerifyClientAck(clientAck, hostHash, out string failReason);
        Assert(hostAcceptsClient && string.IsNullOrEmpty(failReason), "Host verifies and accepts Client MapReadyAck");

        // 4. Section 71 - Hash Mismatch Protection
        var tamperedAck = new MapReadyAckPayload("Player2", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true);
        bool hostRejectsMismatch = !MapNetworkHandshake.VerifyClientAck(tamperedAck, hostHash, out string mismatchReason);
        Assert(hostRejectsMismatch && mismatchReason.Contains("MAP_HASH_MISMATCH"), "Host rejects mismatched mapHash with MAP_HASH_MISMATCH");

        // 5. Client Reports Generation Failure
        var failedAck = new MapReadyAckPayload("Player2", string.Empty, false, "CLIENT_GENERATION_FAILED");
        bool hostRejectsFailed = !MapNetworkHandshake.VerifyClientAck(failedAck, hostHash, out string failedReason);
        Assert(hostRejectsFailed && failedReason == "CLIENT_GENERATION_FAILED", "Host rejects unready client payload");

        // 6. Section 112 - Late Join Policy
        bool canJoinBeforeStart = MapNetworkHandshake.CanPlayerJoin(hostConfig, false, out string rej1);
        Assert(canJoinBeforeStart && string.IsNullOrEmpty(rej1), "Player can join before match is running");

        bool canJoinAfterStart = MapNetworkHandshake.CanPlayerJoin(hostConfig, true, out string rej2);
        Assert(!canJoinAfterStart && rej2 == "LATE_JOIN_DISABLED", "Late join after match starts is strictly rejected (LATE_JOIN_DISABLED)");

        Debug.Log($"<b><color=#00FFAA>[MapMultiplayerTestRunner]</color> Gate G6 Completed: {passed} PASSED, {failed} FAILED.</b>");
        return failed == 0;
    }
}
#endif
