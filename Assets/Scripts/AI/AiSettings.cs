using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Host AI settings (A5): model and OpenAI key from Ayarlar → Yapay Zekâ. Never networked.
/// Security boundary: the key lives only in this user's profile (persistentDataPath), never in the repo, PlayerPrefs,
/// logs or Photon; it reaches the AI service only as an environment variable of the process the game starts.
/// Trade-off: the file is plain text in the user profile (no DPAPI in Unity's .NET profile), like a .env file.
/// </summary>
public static class AiSettings
{
    public const string Provider = "OpenAI";
    private const string ModelPref = "set.ai.model";
    private static string KeyPath => Path.Combine(Application.persistentDataPath, "ai_key.txt");

    public static event Action Changed;

    /// <summary>Empty = the service's own default (OPENAI_MODEL in .env, else agent_runner's default).</summary>
    public static string Model
    {
        get => PlayerPrefs.GetString(ModelPref, "").Trim();
        set { PlayerPrefs.SetString(ModelPref, (value ?? "").Trim()); PlayerPrefs.Save(); Changed?.Invoke(); }
    }

    public static string ApiKey
    {
        get
        {
            try { return File.Exists(KeyPath) ? File.ReadAllText(KeyPath).Trim() : ""; }
            catch (Exception) { return ""; }
        }
    }

    public static bool HasKey => ApiKey.Length > 0;

    public static void SetApiKey(string key)
    {
        key = (key ?? "").Trim();
        try
        {
            if (key.Length == 0) { if (File.Exists(KeyPath)) File.Delete(KeyPath); }
            else File.WriteAllText(KeyPath, key);
        }
        catch (Exception e) { Debug.LogWarning($"[AiSettings] Key file not written: {e.GetType().Name}"); }
        Changed?.Invoke();
    }

    /// <summary>"sk-…abcd" — the only form of the key any UI shows.</summary>
    public static string MaskedKey
    {
        get
        {
            string k = ApiKey;
            if (k.Length == 0) return "";
            return k.Length <= 8 ? "••••" : k.Substring(0, 3) + "…" + k.Substring(k.Length - 4);
        }
    }
}
