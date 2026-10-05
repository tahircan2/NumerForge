#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;

public static class GameDataCompatibilityChecks
{
    [MenuItem("NumerForge/Checks/Gameplay data compatibility")]
    public static void Run()
    {
        var hash = typeof(GameData).GetMethod("HashContent", BindingFlags.NonPublic | BindingFlags.Static);
        string Hash(params string[] files) => (string)hash.Invoke(null, new object[] { files });
        void Check(bool condition, string name) { if (!condition) throw new Exception(name); }
        Check(Hash("a\r\nb", "c") == Hash("\uFEFFa\nb", "c"), "Line-ending/BOM parity");
        Check(Hash("ab", "c") != Hash("a", "bc"), "File boundaries matter");
        var config = MatchMapConfig.CreateDefaultSmall1v1(777);
        Check(config.gameDataVersion == GameData.ContentFingerprint, "Real content captured");
        Check(config.Clone().gameDataVersion == config.gameDataVersion, "Clone preserves content version");
        var generated = MapGenerator.GenerateMap(config);
        Check(generated.success, "Host generation");
        var ack = MapNetworkHandshake.ProcessHostConfigOnClient("Player2", generated.context.Config, out var context);
        Check(ack.isReady && MapNetworkHandshake.VerifyClientAck(ack, generated.context.Config.mapHash, out _), "Identical data accepted");
        var files = new string[GameData.FileNames.Length + 1];
        for (int i = 0; i < GameData.FileNames.Length; i++) files[i] = GameData.ReadRawJson(GameData.FileNames[i]);
        files[GameData.FileNames.Length] = GameData.ReadRawJson(GameData.BotFolder, GameData.BotProfilesFile);
        foreach (int index in new[] { 0, 3 })
        {
            var changed = (string[])files.Clone();
            changed[index] += " "; // Any changed content, even a formatting-only change, fails closed.
            var incompatible = generated.context.Config.Clone();
            incompatible.gameDataVersion = Hash(changed);
            var rejected = MapNetworkHandshake.ProcessHostConfigOnClient("Player2", incompatible, out var rejectedContext);
            Check(!rejected.isReady && rejectedContext == null && rejected.clientError.StartsWith("VERSION_MISMATCH_GAMEDATA"), "Changed content rejected before generation");
        }
        config.gameDataVersion = MatchMapConfig.CURRENT_GAME_DATA_VERSION;
        Check(!MapNetworkHandshake.ProcessHostConfigOnClient("Player2", config, out _).isReady, "Legacy build rejected");
        UnityEngine.Debug.Log("[GameDataCompatibilityChecks] PASS");
    }
}
#endif
