using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BridgeCrossing — Manages arched bridge deck traversal.
/// Evaluates a smooth parabolic arch y(t) = 4 * H * t * (1 - t)
/// matching the 3D bridge asset curvature.
/// </summary>
public class BridgeCrossing : MonoBehaviour
{
    private static readonly List<BridgeCrossing> activeBridges = new List<BridgeCrossing>();
    public static IReadOnlyList<BridgeCrossing> ActiveBridges => activeBridges;

    public Vector3 southPos;
    public Vector3 northPos;
    public float halfWidth = 2.0f;
    public float maxArchHeight = 0.95f;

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
    /// Checks if a position is within this bridge corridor, and if so, computes the parabolic arch height.
    /// </summary>
    public bool TryGetArchHeight(Vector3 unitPos, out float archHeight)
    {
        archHeight = 0f;

        Vector3 span = northPos - southPos;
        span.y = 0f;
        float spanLenSq = span.sqrMagnitude;
        if (spanLenSq < 0.001f) return false;

        Vector3 toUnit = unitPos - southPos;
        toUnit.y = 0f;

        float proj = Vector3.Dot(toUnit, span) / spanLenSq;

        // Bridge approach margin [-0.05, 1.05]
        if (proj < -0.05f || proj > 1.05f) return false;

        Vector3 closestOnSpan = southPos + span * proj;
        closestOnSpan.y = 0f;
        float lateralDist = Vector3.Distance(new Vector3(unitPos.x, 0f, unitPos.z), closestOnSpan);

        if (lateralDist > halfWidth) return false;

        float t = Mathf.Clamp01(proj);
        // Parabolic arch formula: y(t) = 4 * H * t * (1 - t)
        archHeight = 4f * maxArchHeight * t * (1f - t);
        return true;
    }

    /// <summary>
    /// Global helper to compute bridge arch offset for any unit position.
    /// </summary>
    public static float GetBridgeArchOffset(Vector3 unitPos)
    {
        for (int i = 0; i < activeBridges.Count; i++)
        {
            if (activeBridges[i] != null && activeBridges[i].TryGetArchHeight(unitPos, out float h))
            {
                return h;
            }
        }
        return 0f;
    }
}
