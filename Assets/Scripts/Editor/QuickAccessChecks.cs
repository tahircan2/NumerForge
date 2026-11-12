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
        var pu = new[] { (UnitType.Spearman, new[] { "Mızrakçı", "Spearman" }), (UnitType.Worker, new[] { "İşçi", "Worker" }) };
        var pb = new[] { (BuildingType.Barracks, new[] { "Kışla", "Barracks" }), (BuildingType.House, new[] { "Ev", "House" }) };
        var i1 = CommandPalette.Parse("3 miz", pu, pb);
        Check(i1.kind == CommandPalette.Kind.Train && i1.unit == UnitType.Spearman && i1.count == 3, "palette: '3 miz' trains 3 Spearmen");
        var i2 = CommandPalette.Parse("kış", pu, pb);
        Check(i2.kind == CommandPalette.Kind.Build && i2.building == BuildingType.Barracks, "palette: 'kış' builds a Barracks");
        var i3 = CommandPalette.Parse("odun", pu, pb);
        Check(i3.kind == CommandPalette.Kind.Gather && i3.resource == ResourceType.Wood, "palette: 'odun' gathers wood");
        var pt = new[] { ("bronze_age", new[] { "Tunç Çağı", "Bronze Age" }) };
        var i4 = CommandPalette.Parse("tunc", pu, pb, pt);
        Check(i4.kind == CommandPalette.Kind.Research && i4.tech == "bronze_age", "palette: 'tunc' researches the Bronze Age");
        Check(CommandPalette.Parse("what is the enemy doing", pu, pb).kind == CommandPalette.Kind.None, "palette: a question falls through to the AI Commander");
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
                    "quick.idle.workers.tip", "quick.idle.producers.tip", "feedback.quick.train", "feedback.quick.none", "quick.cards.tip", "palette.hint", "feedback.palette.none" })
                    Check(!string.IsNullOrWhiteSpace(UiText.Format(key, 1, 1)), key + " has text");
                // O4: every plain command explains itself; matchups come from units.json
                foreach (var tip in new[] { "Stop", "Attack", "Hold", "Stop Order", "Stop All", "Attack Hostile", "Charge Hostiles",
                    "Hold Ground", "Release Ground", "Gather Nearest", "Harvest Obelisk", "Drop Load", "Drop Off", "Caster",
                    "Select Workers", "Forecast" })
                    Check(!string.IsNullOrWhiteSpace(UiText.Optional("tip." + tip)), "tip." + tip + " has text");
                Check(UiText.Optional("tip.no such button") == null, "a missing tip is null, not an exception");
                string spear = AoEHUDManager.Matchups(UnitType.Spearman);
                Check(spear.Contains(UiText.Translate("Cavalry")) && spear.Contains(UiText.Translate("Archer")), "Spearman matchups name Cavalry and Archer: " + spear);
                Check(!AoEHUDManager.Matchups(UnitType.Worker).Contains(UiText.Format("unit.good", "")), "a Worker counters nothing, so it lists only what it is weak against");
                Check(AoEHUDManager.Matchups(UnitType.Siege).Contains(UiText.Translate("Buildings")) && (l == 1 || !AoEHUDManager.Matchups(UnitType.Siege).Contains("Buildings")),
                    "Siege target is translated");
                Check(l == 0 || UiText.Translate("Hold") != "Hold", "the worker's Hold button is translated");
                Check(UiText.Format("help.controls").Contains("Space") && UiText.Format("help.controls").Contains("N ") && UiText.Format("help.controls").Contains("M "), "controls card lists N, M and Space");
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
