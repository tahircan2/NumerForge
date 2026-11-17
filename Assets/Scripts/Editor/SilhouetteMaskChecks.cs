#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

/// <summary>PERF-201: pass 0 drawn by the camera (mask slot) must give the same pixels as the command-buffer pass 0.</summary>
public static class SilhouetteMaskChecks
{
    private const string Prefix = "SilhouetteMaskCheck_";

    /// <summary>Play Mode, live match: own/enemy units of every type behind the town centre and in a wood, one selected
    /// group, enemies in front of own units, a dying unit and a worker with a swapped tool.</summary>
    public static string SpawnLive()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Run in Play Mode with a match.");
        FogOfWarManager.Instance.revealAllMap = true;
        var tc = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(b => b.teamId == "Player1");
        var wood = FogOfWarManager.RegisteredResources.Where(r => r.resourceType == ResourceType.Wood)
            .OrderBy(r => (r.transform.position - tc.transform.position).sqrMagnitude).First();
        var types = new[] { UnitType.Worker, UnitType.Spearman, UnitType.Archer, UnitType.Cavalry, UnitType.NumericAdept, UnitType.Siege };
        int n = 0;
        foreach (var focus in new[] { tc.transform.position, wood.transform.position })
        {
            for (int i = 0; i < 18; i++)   // own units around and behind the cover (camera looks north)
            {
                var u = Unit.Create(types[i % types.Length], "Player1", focus + new Vector3(i % 6 * 1.6f - 4f, 0f, i / 6 * 1.6f - 1f));
                u.unitId = Prefix + n++; u.holdGround = true;
            }
            for (int i = 0; i < 6; i++)    // enemies just in front of own units
            {
                var u = Unit.Create(types[i], "Player2", focus + new Vector3(i * 1.6f - 4f, 0f, -2.2f));
                u.unitId = Prefix + n++; u.holdGround = true;
            }
        }
        return "spawned " + n;
    }

    /// <summary>Next frame, once the spawned units are registered: selection, a dying unit, a worker tool swap.</summary>
    public static string PrepareLive()
    {
        var own = FogOfWarManager.RegisteredUnits.Where(u => u.unitId.StartsWith(Prefix) && u.teamId == "Player1").ToList();
        SelectionManager.Instance.SelectUnits(own.Take(4));
        var dying = own[7];
        dying.currentHealth = 0;
        typeof(Unit).GetMethod("Die", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(dying, null);
        var worker = own.OfType<WorkerUnit>().Skip(1).First();
        typeof(WorkerUnit).GetMethod("ApplyTool", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(worker, new object[] { 1, true });
        return "prepared " + own.Count;
    }

    public static string RunLive() => RunLive(false, 1);

    /// <summary>hdr/msaa: the camera target format the Settings menu can produce (MSAA 4x is a player option).</summary>
    public static string RunLive(bool hdr, int msaa)
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Run in Play Mode after SpawnLive.");
        var silhouette = UnityEngine.Object.FindAnyObjectByType<UnitSilhouette>();
        var late = typeof(UnitSilhouette).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
        var camera = Camera.main;
        var post = camera.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>();
        var units = FogOfWarManager.RegisteredUnits.Where(u => u.unitId.StartsWith(Prefix)).ToList();

        // Inventory: nothing may draw after the mask (queue 5000) and every unit renderer must be one the camera draws.
        var late5000 = Resources.FindObjectsOfTypeAll<Material>()
            .Where(m => m.renderQueue >= 5000 && m.shader != null && m.shader.name != "Hidden/UnitSilhouetteMask").Select(m => m.name).ToArray();
        var unitRenderers = FogOfWarManager.RegisteredUnits.SelectMany(u => u.GetComponentsInChildren<Renderer>()).ToArray();
        int shadowsOnly = unitRenderers.Count(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly);
        int lodUnits = FogOfWarManager.RegisteredUnits.Count(u => u.GetComponentInChildren<LODGroup>() != null);
        int masked = unitRenderers.Count(r => r.sharedMaterials.Length > 0 && r.sharedMaterials[r.sharedMaterials.Length - 1] != null
            && r.sharedMaterials[r.sharedMaterials.Length - 1].shader.name == "Hidden/UnitSilhouetteMask");
        if (late5000.Length > 0) throw new Exception("Materials at queue >= 5000: " + string.Join(", ", late5000));
        if (lodUnits > 0) throw new Exception(lodUnits + " units have a LODGroup: the command buffer drew every LOD.");

        var tc = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(b => b.teamId == "Player1");
        var wood = FogOfWarManager.RegisteredResources.Where(r => r.resourceType == ResourceType.Wood)
            .OrderBy(r => (r.transform.position - tc.transform.position).sqrMagnitude).First();
        var rt = new RenderTexture(1280, 720, 24, hdr ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32) { antiAliasing = msaa };
        var read = new Texture2D(1280, 720, TextureFormat.RGBA32, false);
        Vector3 savedPos = camera.transform.position; Quaternion savedRot = camera.transform.rotation;
        bool savedPost = post != null && post.enabled;
        var report = new System.Text.StringBuilder($"hdr={hdr} msaa={msaa} masked={masked} shadowsOnly={shadowsOnly} unitRenderers={unitRenderers.Length}; ");
        int totalDiff = 0, minCover = int.MaxValue;
        try
        {
            if (post != null) post.enabled = false; // TAA jitters every render; the silhouette is drawn before post anyway
            camera.targetTexture = rt;
            foreach (var focus in new[] { tc.transform.position, wood.transform.position })
                foreach (float h in new[] { 8f, 20f, 31f })
                {
                    camera.transform.SetPositionAndRotation(focus + new Vector3(0f, h, -h / Mathf.Tan(50f * Mathf.Deg2Rad) - 2f), Quaternion.Euler(50f, 0f, 0f));
                    Color32[] Shot(bool legacy, bool on)
                    {
                        UnitSilhouette.LegacyPass0 = legacy;
                        silhouette.enabled = on;
                        if (on) late.Invoke(silhouette, null);
                        camera.Render();
                        RenderTexture.active = rt;
                        read.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                        RenderTexture.active = null;
                        return read.GetPixels32();
                    }
                    // Alternate the two paths. HDR + MSAA resolves are not bit-repeatable here (the same path rendered twice
                    // differs on some edge pixels), so a pixel counts as a difference only when each path is stable on it
                    // across every sample and the two stable values disagree.
                    int samples = msaa > 1 ? 4 : 1;
                    var news = new System.Collections.Generic.List<Color32[]>();
                    var olds = new System.Collections.Generic.List<Color32[]>();
                    for (int k = 0; k < samples; k++) { news.Add(Shot(false, true)); olds.Add(Shot(true, true)); }
                    var off = Shot(false, false);
                    news.Add(Shot(false, true));
                    int diff = 0, cover = 0, unstable = 0, unstableOld = 0;
                    for (int i = 0; i < off.Length; i++)
                    {
                        bool stable = true, oldStable = true;
                        for (int k = 1; k < olds.Count && oldStable; k++) oldStable = olds[k][i].Equals(olds[0][i]);
                        if (!oldStable) unstableOld++;
                        for (int k = 1; k < news.Count && stable; k++) stable = news[k][i].Equals(news[0][i]);
                        stable &= oldStable;
                        if (!stable) unstable++;
                        else if (!news[0][i].Equals(olds[0][i])) diff++;
                        if (!olds[0][i].Equals(off[i])) cover++;
                    }
                    totalDiff += diff; minCover = Mathf.Min(minCover, cover);
                    report.Append($"[{(focus == tc.transform.position ? "tc" : "wood")} h{h}: diff={diff} cover={cover} unstable={unstable} oldPathAlone={unstableOld}] ");
                    if (msaa == 1 && unstable != 0) throw new Exception("Renders are not repeatable within a frame; the comparison is invalid. " + report);
                }
        }
        finally
        {
            UnitSilhouette.LegacyPass0 = false;
            silhouette.enabled = true;
            camera.targetTexture = null;
            camera.transform.SetPositionAndRotation(savedPos, savedRot);
            if (post != null) post.enabled = savedPost;
            UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(read);
        }
        if (minCover == 0) throw new Exception("A view shows no silhouette; the comparison proves nothing. " + report);
        if (totalDiff != 0) throw new Exception("Mask slot differs from command-buffer pass 0. " + report);
        return "PASS " + report;
    }
}
#endif
