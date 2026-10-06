#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public static class VisualBenchmarkChecks
{
    public static void Run()
    {
        var data = new List<double>(); for (int i = 100; i > 0; i--) data.Add(i);
        var summary = VisualBenchmark.Summarize("fixture", "ms", data);
        if (summary.samples != 100 || summary.mean != 50.5 || summary.p50 != 50 || summary.p95 != 95 || summary.p99 != 99)
            throw new Exception("Nearest-rank frame-tail summary differs from the known distribution.");
        var missing = VisualBenchmark.Summarize("unavailable GPU", "ms", new List<double>());
        if (missing.samples != 0 || missing.mean != -1 || missing.p99 != -1)
            throw new Exception("Unavailable timing must not become a passed zero-ms result.");
        Debug.Log("[VisualBenchmarkChecks] PASS");
    }
}
#endif
