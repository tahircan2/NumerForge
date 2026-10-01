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
}
