using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AStarCore — Master Contract F2 (P1, P2, P8, P9): the one binary-heap A* implementation shared by
/// the runtime Pathfinding (zero-allocation, owns a persistent Buffers) and the offline
/// MapFairnessValidator (throwaway Buffers), so the two can never drift into different pathing
/// behaviour the way the old duplicated 4000-iteration List/Dictionary search did.
///
/// Octile heuristic + PathCostPolicy terrain costs + strict diagonal corner-cut prevention.
/// Tie-break: equal fCost prefers the smaller hCost (fewer wasted expansions on open terrain).
/// Unreachable/exhausted targets fall back to the closest node actually visited, so callers always
/// get a real path instead of null.
/// FindPath (octile, terrain-weighted) serves map-fairness distances; FindPathAnyAngle serves unit movement.
/// </summary>
public static class AStarCore
{
    /// <summary>Reusable search buffers sized to one grid. Owning one per grid and calling
    /// EnsureSize keeps repeated FindPath calls allocation-free.</summary>
    public sealed class Buffers
    {
        public int width, height;
        public int[] gScore;
        public int[] parent;
        public int[] generation;
        public int[] heapPos;   // position in heapArr for this grid idx, -1 if not currently open
        public long[] heapKey;  // (f << 32) | h, smaller = higher priority
        public int[] heapArr;   // heap position -> grid idx
        public int heapCount;
        public int currentGeneration;

        public Buffers(int w, int h) => Allocate(w, h);

        public void EnsureSize(int w, int h)
        {
            if (w == width && h == height && gScore != null) return;
            Allocate(w, h);
        }

        private void Allocate(int w, int h)
        {
            width = w;
            height = h;
            int n = Mathf.Max(1, w * h);
            gScore = new int[n];
            parent = new int[n];
            generation = new int[n];
            heapPos = new int[n];
            heapKey = new long[n];
            heapArr = new int[n];
            heapCount = 0;
            currentGeneration = 0;
        }
    }

    public struct Result
    {
        public bool found;        // any path at all (exact target or a reachable fallback node)
        public bool exactTarget;  // false when we fell back to the closest reachable node
        public float cost;        // path cost, in the same units as PathCostPolicy.OrthogonalCost (1.0)
    }

    private static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
    private static readonly int[] Dy = { 0, 0, 1, -1, 1, -1, 1, -1 };

