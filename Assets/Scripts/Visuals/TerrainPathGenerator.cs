using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// TerrainPathGenerator — Procedural Dirt Road, Path & Clearing Splatmap Generator.
/// Generates realistic organic dirt roads, trails and trampled plazas matching the Highlands ArtStation aesthetic.
/// Pure C# procedural generation, zero external dependencies, 100% native to Unity 6.
/// </summary>
public static class TerrainPathGenerator
{
    public static Texture2D GenerateSplatMap(
        int mapW, 
        int mapH, 
        float cellSize,
        List<Vector3> townCenters,
        List<Vector3> barracks,
        List<Vector3> resources,
        List<Vector3> bridgeSouth,
        List<Vector3> bridgeNorth,
        List<Vector3> riverTiles = null,
        int resolution = 1024)
    {
        float worldSize = Mathf.Max(mapW, mapH) * cellSize;
        float halfWorld = worldSize * 0.5f;

        float[] splat = new float[resolution * resolution];
        liveSplat = splat; liveRes = resolution; liveWorld = worldSize; liveTex = null;

        // 1. Natural mottled soil patches in meadows (low-density organic noise)
        for (int y = 0; y < resolution; y++)
        {
            float wz = ((float)y / resolution) * worldSize - halfWorld;
            for (int x = 0; x < resolution; x++)
            {
                float wx = ((float)x / resolution) * worldSize - halfWorld;
                float n = Mathf.PerlinNoise(wx * 0.05f + 31.7f, wz * 0.05f + 73.1f);
                if (n > 0.62f)
                {
                    float patch = (n - 0.62f) / 0.38f;
                    splat[y * resolution + x] = patch * 0.28f; // subtle soil undertone
                }
            }
        }

        // Town Centers, buildings and resource nodes are not baked here: each one stamps its own footprint-shaped pad
        // (StampPad) when it appears, so the ground follows what is really built.
        if (resources != null)
        {
            foreach (var r in resources) StampPad(r, new Vector2(1.1f, 1.1f), 1.3f);
        }

        // 5. Clearings at Bridgeheads (~6m radius)
        if (bridgeSouth != null)
        {
            foreach (var bs in bridgeSouth)
            {
                DrawClearing(splat, resolution, worldSize, new Vector2(bs.x, bs.z), 6.5f, 0.95f);
            }
        }
        if (bridgeNorth != null)
        {
            foreach (var bn in bridgeNorth)
            {
                DrawClearing(splat, resolution, worldSize, new Vector2(bn.x, bn.z), 6.5f, 0.95f);
            }
        }

        // 7. Arterial Highways: Town Centers <-> Bridgeheads (~4.0m)
        if (townCenters != null && townCenters.Count >= 2)
        {
            Vector2 p1Tc = new Vector2(townCenters[0].x, townCenters[0].z);
            Vector2 p2Tc = new Vector2(townCenters[1].x, townCenters[1].z);

            if (bridgeSouth != null)
            {
                foreach (var bs in bridgeSouth)
                {
                    DrawRoad(splat, resolution, worldSize, p1Tc, new Vector2(bs.x, bs.z), 3.8f, 0.95f);
                }
            }

            if (bridgeNorth != null)
            {
                foreach (var bn in bridgeNorth)
                {
                    DrawRoad(splat, resolution, worldSize, p2Tc, new Vector2(bn.x, bn.z), 3.8f, 0.95f);
                }
            }
        }

        // 8. Trails across bridges connecting South bank to North bank
        if (bridgeSouth != null && bridgeNorth != null)
        {
            for (int i = 0; i < Mathf.Min(bridgeSouth.Count, bridgeNorth.Count); i++)
            {
                DrawRoad(splat, resolution, worldSize, 
                    new Vector2(bridgeSouth[i].x, bridgeSouth[i].z), 
                    new Vector2(bridgeNorth[i].x, bridgeNorth[i].z), 
                    4.0f, 1.0f);
            }
        }

        // 9. Trails from Town Centers to nearby Resource Nodes (~2.8m footpath)
        if (townCenters != null && resources != null)
        {
            foreach (var tc in townCenters)
            {
                Vector2 tcPos = new Vector2(tc.x, tc.z);
                foreach (var r in resources)
                {
                    Vector2 rPos = new Vector2(r.x, r.z);
                    float dist = Vector2.Distance(tcPos, rPos);
                    // Connect resources within reasonable base radius (under 38m)
                    if (dist < 38.0f)
                    {
                        DrawRoad(splat, resolution, worldSize, tcPos, rPos, 3.0f, 0.88f);
                    }
                }
            }
        }

        // 10. Riverbed: Paint wet riverbed gravel and soil beneath the river
        if (riverTiles != null)
        {
            foreach (var rt in riverTiles)
            {
                DrawClearing(splat, resolution, worldSize, new Vector2(rt.x, rt.z), cellSize * 1.5f, 1.0f);
            }
        }

        // Convert float splat buffer into Texture2D
        Texture2D texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
        texture.name = "T_Highlands_Terrain_Splatmap";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] colors = new Color32[resolution * resolution];
        for (int i = 0; i < splat.Length; i++)
        {
            byte val = (byte)(Mathf.Clamp01(splat[i]) * 255.0f);
            colors[i] = new Color32(val, val, val, 255);
        }

