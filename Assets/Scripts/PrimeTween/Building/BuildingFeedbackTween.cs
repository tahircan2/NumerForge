using PrimeTween;
using UnityEngine;

// Presentation only: scale pops on a building's visual/ghost/rubble transform. The target owns the tween, so
// destroying it (restage, collapse, ghost cancel) ends it; a new pop on the same transform replaces the old one.
public static class BuildingFeedbackTween
{
    public static void Pop(Transform t, float from, float duration, Ease ease = Ease.OutQuad, bool yOnly = false)
    {
        if (t == null) return;
        Tween.StopAll(onTarget: t);
        Vector3 rest = t.localScale;
        Tween.Custom(t, new TweenSettings<float>(from, 1f, PrimeTweenDefaults.World(duration, ease)), (tr, k) =>
            tr.localScale = yOnly ? new Vector3(rest.x, rest.y * k, rest.z) : rest * k);
    }

    public static void Preview(Transform ghost) => Pop(ghost, 0.85f, PrimeTweenDefaults.UiNormal, Ease.OutBack);
    public static void PreviewInvalid(Transform ghost) => Pop(ghost, 1.06f, PrimeTweenDefaults.UiFast);
    public static void ConstructionStep(Transform visual) => Pop(visual, 0.94f, PrimeTweenDefaults.UiNormal);
    public static void Complete(Transform visual) => Pop(visual, 0.85f, PrimeTweenDefaults.Camera, Ease.OutBack);
    public static void Damage(Transform visual) => Pop(visual, 0.97f, PrimeTweenDefaults.Impact);
    public static void Collapse(Transform rubble) => Pop(rubble, 0.3f, PrimeTweenDefaults.Camera, Ease.OutBounce, yOnly: true);

    /// <summary>A destroyed building's detached model falls into its dust: slow start, leaning a few degrees, then gone.</summary>
    public static void Sink(Transform visual, float depth)
    {
        if (visual == null) return;
        Tween.StopAll(onTarget: visual);
        Vector3 from = visual.position;
        Quaternion rest = visual.rotation;
        Vector3 axis = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.right;
        Tween.Custom(visual, new TweenSettings<float>(0f, 1f, PrimeTweenDefaults.World(1.6f, Ease.InQuad)), (t, k) =>
        {
            t.position = from + Vector3.down * (depth * k);
            t.rotation = Quaternion.AngleAxis(8f * k, axis) * rest;
        }).OnComplete(visual, t => Object.Destroy(t.gameObject));
    }
}