    /// <summary>
    /// Finds a path from (startX,startY) to (targetX,targetY). Appends the resulting tile path
    /// (start-to-end order) to outTilePath without clearing it first — pass null to skip
    /// reconstruction when only the distance is needed (e.g. MapFairnessValidator).
    /// isWalkable/costMultiplier should be cached delegate instances (method groups), not new
    /// lambdas, on any call site that runs every frame — that is the caller's job, not this one's.
    /// </summary>
    public static Result FindPath(
        Buffers buf, int width, int height,
        int startX, int startY, int targetX, int targetY,
        Func<int, int, bool> isWalkable, Func<int, int, float> costMultiplier,
        int maxIterations, List<Vector2Int> outTilePath)
    {
        int gen = BeginSearch(buf, width, height);

        int startIdx = startY * width + startX;
        int targetIdx = targetY * width + targetX;

        if (startIdx == targetIdx)
        {
            outTilePath?.Add(new Vector2Int(startX, startY));
            return new Result { found = true, exactTarget = true, cost = 0f };
        }

        buf.generation[startIdx] = gen;
        buf.gScore[startIdx] = 0;
        buf.parent[startIdx] = -1;
        int startH = PathCostPolicy.OctileDistanceInt(startX, startY, targetX, targetY);
        HeapPush(buf, startIdx, ComposeKey(startH, startH));

        // Fallback candidate for an unreachable/exhausted target: the visited node with the smallest
        // h to target. -1 (not startIdx!) until something other than start is actually visited — a
        // reachable pocket that only moves AWAY from a far-off target would otherwise never beat
        // start's own h and incorrectly report "no path" despite a real, walkable neighbor existing.
        int closestIdx = -1;
        int closestH = int.MaxValue;
        int iterations = 0;

        while (buf.heapCount > 0 && iterations < maxIterations)
        {
            iterations++;
            int currentIdx = HeapPop(buf);
            int cx = currentIdx % width;
            int cy = currentIdx / width;

            if (currentIdx != startIdx)
            {
                int hToTarget = PathCostPolicy.OctileDistanceInt(cx, cy, targetX, targetY);
                if (hToTarget < closestH)
                {
                    closestH = hToTarget;
                    closestIdx = currentIdx;
                }
            }

            if (currentIdx == targetIdx)
            {
                float exactCost = buf.gScore[currentIdx] / (float)PathCostPolicy.OrthogonalCostInt;
                ReconstructPath(buf, width, startIdx, targetIdx, outTilePath);
                return new Result { found = true, exactTarget = true, cost = exactCost };
            }

            for (int i = 0; i < 8; i++)
            {
                int nx = cx + Dx[i];
                int ny = cy + Dy[i];
                if (nx < 0 || nx >= width || ny < 0 || ny >= height) continue;
                if (!isWalkable(nx, ny)) continue;
                if (i >= 4 && PathCostPolicy.IsCornerCutting(cx, cy, nx, ny, isWalkable)) continue;

                int neighborIdx = ny * width + nx;
                bool visitedThisGen = buf.generation[neighborIdx] == gen;

                // Already popped (finalized) this search — with a consistent heuristic/cost, its
                // gScore is already optimal, so there is nothing to gain from relaxing it again.
                if (visitedThisGen && buf.heapPos[neighborIdx] == -1) continue;

                float mult = Mathf.Max(1f, costMultiplier(nx, ny));
                int baseCost = (i >= 4) ? PathCostPolicy.DiagonalCostInt : PathCostPolicy.OrthogonalCostInt;
                int moveCost = Mathf.RoundToInt(baseCost * mult);
                int tentativeG = buf.gScore[currentIdx] + moveCost;

                if (!visitedThisGen)
                {
                    buf.generation[neighborIdx] = gen;
                    buf.gScore[neighborIdx] = tentativeG;
                    buf.parent[neighborIdx] = currentIdx;
                    int h = PathCostPolicy.OctileDistanceInt(nx, ny, targetX, targetY);
                    HeapPush(buf, neighborIdx, ComposeKey(tentativeG + h, h));
                }
                else if (tentativeG < buf.gScore[neighborIdx])
                {
                    buf.gScore[neighborIdx] = tentativeG;
                    buf.parent[neighborIdx] = currentIdx;
                    int h = PathCostPolicy.OctileDistanceInt(nx, ny, targetX, targetY);
                    HeapDecreaseKey(buf, neighborIdx, ComposeKey(tentativeG + h, h));
                }
            }
        }

        // Target unreachable (or budget exhausted) — fall back to the closest node actually visited,
        // so movement always gets a real, walkable destination instead of null (P3/P4).
        if (closestIdx != -1)
        {
            float fallbackCost = buf.gScore[closestIdx] / (float)PathCostPolicy.OrthogonalCostInt;
            ReconstructPath(buf, width, startIdx, closestIdx, outTilePath);
            return new Result { found = true, exactTarget = false, cost = fallbackCost };
        }

        return new Result { found = false, exactTarget = false, cost = -1f };
    }

