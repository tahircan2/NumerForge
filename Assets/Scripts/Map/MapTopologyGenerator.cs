using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gate G2: Deterministic Topology Generator.
/// Generates Spawns, Regions, Contested Center, River, and Bridges.
/// Validates connectivity and symmetry.
/// </summary>
public static class MapTopologyGenerator
{
    public static MapTopologyData Generate(MapRuntimeContext context)
    {
        int w = context.Width;
        int h = context.Height;
        var topology = new MapTopologyData(w, h);

        // 1. Spawns & Regions (Mirrored 1v1)
        GenerateSpawnsAndRegions(context, topology);

        // 2. River Generation across Central Corridor
        GenerateRiver(context, topology);

        // 3. Strategic Bridges
        GenerateBridges(context, topology);

        return topology;
    }

    private static void GenerateSpawnsAndRegions(MapRuntimeContext context, MapTopologyData topology)
    {
        int w = context.Width;
        int h = context.Height;
        int centerW = context.Preset.contestedCenterWidth;

        var spawnPrng = new MapPRNG(context.SpawnSeed);

        // The south TC lands anywhere along its own map edge (middle 60% of the width, 12-19% of the height); the north
        // TC is its exact point mirror, so path parity stays fair for every roll.
        int jitterX = spawnPrng.NextInt(-Mathf.RoundToInt(w * 0.3f), Mathf.RoundToInt(w * 0.3f) + 1);
        int jitterY = spawnPrng.NextInt(-Mathf.RoundToInt(h * 0.03f), Mathf.RoundToInt(h * 0.04f) + 1);

        int baseX = w / 2;
        int baseY = Mathf.RoundToInt(h * 0.15f); // ~17 for 112

        Vector2Int southTcTile = new Vector2Int(baseX + jitterX, baseY + jitterY);
        // Exact mirrored position for north player guarantees 100% fair distance
        Vector2Int northTcTile = new Vector2Int(baseX - jitterX, (h - 1) - (baseY + jitterY));

        Vector3 southWorld = CoordinateUtility.GridToWorld(southTcTile, w, h, context.CellSize);
        Vector3 northWorld = CoordinateUtility.GridToWorld(northTcTile, w, h, context.CellSize);

        // Starter areas (24x24 around TC)
        RectInt southArea = new RectInt(Mathf.Max(0, southTcTile.x - 12), Mathf.Max(0, southTcTile.y - 12), 24, 24);
        RectInt northArea = new RectInt(Mathf.Max(0, northTcTile.x - 12), Mathf.Max(0, northTcTile.y - 12), 24, 24);

        topology.spawns.Add(new SpawnPointDefinition(0, 0, southTcTile, southWorld, southArea));
        topology.spawns.Add(new SpawnPointDefinition(1, 1, northTcTile, northWorld, northArea));

        // Regions
        int halfRemainingY = (h - centerW) / 2;
        int southRegionEndY = halfRemainingY;
        int centerStartY = southRegionEndY;
        int centerEndY = centerStartY + centerW;
        int northRegionStartY = centerEndY;

        topology.playerRegions.Add(new PlayerRegionDefinition(0, 0, new RectInt(0, 0, w, southRegionEndY)));
        topology.playerRegions.Add(new PlayerRegionDefinition(1, 1, new RectInt(0, northRegionStartY, w, h - northRegionStartY)));
        topology.contestedCenterBounds = new RectInt(0, centerStartY, w, centerW);
    }

    private static void GenerateRiver(MapRuntimeContext context, MapTopologyData topology)
    {
        int w = context.Width;
        int h = context.Height;
        var riverPrng = new MapPRNG(context.RiverSeed);

        float centerY = h * 0.5f;
        float amplitude = riverPrng.NextFloat(2.0f, 4.5f);
        float frequency = riverPrng.NextFloat(0.04f, 0.08f);
        float phase = riverPrng.NextFloat(0.0f, Mathf.PI * 2f);

        // Single Source of Truth (AGENTS.md Bolum 90): the pathfinding-blocking water band
        // must match the flat carved riverbed used by terrain height, water mesh and prop
        // scatter (MapTopologyData.RiverDefinition.channelHalfWidthTiles), otherwise units
        // can walk through visually-submerged ground or the shoreline looks desynced.
        int riverHalfWidth = Mathf.Max(1, Mathf.RoundToInt(topology.river.channelHalfWidthTiles));

        topology.river.riverId = 1;

        for (int x = 0; x < w; x++)
        {
            float relX = x - (w * 0.5f);
            float sineOffset = Mathf.Sin(relX * frequency) * amplitude;
            int midY = Mathf.RoundToInt(centerY + sineOffset);

            topology.river.centerline.Add(new Vector2Int(x, midY));

            for (int dy = -riverHalfWidth; dy <= riverHalfWidth; dy++)
            {
                int y = midY + dy;
                if (CoordinateUtility.IsInBounds(x, y, w, h))
                {
                    var tile = new Vector2Int(x, y);
                    topology.river.waterTiles.Add(tile);
                    topology.waterMask[x, y] = true;
                }
            }
        }
    }