        texture.SetPixels32(colors);
        texture.Apply(false, false);
        liveTex = texture;
        liveSplat = splat;
        liveRes = resolution;
        liveWorld = worldSize;
        return texture;
    }

    // The map's one live dirt mask: the baked float buffer stays so later stamps can be blended in and re-uploaded.
    private static Texture2D liveTex;
    private static float[] liveSplat;
    private static int liveRes;
    private static float liveWorld;

    /// <summary>Dirt pad shaped like a footprint: a rounded rectangle whose rim is ragged, so no two pads share an outline.</summary>
    public static void StampPad(Vector3 center, Vector2 halfExtent, float margin)
    {
        if (liveSplat == null) return;
        float reach = margin * 1.7f;
        var min = new Vector2(center.x - halfExtent.x - reach, center.z - halfExtent.y - reach);
        var max = new Vector2(center.x + halfExtent.x + reach, center.z + halfExtent.y + reach);
        ForRegion(min, max, (wx, wz) =>
        {
            float dx = Mathf.Max(Mathf.Abs(wx - center.x) - halfExtent.x, 0f), dz = Mathf.Max(Mathf.Abs(wz - center.z) - halfExtent.y, 0f);
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            float rim = margin * (0.45f + 1.1f * Mathf.PerlinNoise(wx * 0.9f + 3.7f, wz * 0.9f + 9.1f));
            return 1f - Mathf.SmoothStep(rim * 0.35f, rim, dist);
        });
    }

    /// <summary>Footpath between two world points (same meander as the baked roads).</summary>
    public static void StampRoad(Vector3 from, Vector3 to, float width)
    {
        if (liveSplat == null) return;
        DrawRoad(liveSplat, liveRes, liveWorld, new Vector2(from.x, from.z), new Vector2(to.x, to.z), width, 0.9f);
        float pad = width + 2f;
        Flush(new Vector2(Mathf.Min(from.x, to.x) - pad, Mathf.Min(from.z, to.z) - pad), new Vector2(Mathf.Max(from.x, to.x) + pad, Mathf.Max(from.z, to.z) + pad));
    }

    private static void ForRegion(Vector2 min, Vector2 max, System.Func<float, float, float> value)
    {
        float half = liveWorld * 0.5f;
        int x0 = Mathf.Max(0, (int)((min.x + half) / liveWorld * liveRes)), x1 = Mathf.Min(liveRes - 1, (int)((max.x + half) / liveWorld * liveRes));
        int y0 = Mathf.Max(0, (int)((min.y + half) / liveWorld * liveRes)), y1 = Mathf.Min(liveRes - 1, (int)((max.y + half) / liveWorld * liveRes));
        for (int py = y0; py <= y1; py++)
        {
            float wz = (float)py / liveRes * liveWorld - half;
            for (int px = x0; px <= x1; px++)
            {
                float wx = (float)px / liveRes * liveWorld - half;
                int i = py * liveRes + px;
                liveSplat[i] = Mathf.Max(liveSplat[i], value(wx, wz) * 0.95f);
            }
        }
        Flush(min, max);
    }

    /// <summary>True where grass must not grow: the dirt mask with a noisy threshold, so the grass edge is ragged, not a contour line.</summary>
    public static bool Blocks(float wx, float wz)
    {
        if (liveSplat == null) return false;
        float half = liveWorld * 0.5f;
        int px = (int)((wx + half) / liveWorld * liveRes), py = (int)((wz + half) / liveWorld * liveRes);
        if (px < 0 || py < 0 || px >= liveRes || py >= liveRes) return false;
        return liveSplat[py * liveRes + px] + (Mathf.PerlinNoise(wx * 1.7f + 5f, wz * 1.7f + 2f) - 0.5f) * 0.22f > 0.36f;
    }

    private static void Flush(Vector2 min, Vector2 max)
    {
        if (liveTex == null) return;
        GrassRenderer.Instance?.ClearWhereDirt(min, max);
        float half = liveWorld * 0.5f;
        int x0 = Mathf.Clamp((int)((min.x + half) / liveWorld * liveRes), 0, liveRes - 1), x1 = Mathf.Clamp((int)((max.x + half) / liveWorld * liveRes) + 1, 0, liveRes - 1);
        int y0 = Mathf.Clamp((int)((min.y + half) / liveWorld * liveRes), 0, liveRes - 1), y1 = Mathf.Clamp((int)((max.y + half) / liveWorld * liveRes) + 1, 0, liveRes - 1);
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                byte v = (byte)(Mathf.Clamp01(liveSplat[(y0 + y) * liveRes + x0 + x]) * 255f);
                px[y * w + x] = new Color32(v, v, v, 255);
            }
        liveTex.SetPixels32(x0, y0, w, h, px);
        liveTex.Apply(false, false);
    }

    private static void DrawClearing(float[] splat, int res, float worldSize, Vector2 center, float radius, float maxIntensity)
    {
        float halfWorld = worldSize * 0.5f;
        int minPx = Mathf.Max(0, (int)(((center.x - radius * 1.4f) + halfWorld) / worldSize * res));
        int maxPx = Mathf.Min(res - 1, (int)(((center.x + radius * 1.4f) + halfWorld) / worldSize * res));
        int minPy = Mathf.Max(0, (int)(((center.y - radius * 1.4f) + halfWorld) / worldSize * res));
        int maxPy = Mathf.Min(res - 1, (int)(((center.y + radius * 1.4f) + halfWorld) / worldSize * res));

        for (int py = minPy; py <= maxPy; py++)
        {
            float wz = ((float)py / res) * worldSize - halfWorld;
            for (int px = minPx; px <= maxPx; px++)
            {
                float wx = ((float)px / res) * worldSize - halfWorld;
                float dist = Vector2.Distance(center, new Vector2(wx, wz));

                // Organic edge noise so clearing is not a rigid geometric circle
                float angle = Mathf.Atan2(wz - center.y, wx - center.x);
                float edgeNoise = (Mathf.PerlinNoise(Mathf.Cos(angle) * 2.2f + 14.1f, Mathf.Sin(angle) * 2.2f + 29.8f) - 0.5f) * (radius * 0.4f);
                float effectiveRadius = radius + edgeNoise;

                if (dist < effectiveRadius)
                {
                    float inner = effectiveRadius * 0.65f;
                    float t = (dist <= inner) ? 1.0f : Mathf.SmoothStep(1.0f, 0.0f, (dist - inner) / (effectiveRadius - inner));
                    int idx = py * res + px;
                    splat[idx] = Mathf.Max(splat[idx], t * maxIntensity);
                }
            }
        }
    }

    private static void DrawRoad(float[] splat, int res, float worldSize, Vector2 start, Vector2 end, float width, float maxIntensity)
    {
        float totalDist = Vector2.Distance(start, end);
        if (totalDist < 0.1f) return;

        float stepSize = 0.35f; // Step every 35cm for smooth continuous coverage
        int steps = Mathf.Max(2, Mathf.CeilToInt(totalDist / stepSize));
        Vector2 dir = (end - start).normalized;
        Vector2 normal = new Vector2(-dir.y, dir.x);

        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            Vector2 basePt = Vector2.Lerp(start, end, t);

            // Add organic meandering curve to paths
            float curveAmp = Mathf.Sin(t * Mathf.PI) * 1.8f;
            float noiseOffset = (Mathf.PerlinNoise(basePt.x * 0.15f + 5.5f, basePt.y * 0.15f + 8.8f) - 0.5f) * curveAmp;
            Vector2 roadPt = basePt + normal * noiseOffset;

            // Vary road width organically (foot-traffic wear)
            float localWidth = width * (0.85f + 0.3f * Mathf.PerlinNoise(basePt.x * 0.25f, basePt.y * 0.25f));

            DrawStamp(splat, res, worldSize, roadPt, localWidth * 0.5f, maxIntensity);
        }
    }

    private static void DrawStamp(float[] splat, int res, float worldSize, Vector2 center, float radius, float maxIntensity)
    {
        float halfWorld = worldSize * 0.5f;
        int minPx = Mathf.Max(0, (int)(((center.x - radius * 1.25f) + halfWorld) / worldSize * res));
        int maxPx = Mathf.Min(res - 1, (int)(((center.x + radius * 1.25f) + halfWorld) / worldSize * res));
        int minPy = Mathf.Max(0, (int)(((center.y - radius * 1.25f) + halfWorld) / worldSize * res));
        int maxPy = Mathf.Min(res - 1, (int)(((center.y + radius * 1.25f) + halfWorld) / worldSize * res));

        for (int py = minPy; py <= maxPy; py++)
        {
            float wz = ((float)py / res) * worldSize - halfWorld;
            for (int px = minPx; px <= maxPx; px++)
            {
                float wx = ((float)px / res) * worldSize - halfWorld;
                float dist = Vector2.Distance(center, new Vector2(wx, wz));

                if (dist < radius)
                {
                    float inner = radius * 0.55f;
                    float t = (dist <= inner) ? 1.0f : Mathf.SmoothStep(1.0f, 0.0f, (dist - inner) / (radius - inner));
                    int idx = py * res + px;
                    splat[idx] = Mathf.Max(splat[idx], t * maxIntensity);
                }
            }
        }
    }
}
