using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BridgeCrossing — Manages arched bridge deck traversal.
/// Evaluates a smooth parabolic arch y(t) = 4 * H * t * (1 - t)
/// matching the 3D bridge asset's own measured curvature (see MapVisualBuilder.BuildBridges).
/// </summary>
public class BridgeCrossing : MonoBehaviour
{
    private static readonly List<BridgeCrossing> activeBridges = new List<BridgeCrossing>();
    public static IReadOnlyList<BridgeCrossing> ActiveBridges => activeBridges;

    public Vector3 southPos;
    public Vector3 northPos;
    public float halfWidth = 2.0f;
    public float maxArchHeight = 0.95f;

    // How far past each bank tile (in world units) the deck-height corridor still applies, so units
    // stay glued to the bridge's own flat touchdown height while stepping onto/off the physical
    // model's overhang instead of snapping to the (possibly still-sloped/low) riverbank terrain
    // sample one step too early. Set dynamically to one map cell by MapVisualBuilder.BuildBridges.
    public float approachMargin = 1.0f;

    // Keeps a walking unit's center this far inside the rails so it doesn't clip through them.
    private const float DeckEdgeBuffer = 0.35f;

    private void OnEnable()
    {
        if (!activeBridges.Contains(this))
        {
            activeBridges.Add(this);
        }
    }

    private void OnDisable()
    {
        activeBridges.Remove(this);
    }

    /// <summary>
    /// Shared corridor test: projects worldPos onto the south-north span (extended by
    /// approachMargin at each end) and returns the clamped [0,1] position along it plus the
    /// lateral distance from the span line. False if worldPos is beyond the extended span.
    /// </summary>
    private bool TryGetCorridor(Vector3 worldPos, out float clampedT, out float lateralDist, out Vector3 closestOnSpanFlat)
    {
        clampedT = 0f;
        lateralDist = 0f;
        closestOnSpanFlat = southPos;

        Vector3 span = northPos - southPos;
        span.y = 0f;
        float spanLenSq = span.sqrMagnitude;
        if (spanLenSq < 0.001f) return false;

        Vector3 toPoint = worldPos - southPos;
        toPoint.y = 0f;

        float proj = Vector3.Dot(toPoint, span) / spanLenSq;
        float marginT = approachMargin / Mathf.Sqrt(spanLenSq);
        if (proj < -marginT || proj > 1f + marginT) return false;

        closestOnSpanFlat = southPos + span * proj;
        closestOnSpanFlat.y = 0f;
        lateralDist = Vector3.Distance(new Vector3(worldPos.x, 0f, worldPos.z), closestOnSpanFlat);

        // Broad-phase reject: bridges only differ in their span DIRECTION, so two bridges running
        // parallel (e.g. both roughly north-south, offset in X) can have overlapping Z ranges even
        // though they sit many meters apart in X. Without this, a position merely sharing this
        // bridge's longitudinal range — regardless of how far sideways it actually is — still
        // "matched" the corridor, and TryClampLateral would then teleport it onto this bridge's
        // deck edge from clear across the map (observed: a unit near the center bridge got snapped
        // onto the east bridge's railing). This caps how far off-axis this bridge can still claim a
        // position, well beyond a single frame's separation-force drift but nowhere near another
        // bridge's own footprint.
        const float lateralDetectionLimit = 2.5f;
        if (lateralDist > halfWidth + lateralDetectionLimit) return false;

        clampedT = Mathf.Clamp01(proj);
        return true;
    }

    /// <summary>
    /// Checks if a position is within this bridge corridor, and if so, computes the absolute deck
    /// surface Y: the straight bank-to-bank baseline (NOT the riverbed terrain height, which dips
    /// deep under the bridge) plus the parabolic arch on top of it.
    /// </summary>
    public bool TryGetSurfaceY(Vector3 worldPos, out float surfaceY)
    {
        surfaceY = 0f;
        if (!TryGetCorridor(worldPos, out float t, out float lateralDist, out _)) return false;
        if (lateralDist > halfWidth) return false;

        float baseline = Mathf.Lerp(southPos.y, northPos.y, t);
        // Parabolic arch formula: y(t) = 4 * H * t * (1 - t)
        float archHeight = 4f * maxArchHeight * t * (1f - t);
        surfaceY = baseline + archHeight;
        return true;
    }

    /// <summary>
    /// If worldPos has drifted past the deck's usable half-width (e.g. from unit separation
    /// pushes), returns a corrected position pulled back onto the deck. False if already inside.
    /// </summary>
    public bool TryClampLateral(Vector3 worldPos, out Vector3 clampedPos)
    {
        clampedPos = worldPos;
        if (!TryGetCorridor(worldPos, out _, out float lateralDist, out Vector3 closestOnSpanFlat)) return false;

        float maxLateral = Mathf.Max(0.1f, halfWidth - DeckEdgeBuffer);
        if (lateralDist <= maxLateral) return false;

        Vector3 flat = new Vector3(worldPos.x, 0f, worldPos.z);
        Vector3 dir = (flat - closestOnSpanFlat).normalized;
        Vector3 clampedFlat = closestOnSpanFlat + dir * maxLateral;
        clampedPos = new Vector3(clampedFlat.x, worldPos.y, clampedFlat.z);
        return true;
    }

    /// <summary>
    /// Global helper: absolute deck surface Y at a world position, if it lies on any active bridge.
    /// </summary>
    public static bool TryGetBridgeSurfaceY(Vector3 worldPos, out float surfaceY)
    {
        for (int i = 0; i < activeBridges.Count; i++)
        {
            if (activeBridges[i] != null && activeBridges[i].TryGetSurfaceY(worldPos, out surfaceY))
            {
                return true;
            }
        }
        surfaceY = 0f;
        return false;
    }

    /// <summary>
    /// Global helper: pulls worldPos back onto whichever active bridge's deck it has drifted off
    /// the side of. Returns worldPos unchanged if it isn't on any bridge or is already within bounds.
    /// </summary>
    public static Vector3 ClampToNearestBridge(Vector3 worldPos)
    {
        for (int i = 0; i < activeBridges.Count; i++)
        {
            if (activeBridges[i] != null && activeBridges[i].TryClampLateral(worldPos, out Vector3 clamped))
            {
                return clamped;
            }
        }
        return worldPos;
    }
}