    /// <summary>
    /// Lazy Theta* (any-angle A*) for unit movement: a node's parent may be any earlier node it can see
    /// in a straight line, so the result is the true shortest route at any angle (only turning at
    /// obstacle corners) instead of an octile staircase of 45°/90° turns. Returns only the turn points.
    /// <paramref name="clearance"/> is the half-width, in tiles (&lt; 0.5), of the strip a straight
    /// segment must keep on walkable tiles. Every grid move is 8-neighbour legal (no corner cutting), so
    /// when no straight shortcut exists it degrades to the plain octile path, never to "no path".
    /// Unreachable targets fall back to the closest visited node, as FindPath does.
    /// </summary>
    public static Result FindPathAnyAngle(
        Buffers buf, int width, int height,
        int startX, int startY, int targetX, int targetY,
        Func<int, int, bool> isWalkable, float clearance,
        int maxIterations, List<Vector2Int> outTilePath)
    {
        int gen = BeginSearch(buf, width, height);
        int startIdx = startY * width + startX;
        int targetIdx = targetY * width + targetX;

        if (startIdx == targetIdx)
        {
            outTilePath?.Add(new Vector2Int(startX, startY));
            return new Result { found = true, exactTarget = true, cost = 0f };
        }

        buf.generation[startIdx] = gen;
        buf.gScore[startIdx] = 0;
        buf.parent[startIdx] = -1;
        int startH = EuclidInt(startX, startY, targetX, targetY);
        HeapPush(buf, startIdx, ComposeKey(startH, startH));

        int closestIdx = -1;
        int closestH = int.MaxValue;
        int iterations = 0;

        while (buf.heapCount > 0 && iterations < maxIterations)
        {
            iterations++;
            int s = HeapPop(buf);
            int sx = s % width, sy = s / width;

            if (s != startIdx)
            {
                // Lazy step: the parent was assumed visible when s was queued; verify it now, and if the
                // straight segment is blocked, re-attach s to its cheapest already-closed grid neighbour.
                int p = buf.parent[s];
                int pdx = p % width - sx, pdy = p / width - sy;
                // A grid-neighbour parent was already checked as a legal 8-neighbour step when queued.
                bool adjacent = pdx >= -1 && pdx <= 1 && pdy >= -1 && pdy <= 1;
                if (!adjacent && !ClearLine(p % width + 0.5f, p / width + 0.5f, sx + 0.5f, sy + 0.5f, clearance, isWalkable))
                {
                    int bestG = int.MaxValue, bestP = p;
                    for (int i = 0; i < 8; i++)
                    {
                        int nx = sx + Dx[i], ny = sy + Dy[i];
                        if (nx < 0 || nx >= width || ny < 0 || ny >= height || !isWalkable(nx, ny)) continue;
                        if (i >= 4 && PathCostPolicy.IsCornerCutting(sx, sy, nx, ny, isWalkable)) continue;
                        int nIdx = ny * width + nx;
                        if (buf.generation[nIdx] != gen || buf.heapPos[nIdx] != -1) continue;
                        int g = buf.gScore[nIdx] + ((i >= 4) ? PathCostPolicy.DiagonalCostInt : PathCostPolicy.OrthogonalCostInt);
                        if (g < bestG) { bestG = g; bestP = nIdx; }
                    }
                    if (bestG != int.MaxValue)
                    {
                        buf.gScore[s] = bestG;
                        buf.parent[s] = bestP;
                    }
                }

                int hToTarget = EuclidInt(sx, sy, targetX, targetY);
                if (hToTarget < closestH)
                {
                    closestH = hToTarget;
                    closestIdx = s;
                }
            }

            if (s == targetIdx)
            {
                ReconstructPath(buf, width, startIdx, targetIdx, outTilePath);
                return new Result { found = true, exactTarget = true, cost = buf.gScore[s] / (float)PathCostPolicy.OrthogonalCostInt };
            }

            int from = (s == startIdx) ? startIdx : buf.parent[s];
            int fx = from % width, fy = from / width;
            for (int i = 0; i < 8; i++)
            {
                int nx = sx + Dx[i], ny = sy + Dy[i];
                if (nx < 0 || nx >= width || ny < 0 || ny >= height || !isWalkable(nx, ny)) continue;
                if (i >= 4 && PathCostPolicy.IsCornerCutting(sx, sy, nx, ny, isWalkable)) continue;

                int nIdx = ny * width + nx;
                bool seen = buf.generation[nIdx] == gen;
                if (seen && buf.heapPos[nIdx] == -1) continue;

                // Straight from s's parent (visibility checked lazily on pop), or the plain grid step from s
                // when that is already cheaper (a blocked shortcut then never costs more than the octile route).
                int tentativeG = buf.gScore[from] + EuclidInt(fx, fy, nx, ny);
                int via = from;
                int gridG = buf.gScore[s] + ((i >= 4) ? PathCostPolicy.DiagonalCostInt : PathCostPolicy.OrthogonalCostInt);
                if (gridG < tentativeG) { tentativeG = gridG; via = s; }
                int h = EuclidInt(nx, ny, targetX, targetY);
                if (!seen)
                {
                    buf.generation[nIdx] = gen;
                    buf.gScore[nIdx] = tentativeG;
                    buf.parent[nIdx] = via;
                    HeapPush(buf, nIdx, ComposeKey(tentativeG + h, h));
                }
                else if (tentativeG < buf.gScore[nIdx])
                {
                    buf.gScore[nIdx] = tentativeG;
                    buf.parent[nIdx] = via;
                    HeapDecreaseKey(buf, nIdx, ComposeKey(tentativeG + h, h));
                }
            }
        }

        if (closestIdx != -1)
        {
            ReconstructPath(buf, width, startIdx, closestIdx, outTilePath);
            return new Result { found = true, exactTarget = false, cost = buf.gScore[closestIdx] / (float)PathCostPolicy.OrthogonalCostInt };
        }

        return new Result { found = false, exactTarget = false, cost = -1f };
    }

