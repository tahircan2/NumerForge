using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Quick access 1: the global N and Space keys yield to a rebound command slot, and the new texts exist in both languages.</summary>
public static class QuickAccessChecks
{
    [MenuItem("NumerForge/Checks/Quick access")]
    public static void Run()
    {
        Check(GameSettings.IsCommandKey(GameSettings.CommandKey(Key.Z)), "the Stop slot's key is a command key");
        bool nBound = false, spaceBound = false;
        foreach (var k in GameSettings.CommandDefaults)
        {
            nBound |= GameSettings.CommandKey(k) == Key.N;
            spaceBound |= GameSettings.CommandKey(k) == Key.Space;
        }
        Check(GameSettings.IsCommandKey(Key.N) == nBound, "N is global only while no command slot uses it");
        Check(GameSettings.IsCommandKey(Key.Space) == spaceBound, "Space is global only while no command slot uses it");

        int language = GameSettings.Language;
        try
        {
            for (int l = 0; l < 2; l++)
            {
                GameSettings.Language = l;
                Check(UiText.Format("quick.idle.workers", 3).Contains("3"), "idle worker chip shows the count");
                Check(UiText.Format("quick.idle.producers", 2).Contains("2"), "idle production chip shows the count");
                foreach (var key in new[] { "feedback.focus.workers", "feedback.builder", "feedback.builder.none",
                    "quick.idle.workers.tip", "quick.idle.producers.tip", "quick.event.jump" })
                    Check(!string.IsNullOrWhiteSpace(UiText.Format(key, 1)), key + " has text");
                Check(UiText.Format("help.controls").Contains("Space") && UiText.Format("help.controls").Contains("N "), "controls card lists N and Space");
            }
        }
        finally { GameSettings.Language = language; }
        Debug.Log("[QuickAccessChecks] PASS");
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new System.Exception("[QuickAccessChecks] FAIL: " + what);
    }
}
