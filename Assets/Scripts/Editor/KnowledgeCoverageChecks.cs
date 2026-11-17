#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class KnowledgeCoverageChecks
{
    [MenuItem("NumerForge/Checks/AI knowledge coverage")]
    public static void Run()
    {
        const int size = 10;
        var zones = new[]
        {
            new KnowledgeCoverage.Zone { id = "South", bounds = new RectInt(0, 0, 10, 5) },
            new KnowledgeCoverage.Zone { id = "North", bounds = new RectInt(0, 5, 10, 5) },
        };
        Func<int, int, bool> none = (x, y) => false, all = (x, y) => true, south = (x, y) => y < 5;
        var whole = new RectInt(0, 0, size, size);

        Check(KnowledgeCoverage.ExploredPercent(none, size, size, whole) == 0, "Nothing explored is 0%.");
        Check(KnowledgeCoverage.ExploredPercent(all, size, size, whole) == 100, "Everything explored is 100%.");
        Check(KnowledgeCoverage.ExploredPercent(south, size, size, whole) == 50, "Half the map is 50%.");
        Check(KnowledgeCoverage.ExploredPercent(all, size, size, new RectInt(8, 8, 10, 10)) == 100, "Areas are clipped to the map.");
        Check(KnowledgeCoverage.ExploredPercent(all, size, size, new RectInt(20, 20, 5, 5)) == 0, "An area off the map counts nothing.");

        var blind = Keys(none, zones, KnowledgeCoverage.EnemyBase.NeverSeen, false);
        Check(blind.SequenceEqual(new[] { "ai.unknown.base_never", "ai.unknown.no_enemy", "ai.unknown.zone" }),
            "Unseen base, no enemy in sight, then the least explored zone; never more than three.");
        var half = KnowledgeCoverage.Unknowns(south, size, size, zones, KnowledgeCoverage.EnemyBase.Remembered, true);
        Check(half.Count == 2 && half[0].key == "ai.unknown.base_stale" && half[1].key == "ai.unknown.zone"
            && (string)half[1].args[0] == "North" && (int)half[1].args[1] == 0, "A remembered base and only the unexplored zone.");
        var dated = KnowledgeCoverage.Unknowns(all, size, size, zones, KnowledgeCoverage.EnemyBase.Remembered, true, 200.7f);
        Check(dated.Count == 1 && dated[0].key == "ai.unknown.base_seen" && (int)dated[0].args[0] == 3 && (int)dated[0].args[1] == 20,
            "A base out of sight says how long ago it was seen (3 min 20 s).");
        Check(Keys(all, zones, KnowledgeCoverage.EnemyBase.Visible, true).Length == 0, "Full sight has no unknowns.");
        Check(Keys(all, null, KnowledgeCoverage.EnemyBase.Visible, false).SequenceEqual(new[] { "ai.unknown.no_enemy" }),
            "No zones on the map is not an error.");

        foreach (var key in new[] { "ai.coverage", "ai.unknowns", "ai.unknown.base_never", "ai.unknown.base_stale",
                                    "ai.unknown.base_seen", "ai.unknown.no_enemy", "ai.unknown.zone", "ai.place.resource", "ai.place.enemy",
                                    "ai.place.open", "ai.cost.move" })
            Check(!string.IsNullOrEmpty(UiText.Format(key, "x", 1)), "Catalog has " + key + ".");
        Check(!UiText.Format("ai.unknown.base_never").Contains("Town Center") && !UiText.Format("ai.unknown.base_never").Contains("Kent"),
            "Any enemy building counts as scouted, so the line no longer names the Town Center.");
        Check(KnowledgeCoverage.Line("Player1") == "" || !Application.isPlaying, "No fog grid outside a match gives no line.");
        // Paket A: the basis line carries the cited facts, never a tool name; nothing cited gives no line.
        var cited = new AgentGatewayResponse { model = "m", latency_ms = 900f };
        Check(AiCommanderPanel.BasisLine(cited) == "", "An answer that cites nothing shows no basis line.");
        cited.evidence.Add(new EvidenceItem { tool = "get_player_resources", fact = "Wood 40" });
        string basis = AiCommanderPanel.BasisLine(cited);
        Check(basis.EndsWith("Wood 40") && !basis.Contains("get_") && !basis.Contains("m ·"), "Basis line is the fact alone: " + basis);
        Debug.Log("AI knowledge coverage checks passed.");
    }

    private static string[] Keys(Func<int, int, bool> explored, IEnumerable<KnowledgeCoverage.Zone> zones,
        KnowledgeCoverage.EnemyBase enemyBase, bool enemyUnit) =>
        KnowledgeCoverage.Unknowns(explored, 10, 10, zones, enemyBase, enemyUnit).Select(l => l.key).ToArray();

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("AI knowledge coverage: " + what);
    }
}
#endif