    /// <summary>
    /// True if the segment between two points in tile space (tile (x, y) covers [x, x+1) × [y, y+1),
    /// its centre is x + 0.5) and a strip <paramref name="clearance"/> tiles to each side of it touch
    /// only walkable tiles. With clearance &lt; 0.5 the centre line plus the two edge lines cover the
    /// whole strip, because no tile fits between lines less than one tile apart.
    /// </summary>
    public static bool ClearLine(float x0, float y0, float x1, float y1, float clearance, Func<int, int, bool> isWalkable)
    {
        if (!TraverseLine(x0, y0, x1, y1, isWalkable)) return false;
        float dx = x1 - x0, dy = y1 - y0;
        float len = Mathf.Sqrt(dx * dx + dy * dy);
        if (clearance <= 0f || len < 1e-4f) return true;
        float ox = -dy / len * clearance, oy = dx / len * clearance;
        return TraverseLine(x0 + ox, y0 + oy, x1 + ox, y1 + oy, isWalkable)
            && TraverseLine(x0 - ox, y0 - oy, x1 - ox, y1 - oy, isWalkable);
    }

    // Amanatides–Woo walk over every tile the segment passes through. Passing exactly through a tile
    // corner checks both side tiles, matching the diagonal corner-cutting rule.
    private static bool TraverseLine(float x0, float y0, float x1, float y1, Func<int, int, bool> isWalkable)
    {
        int x = Mathf.FloorToInt(x0), y = Mathf.FloorToInt(y0);
        int ex = Mathf.FloorToInt(x1), ey = Mathf.FloorToInt(y1);
        if (!isWalkable(x, y)) return false;

        float dx = x1 - x0, dy = y1 - y0;
        int stepX = dx > 0f ? 1 : (dx < 0f ? -1 : 0);
        int stepY = dy > 0f ? 1 : (dy < 0f ? -1 : 0);
        float tDeltaX = stepX != 0 ? 1f / Mathf.Abs(dx) : float.PositiveInfinity;
        float tDeltaY = stepY != 0 ? 1f / Mathf.Abs(dy) : float.PositiveInfinity;
        float tMaxX = stepX > 0 ? (x + 1 - x0) * tDeltaX : (stepX < 0 ? (x0 - x) * tDeltaX : float.PositiveInfinity);
        float tMaxY = stepY > 0 ? (y + 1 - y0) * tDeltaY : (stepY < 0 ? (y0 - y) * tDeltaY : float.PositiveInfinity);

        int guard = Mathf.Abs(ex - x) + Mathf.Abs(ey - y) + 2;
        while ((x != ex || y != ey) && guard-- > 0)
        {
            if (Mathf.Abs(tMaxX - tMaxY) < 1e-5f)
            {
                if (!isWalkable(x + stepX, y) || !isWalkable(x, y + stepY)) return false;
                x += stepX; y += stepY;
                tMaxX += tDeltaX; tMaxY += tDeltaY;
            }
            else if (tMaxX < tMaxY) { x += stepX; tMaxX += tDeltaX; }
            else { y += stepY; tMaxY += tDeltaY; }
            if (!isWalkable(x, y)) return false;
        }
        return isWalkable(ex, ey);
    }

