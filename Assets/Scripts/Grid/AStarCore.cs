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
        buf.EnsureSize(width, height);
        if (buf.currentGeneration == int.MaxValue)
        {
            // Wrapping would eventually reuse a stamp still stored in generation[] and read stale scores.
            Array.Clear(buf.generation, 0, buf.generation.Length);
            buf.currentGeneration = 0;
        }
        buf.currentGeneration++;
        int gen = buf.currentGeneration;
        buf.heapCount = 0;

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