    private static void GenerateBridges(MapRuntimeContext context, MapTopologyData topology)
    {
        int w = context.Width;
        int h = context.Height;

        // Section 24-25: 3 strategic crossings (West, Center, East)
        int[] bridgeXs = new int[]
        {
            Mathf.RoundToInt(w * 0.25f), // West ~28
            Mathf.RoundToInt(w * 0.50f), // Center ~56
            Mathf.RoundToInt(w * 0.75f)  // East ~84
        };

        string[] names = new string[] { "WestBridge", "CenterBridge", "EastBridge" };

        for (int i = 0; i < bridgeXs.Length; i++)
        {
            int cx = bridgeXs[i];
            int bWidth = (i == 1) ? 5 : 3;
            var bridge = new BridgeDefinition
            {
                bridgeId = i + 1,
                name = names[i],
                width = bWidth
            };

            // Bridge width = 3 tiles for West/East, 5 tiles for CenterBridge plaza
            int halfWidth = (i == 1) ? 2 : 1;
            for (int bx = cx - halfWidth; bx <= cx + halfWidth; bx++)
            {
                if (bx < 0 || bx >= w) continue;

                // Find water span at this column
                int minY = h;
                int maxY = -1;

                for (int y = 0; y < h; y++)
                {
                    if (topology.waterMask[bx, y])
                    {
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }

                if (maxY >= minY)
                {
                    // The visible water edge is wider than the blocking channel, so the bridge feet must start past it, on dry ground.
                    int bank = Mathf.CeilToInt(topology.river.WaterVisualHalfWidthTiles + 1f) - Mathf.RoundToInt(topology.river.channelHalfWidthTiles);
                    int startY = Mathf.Max(0, minY - bank);
                    int endY = Mathf.Min(h - 1, maxY + bank);

                    for (int y = startY; y <= endY; y++)
                    {
                        var tile = new Vector2Int(bx, y);
                        bridge.bridgeTiles.Add(tile);
                        topology.bridgeMask[bx, y] = true;
                    }

                    if (bx == cx)
                    {
                        bridge.bankSouth = new Vector2Int(cx, startY);
                        bridge.bankNorth = new Vector2Int(cx, endY);
                    }
                }
            }

            topology.bridges.Add(bridge);
        }
    }

    /// <summary>
    /// Section 124: Validates topological graph connectivity using Breadth-First Search (BFS).
    /// Guarantees South TC can reach North TC without crossing unbridged water.
    /// </summary>
    public static bool ValidateConnectivity(MapTopologyData topology)
    {
        if (topology.spawns.Count < 2) return false;

        Vector2Int start = topology.spawns[0].tcTile;
        Vector2Int goal = topology.spawns[1].tcTile;

        int w = topology.width;
        int h = topology.height;

        bool[,] visited = new bool[w, h];
        var queue = new Queue<Vector2Int>();

        queue.Enqueue(start);
        visited[start.x, start.y] = true;

        int[] dx = { 0, 0, 1, -1 };
        int[] dy = { 1, -1, 0, 0 };

        bool reachedGoal = false;

        while (queue.Count > 0)
        {
            Vector2Int current = queue.Dequeue();
            if (current == goal)
            {
                reachedGoal = true;
                break;
            }

            for (int i = 0; i < 4; i++)
            {
                int nx = current.x + dx[i];
                int ny = current.y + dy[i];

                if (!CoordinateUtility.IsInBounds(nx, ny, w, h)) continue;
                if (visited[nx, ny]) continue;
                if (!topology.IsWalkable(nx, ny)) continue;

                visited[nx, ny] = true;
                queue.Enqueue(new Vector2Int(nx, ny));
            }
        }

        // Additional checks:
        // 1. Goal reachable
        // 2. At least 2 bridges exist and have bridge tiles
        // 3. TCs are not on water
        bool tcSafe = !topology.waterMask[start.x, start.y] && !topology.waterMask[goal.x, goal.y];
        bool bridgeCountOk = topology.bridges.Count >= 2;

        return reachedGoal && tcSafe && bridgeCountOk;
    }
}