    private static int EuclidInt(int x0, int y0, int x1, int y1)
    {
        int dx = x1 - x0, dy = y1 - y0;
        return (int)(Mathf.Sqrt(dx * dx + dy * dy) * PathCostPolicy.OrthogonalCostInt);
    }

    private static int BeginSearch(Buffers buf, int width, int height)
    {
        buf.EnsureSize(width, height);
        if (buf.currentGeneration == int.MaxValue)
        {
            // Wrapping would eventually reuse a stamp still stored in generation[] and read stale scores.
            Array.Clear(buf.generation, 0, buf.generation.Length);
            buf.currentGeneration = 0;
        }
        buf.heapCount = 0;
        return ++buf.currentGeneration;
    }

    // h in the low 32 bits: a decimal scale (1e5) was smaller than h on maps over 100 tiles, letting h
    // leak into the f ordering.
    private static long ComposeKey(int fCost, int hCost) => ((long)fCost << 32) | (uint)hCost;

    private static void ReconstructPath(Buffers buf, int width, int startIdx, int endIdx, List<Vector2Int> outTilePath)
    {
        if (outTilePath == null) return;
        int count = 1;
        for (int idx = endIdx; idx != startIdx; idx = buf.parent[idx]) count++;

        int baseCount = outTilePath.Count;
        for (int i = 0; i < count; i++) outTilePath.Add(default);

        int cur = endIdx;
        for (int i = baseCount + count - 1; i >= baseCount; i--)
        {
            outTilePath[i] = new Vector2Int(cur % width, cur / width);
            cur = buf.parent[cur];
        }
    }

    // ---- Binary min-heap over grid indices, keyed by heapKey[idx] ----

    private static void HeapPush(Buffers buf, int idx, long key)
    {
        buf.heapKey[idx] = key;
        int pos = buf.heapCount++;
        buf.heapArr[pos] = idx;
        buf.heapPos[idx] = pos;
        SiftUp(buf, pos);
    }

    private static void HeapDecreaseKey(Buffers buf, int idx, long key)
    {
        buf.heapKey[idx] = key;
        SiftUp(buf, buf.heapPos[idx]);
    }

    private static int HeapPop(Buffers buf)
    {
        int rootIdx = buf.heapArr[0];
        buf.heapPos[rootIdx] = -1;
        buf.heapCount--;
        if (buf.heapCount > 0)
        {
            int last = buf.heapArr[buf.heapCount];
            buf.heapArr[0] = last;
            buf.heapPos[last] = 0;
            SiftDown(buf, 0);
        }
        return rootIdx;
    }

    private static void SiftUp(Buffers buf, int pos)
    {
        while (pos > 0)
        {
            int parentPos = (pos - 1) / 2;
            if (buf.heapKey[buf.heapArr[parentPos]] <= buf.heapKey[buf.heapArr[pos]]) break;
            Swap(buf, pos, parentPos);
            pos = parentPos;
        }
    }

    private static void SiftDown(Buffers buf, int pos)
    {
        int n = buf.heapCount;
        while (true)
        {
            int left = pos * 2 + 1;
            int right = left + 1;
            int smallest = pos;
            if (left < n && buf.heapKey[buf.heapArr[left]] < buf.heapKey[buf.heapArr[smallest]]) smallest = left;
            if (right < n && buf.heapKey[buf.heapArr[right]] < buf.heapKey[buf.heapArr[smallest]]) smallest = right;
            if (smallest == pos) break;
            Swap(buf, pos, smallest);
            pos = smallest;
        }
    }

    private static void Swap(Buffers buf, int posA, int posB)
    {
        int idxA = buf.heapArr[posA];
        int idxB = buf.heapArr[posB];
        buf.heapArr[posA] = idxB;
        buf.heapArr[posB] = idxA;
        buf.heapPos[idxA] = posB;
        buf.heapPos[idxB] = posA;
    }
}
