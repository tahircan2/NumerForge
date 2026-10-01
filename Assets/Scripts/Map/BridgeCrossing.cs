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

    // How far past each bank tile (in world units) the deck corridor still applies, so units are
    // still recognized as "approaching/leaving this bridge" while stepping onto/off the physical
    // model's overhang. Set dynamically to one map cell by MapVisualBuilder.BuildBridges.
    public float approachMargin = 1.0f;

    // Keeps a walking unit's center this far inside the rails so it doesn't clip through them.
    private const float DeckEdgeBuffer = 0.8f;

    // How far off-axis (in world units, beyond halfWidth) a position can be and still count as
    // "near this bridge" at all. Broad-phase only — see TryProjectOntoSpan.
    private const float LateralDetectionLimit = 2.5f;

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
    /// approachMargin at each end). rawProj is UNCLAMPED (can be &lt;0 or &gt;1 within the margin) so
    /// callers can tell the difference between "on the deck" and "on the approach apron". False if
    /// worldPos is beyond the extended span, or too far sideways to plausibly belong to this bridge.
    /// </summary>
    private bool TryProjectOntoSpan(Vector3 worldPos, out float rawProj, out float marginT, out float lateralDist, out Vector3 closestOnSpanFlat)
    {
        rawProj = 0f;
        marginT = 0f;
        lateralDist = 0f;
        closestOnSpanFlat = southPos;

        Vector3 span = northPos - southPos;
        span.y = 0f;
        float spanLenSq = span.sqrMagnitude;
        if (spanLenSq < 0.001f) return false;
        float spanLen = Mathf.Sqrt(spanLenSq);

        Vector3 toPoint = worldPos - southPos;
        toPoint.y = 0f;

        rawProj = Vector3.Dot(toPoint, span) / spanLenSq;
        marginT = approachMargin / spanLen;
        if (rawProj < -marginT || rawProj > 1f + marginT) return false;

        closestOnSpanFlat = southPos + span * rawProj;
        closestOnSpanFlat.y = 0f;
        lateralDist = Vector3.Distance(new Vector3(worldPos.x, 0f, worldPos.z), closestOnSpanFlat);

        // Broad-phase reject: bridges only differ in their span DIRECTION, so two bridges running
        // parallel (e.g. both roughly north-south, offset in X) can have overlapping Z ranges even
        // though they sit many meters apart in X. Without this a position merely sharing this
        // bridge's longitudinal range — regardless of how far sideways it actually is — would still
        // "match" the corridor (observed: a unit near the center bridge got teleported onto the east
        // bridge's railing by TryClampLateral).
        if (lateralDist > halfWidth + LateralDetectionLimit) return false;

        return true;
    }

    /// <summary>
    /// Checks if a position is within this bridge corridor, and if so, computes the deck surface Y.
    /// Over the actual span (t in [0,1]): the straight bank-to-bank baseline (NOT the riverbed
    /// terrain height, which dips deep under the bridge) plus the parabolic arch on top of it.
    /// On the approach apron just past each end (t outside [0,1], within approachMargin): smoothly
    /// blends from the real terrain height at the outer edge of the margin down to this bridge's own
    /// bank-anchored height — a flat plateau there used to cause a visible dip-then-rise as units
    /// stepped onto/off the deck, because the terrain naturally keeps sloping toward the bank tile
    /// while the old flat value didn't move to match it.
    /// </summary>
    public bool TryGetSurfaceY(Vector3 worldPos, out float surfaceY)
    {
        surfaceY = 0f;
        if (!TryProjectOntoSpan(worldPos, out float proj, out float marginT, out float lateralDist, out _)) return false;
        if (lateralDist > halfWidth) return false;

        if (proj < 0f || proj > 1f)
        {
            float outsideAmount = proj < 0f ? -proj : proj - 1f;
            float blendToBank = marginT > 0.0001f ? Mathf.Clamp01(1f - outsideAmount / marginT) : 0f;
            float bankY = proj < 0f ? southPos.y : northPos.y;
            float terrainY = MapVisualBuilder.GetTerrainHeightAtWorld(worldPos);
            surfaceY = Mathf.Lerp(terrainY, bankY, blendToBank);
            return true;
        }

        float baseline = Mathf.Lerp(southPos.y, northPos.y, proj);
        // Parabolic arch formula: y(t) = 4 * H * t * (1 - t)
        float archHeight = 4f * maxArchHeight * proj * (1f - proj);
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
        if (!TryProjectOntoSpan(worldPos, out float rawProj, out _, out float lateralDist, out Vector3 closestOnSpanFlat)) return false;

        // M8: only pull a position sideways onto the deck axis while it is actually ON the deck
        // (0 <= t <= 1). Without this, a unit merely standing on the riverbank within the bridge's
        // approach-margin corridor — never intending to cross — could get yanked up to 2.5m toward
        // the deck's centerline just for sharing its longitudinal range.
        if (rawProj < 0f || rawProj > 1f) return false;

        float maxLateral = Mathf.Max(0.1f, halfWidth - DeckEdgeBuffer);
        if (lateralDist <= maxLateral) return false;

        Vector3 flat = new Vector3(worldPos.x, 0f, worldPos.z);
        Vector3 dir = (flat - closestOnSpanFlat).normalized;
        Vector3 clampedFlat = closestOnSpanFlat + dir * maxLateral;
        clampedPos = new Vector3(clampedFlat.x, worldPos.y, clampedFlat.z);
        return true;
    }

    /// <summary>Sideways push toward the deck centreline, growing as a unit nears either rail (0 within the middle third).</summary>
    public static Vector3 InwardPush(Vector3 worldPos)
    {
        for (int i = 0; i < activeBridges.Count; i++)
        {
            var b = activeBridges[i];
            if (b == null || !b.TryProjectOntoSpan(worldPos, out float raw, out _, out float lateral, out Vector3 onSpan) || raw < 0f || raw > 1f) continue;
            Vector3 flat = new Vector3(worldPos.x, 0f, worldPos.z);
            float k = Mathf.Clamp01((lateral - b.halfWidth * 0.3f) / (b.halfWidth * 0.5f));
            return lateral > 0.01f ? (onSpan - flat).normalized * k : Vector3.zero;
        }
        return Vector3.zero;
    }

    /// <summary>
    /// If worldPos is on this bridge's walkable deck, returns its lengthwise (south-north) axis so
    /// callers can restrict sideways forces (e.g. unit-vs-unit separation) to only push along the
    /// bridge instead of toward the rails — narrow decks then naturally queue units single-file
    /// instead of squeezing them side by side into the railings.
    /// </summary>
    public bool TryGetSpanAxis(Vector3 worldPos, out Vector3 axis)
    {
        axis = Vector3.forward;
        if (!TryProjectOntoSpan(worldPos, out _, out _, out float lateralDist, out _)) return false;
        if (lateralDist > halfWidth) return false;

        Vector3 span = northPos - southPos;
        span.y = 0f;
        axis = span.normalized;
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

    /// <summary>
    /// Global helper: the walkable-deck span axis at worldPos, if any active bridge claims it.
    /// </summary>
    public static bool TryGetBridgeSpanAxis(Vector3 worldPos, out Vector3 axis)
    {
        for (int i = 0; i < activeBridges.Count; i++)
        {
            if (activeBridges[i] != null && activeBridges[i].TryGetSpanAxis(worldPos, out axis))
            {
                return true;
            }
        }
        axis = Vector3.forward;
        return false;
    }
}
