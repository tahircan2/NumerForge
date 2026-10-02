#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>
/// Copies ai/rag/knowledge/*.json and ai/bot/bot_profiles.json into Assets/Resources/GameData for the duration of a player build,
/// then deletes the copies, so the knowledge folder stays the only checked-in source (AGENTS.md §1).
/// </summary>
public class GameDataBuildStep : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    private const string TargetFolder = "Assets/Resources/" + GameData.ResourcesFolder;

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        Directory.CreateDirectory(TargetFolder);
        foreach (string file in GameData.FileNames)
        {
            File.WriteAllText(Path.Combine(TargetFolder, file + ".json"), GameData.ReadRawJson(file));
        }
        File.WriteAllText(Path.Combine(TargetFolder, GameData.BotProfilesFile + ".json"), GameData.ReadRawJson(GameData.BotFolder, GameData.BotProfilesFile));
        AssetDatabase.Refresh();
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        AssetDatabase.DeleteAsset(TargetFolder);
    }
}
#endif
