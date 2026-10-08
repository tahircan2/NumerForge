#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

/// <summary>FOG-02a/b/c: vision sources, line of sight and the host vision grid. Run in a solo match.</summary>
public static class FogVisionChecks
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static string Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Run inside a running solo match.");
        var fog = FogOfWarManager.Instance;
        var home = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player1");
        var enemy = FogOfWarManager.RegisteredBuildings.OfType<TownCenter>().First(x => x.teamId == "Player2");
        // Next to the enemy base: no Player1 source sees it at match start.
        Vector3 spot = enemy.transform.position + (home.transform.position - enemy.transform.position).normalized * 7f;
        var grid = typeof(FogOfWarManager).GetField("player1Fog", Any).GetValue(fog);
        var update = typeof(FogOfWarManager).GetMethod("UpdateFogForTeam", Any);
        var apply = typeof(FogOfWarManager).GetMethod("ApplyEntityVisibility", Any);
        var dirty = typeof(FogOfWarManager).GetField("fogDirty", Any);
        bool Sees() { update.Invoke(fog, new[] { "Player1", grid }); return fog.IsTileVisible("Player1", spot); }

        Unit scout = null, raider = null; Building site = null;
        try
        {
            Check(!Sees(), "Fixture spot starts unseen by Player1");
            scout = Unit.Create(UnitType.Scout, "Player1", spot); FogOfWarManager.RegisterUnit(scout);
            Check(Sees(), "Own scout grants vision");
            // FOG-05: the TC footprint blocks sight, so its centre stays hidden; its facing edge still shows the building.
            var seenP1 = fog.LastSeenBuildings("Player1");
            bool knew = seenP1.ContainsKey(enemy.buildingId);
            typeof(FogOfWarManager).GetMethod("UpdateLastSeen", Any).Invoke(fog, new object[] { "Player1", seenP1 });
            Check(!fog.IsTileVisible("Player1", enemy.transform.position), "Enemy TC centre tile hidden behind its own footprint");
            Check(VisibilityService.IsBuildingVisible("Player1", enemy), "Scout 7 m out sees the enemy TC");
            Check(seenP1.ContainsKey(enemy.buildingId), "Enemy TC recorded as last seen");
            if (!knew) seenP1.Remove(enemy.buildingId);
            scout.SetGarrisoned("fog02-shelter");
            Check(!Sees(), "Garrisoned unit grants no vision");
            scout.SetGarrisoned(null);
            Check(Sees(), "Unloaded unit grants vision again");
            dirty.SetValue(fog, false); FogOfWarManager.UnregisterUnit(scout);
            Check((bool)dirty.GetValue(fog), "Losing a vision source marks fog dirty");
            Check(!Sees(), "Removed unit stops granting vision");

            site = Building.Create(BuildingType.House, "Player1", spot, "fog02-site", underConstruction: true);
            FogOfWarManager.RegisterBuilding(site);
            Check(!Sees(), "Construction site grants no vision");
            site.IsUnderConstruction = false;
            Check(Sees(), "Finished building grants vision");
            FogOfWarManager.UnregisterBuilding(site);
            Check(!Sees(), "Fixture spot unseen again");

            raider = Unit.Create(UnitType.Spearman, "Player2", spot); FogOfWarManager.RegisterUnit(raider);
            raider.SetGarrisoned("fog02-shelter");
            raider.SetGarrisoned(null, spot + Vector3.right);
            Check(raider.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled), "Hidden enemy leaving a garrison stays undrawn");
            Check(raider.GetComponentsInChildren<Collider>(true).All(c => c.enabled), "Unloaded enemy collider restored for host logic");
            var own = Unit.Create(UnitType.Spearman, "Player1", home.transform.position); FogOfWarManager.RegisterUnit(own);
            own.SetGarrisoned("fog02-shelter");
            apply.Invoke(fog, null);
            Check(own.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled), "Fog keeps own garrisoned unit undrawn");
            FogOfWarManager.UnregisterUnit(own); UnityEngine.Object.DestroyImmediate(own.gameObject);
            string wire = HostVision(fog);
            string cpu = LineOfSight(fog, spot, update) + " " + wire;
            Debug.Log("[FogVisionChecks] PASS " + cpu);
            return "PASS " + cpu;
        }
        finally
        {
            foreach (var u in new[] { scout, raider }) if (u != null) { FogOfWarManager.UnregisterUnit(u); UnityEngine.Object.DestroyImmediate(u.gameObject); }
            if (site != null) { FogOfWarManager.UnregisterBuilding(site); UnityEngine.Object.DestroyImmediate(site.gameObject); }
            update.Invoke(fog, new[] { "Player1", grid });
        }
    }

    // FOG-02c: the client takes the host grid bit-exact and ignores any grid not matching its map, size or encoding.
    private static string HostVision(FogOfWarManager fog)
    {
        string hash = MapLifecycleManager.Instance?.ActiveContext?.Config?.mapHash;
        int w = fog.SizeX, h = fog.SizeY;
        string p1 = fog.EncodeVision("Player1"), p2 = fog.EncodeVision("Player2");
        Check(p1 != p2, "Fixture teams see different grids");
        Check(fog.ApplyHostVision("Player2", w, h, hash, p1) && fog.EncodeVision("Player2") == p1, "Host grid round-trips bit-exact");
        bool Rejected(int ww, int hh, string hs, string cells) => !fog.ApplyHostVision("Player2", ww, hh, hs, cells) && fog.EncodeVision("Player2") == p1;
        Check(Rejected(w + 1, h, hash, p2), "Wrong size rejected");
        Check(Rejected(w, h, hash + "x", p2), "Other map rejected");
        Check(Rejected(w, h, hash, p2.Substring(0, p2.Length - 8)), "Truncated grid rejected");
        Check(Rejected(w, h, hash, "!" + p2.Substring(1)), "Malformed base64 rejected");
        var bad = Convert.FromBase64String(p2); bad[0] = 0xFF;
        Check(Rejected(w, h, hash, Convert.ToBase64String(bad)), "Invalid tile state rejected");
        fog.ApplyHostVision("Player2", w, h, hash, p2);
        Check(fog.EncodeVision("Player2") == p2, "Player2 grid restored");

        string json = JsonUtility.ToJson(new UnityLiveStateBridge.LiveVisionDto { width = w, height = h, map_hash = hash, cells = p1 });
        int raw = System.Text.Encoding.UTF8.GetByteCount(json);
        using var ms = new System.IO.MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest)) gz.Write(System.Text.Encoding.UTF8.GetBytes(json), 0, raw);
        return $"vision {w}x{h} raw={raw}B gzip={ms.ToArray().Length}B";
    }

    // FOG-02b: walls hide what is behind them, sight is symmetric, forests block until cut, buildings keep the circle.
    private static string LineOfSight(FogOfWarManager fog, Vector3 spot, MethodInfo update)
    {
        var gm = GridManager.Instance;
        var nodes = gm.Grid;
        var los = typeof(FogOfWarManager).GetMethod("RevealLineOfSight", Any);
        int sx = fog.SizeX, sy = fog.SizeY;
        var revision = typeof(FogOfWarManager).GetField("sightRevision", Any);
        FogState[,] See(int x, int y, int r)
        {
            revision.SetValue(fog, -1); // the fixture edits blocksSight directly, without a grid refresh
            var g = new FogState[sx, sy];
            los.Invoke(fog, new object[] { x, y, r, g });
            return g;
        }
        var o = gm.NodeFromWorldPoint(spot);
        int ox = o.gridX, oy = o.gridY, r = 8;
        var area = new Bounds(o.worldPosition, Vector3.one * (r + 3) * 2f * gm.nodeRadius * 2f);
        try
        {
            for (int x = ox - r - 2; x <= ox + r + 2; x++) for (int y = oy - r - 2; y <= oy + r + 2; y++) nodes[x, y].blocksSight = false;
            var open = See(ox, oy, r);
            int circle = 0, seen = 0;
            for (int x = ox - r; x <= ox + r; x++) for (int y = oy - r; y <= oy + r; y++)
            {
                bool inCircle = (x - ox) * (x - ox) + (y - oy) * (y - oy) <= r * r;
                if (inCircle) circle++;
                if (open[x, y] == FogState.Visible) { seen++; Check(inCircle, "Open LOS stays inside the vision circle"); }
            }
            Check(seen == circle, $"Open LOS equals the plain circle ({seen}/{circle})");

            for (int y = oy - 2; y <= oy + 2; y++) nodes[ox + 3, y].blocksSight = true; // 5-tile wall east
            var walled = See(ox, oy, r);
            Check(walled[ox + 3, oy] == FogState.Visible, "Wall tile itself is seen");
            Check(walled[ox + 5, oy] != FogState.Visible && walled[ox + 4, oy + 1] != FogState.Visible, "Tiles behind the wall are hidden");
            Check(walled[ox, oy + 5] == FogState.Visible && walled[ox - 5, oy] == FogState.Visible, "Wall does not hide other directions");

            var rng = new System.Random(377);
            for (int i = 0; i < 25; i++) nodes[ox + rng.Next(-r, r + 1), oy + rng.Next(-r, r + 1)].blocksSight = true;
            nodes[ox, oy].blocksSight = false;
            var fromO = See(ox, oy, r);
            for (int x = ox - r; x <= ox + r; x++) for (int y = oy - r; y <= oy + r; y++)
            {
                if (nodes[x, y].blocksSight || (x - ox) * (x - ox) + (y - oy) * (y - oy) > r * r) continue;
                bool back = See(x, y, r)[ox, oy] == FogState.Visible;
                Check((fromO[x, y] == FogState.Visible) == back, $"Symmetric sight ({ox},{oy})<->({x},{y})");
            }
        }
        finally { gm.RefreshArea(area); }

        var wood = FogOfWarManager.RegisteredResources.First(n => n != null && !n.IsDepleted && n.resourceType == ResourceType.Wood);
        var wn = gm.NodeFromWorldPoint(wood.transform.position);
        Check(wn.blocksSight && !wn.isWalkable, "Standing forest tile blocks sight");
        var river = nodes.Cast<Node>().FirstOrDefault(n => n.terrainType == TerrainType.Water);
        Check(river == null || !river.blocksSight, "River never blocks sight");

        var grid = typeof(FogOfWarManager).GetField("player1Fog", Any).GetValue(fog);
        var sw = new System.Diagnostics.Stopwatch();
        var ms = new System.Collections.Generic.List<double>();
        for (int i = 0; i < 60; i++) { sw.Restart(); update.Invoke(fog, new[] { "Player1", grid }); ms.Add(sw.Elapsed.TotalMilliseconds); }
        ms.Sort();
        return $"fogUpdateP1 units={FogOfWarManager.RegisteredUnits.Count} p50={ms[30]:F3}ms p95={ms[56]:F3}ms";
    }

    private static void Check(bool ok, string name) { if (!ok) throw new Exception("[FogVisionChecks] FAIL " + name); }
}
#endif
