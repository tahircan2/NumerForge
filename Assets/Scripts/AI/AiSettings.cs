using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Host AI settings (A5): provider, model and key from Ayarlar → Yapay Zekâ. Never networked.
/// LLM-LAYA-TOGGLE B3: key file and model preference per provider; OpenAI keeps ai_key.txt / set.ai.model.
/// Security boundary: the key lives only in this user's profile (persistentDataPath), never in the repo, PlayerPrefs,
/// logs or Photon; it reaches the AI service only as an environment variable of the process the game starts.
/// Trade-off: the file is plain text in the user profile (no DPAPI in Unity's .NET profile), like a .env file.
/// </summary>
public static class AiSettings
{
    /// <summary>Same order as the gateway's allowlist (agent_runner.DEV_PROVIDERS); the first is the default.</summary>
    public static readonly string[] Providers = { "OpenAI", "Mistral", "Gemini", "Evren" };
    private const string ProviderPref = "set.ai.provider";

    public static string Provider
    {
        get
        {
            string p = PlayerPrefs.GetString(ProviderPref, Providers[0]);
            return Array.IndexOf(Providers, p) >= 0 ? p : Providers[0];
        }
        set
        {
            if (Array.IndexOf(Providers, value) < 0) return;
            PlayerPrefs.SetString(ProviderPref, value); PlayerPrefs.Save(); Changed?.Invoke();
        }
    }

    /// <summary>A zero-price provider: the in-game budget counter cannot see what its account bills.</summary>
    public static bool IsFree => Provider != Providers[0];
    public static string KeyEnv(string provider) => provider.ToUpperInvariant() + "_API_KEY";
    private static string ModelPref => IsFree ? "set.ai.model." + Provider.ToLowerInvariant() : "set.ai.model";
    private static string KeyPath => KeyPathFor(Provider);
    private static string KeyPathFor(string provider) => Path.Combine(Application.persistentDataPath,
        provider != Providers[0] ? $"ai_key_{provider.ToLowerInvariant()}.txt" : "ai_key.txt");

    /// <summary>The free provider an AI_DEV_PROVIDER value names (canonical case), or null for OpenAI/unknown.</summary>
    public static string FreeProviderNamed(string env)
    {
        string p = Array.Find(Providers, x => string.Equals(x, (env ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        return p == Providers[0] ? null : p;
    }

    public static string ApiKeyFor(string provider)
    {
        try { string path = KeyPathFor(provider); return File.Exists(path) ? File.ReadAllText(path).Trim() : ""; }
        catch (Exception) { return ""; }
    }

    public static event Action Changed;

    /// <summary>Empty = the service's own default (OPENAI_MODEL in .env, else agent_runner's default).</summary>
    public static string Model
    {
        get => PlayerPrefs.GetString(ModelPref, "").Trim();
        set { PlayerPrefs.SetString(ModelPref, (value ?? "").Trim()); PlayerPrefs.Save(); Changed?.Invoke(); }
    }

    public static string ApiKey => ApiKeyFor(Provider);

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
