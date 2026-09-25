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

        // 2. Clearings (toprak meydanlar) around Town Centers (~12m radius)
        if (townCenters != null)
        {
            foreach (var tc in townCenters)
            {
                DrawClearing(splat, resolution, worldSize, new Vector2(tc.x, tc.z), 11.0f, 1.0f);
            }
        }

        // 3. Clearings around Barracks (~8m radius)
        if (barracks != null)
        {
            foreach (var b in barracks)
            {
                DrawClearing(splat, resolution, worldSize, new Vector2(b.x, b.z), 8.5f, 0.95f);
            }
        }

        // 4. Clearings around Resource Nodes (~4.5m radius)
        if (resources != null)
        {
            foreach (var r in resources)
            {
                DrawClearing(splat, resolution, worldSize, new Vector2(r.x, r.z), 5.0f, 0.85f);
            }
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

        // 6. Roads: Town Center <-> Barracks (wide paved dirt road, ~4.5m)
        if (townCenters != null && barracks != null)
        {
            for (int i = 0; i < Mathf.Min(townCenters.Count, barracks.Count); i++)
            {
                DrawRoad(splat, resolution, worldSize, 
                    new Vector2(townCenters[i].x, townCenters[i].z), 
                    new Vector2(barracks[i].x, barracks[i].z), 
                    4.5f, 1.0f);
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
        Texture2D texture = new Texture2D(resolution, resolution, TextureFormat.RGB24, false);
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
        return texture;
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
