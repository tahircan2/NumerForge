using UnityEngine;

public enum BuildingStage { Construction1, Construction2, Construction3, Normal, Damaged, Heavy }

/// <summary>
/// Picks the building's visual stage from gameplay state that host and client already share (construction flag and
/// progress, HP), so a network client shows the same stage with no extra synced field. Restages only on change.
/// </summary>
public class BuildingStageView : MonoBehaviour
{
    private Building building;
    private int shown = -1;
    private float lastProgress, nextSpark;
    private int lastHealth = -1;

    public void Refresh()
    {
        shown = -1;
        LateUpdate();
    }

    public static BuildingStage StageOf(Building b)
    {
        if (b.IsUnderConstruction) return (BuildingStage)Mathf.Min(2, (int)(b.ConstructionProgress * 3f));
        float hp = (float)b.currentHealth / Mathf.Max(1, b.maxHealth);
        return hp > 0.75f ? BuildingStage.Normal : hp > 0.5f ? BuildingStage.Damaged : BuildingStage.Heavy;
    }

    private void LateUpdate()
    {
        if (building == null) building = GetComponent<Building>();
        if (building == null || building.IsDestroyed || WorldDecorator.Instance == null) return;
        // Out of the local player's sight an enemy building keeps its last-seen stage: no restage, sparks or hit tween.
        if (FogOfWarManager.Instance != null && !FogOfWarManager.Instance.ShowsLive(building))
        {
            lastHealth = building.currentHealth;
            return;
        }
        float size = Building.FootprintBounds(building.buildingType, Vector3.zero).size.x;
        Vector3 pos = building.transform.position;

        // Rising progress means a worker is building (the client sees it from synced ConstructionWork).
        if (building.IsUnderConstruction)
        {
            float progress = building.ConstructionProgress;
            if (progress > lastProgress && Time.time >= nextSpark)
            {
                nextSpark = Time.time + 0.7f;
                Vector2 off = Random.insideUnitCircle * size * 0.35f;
                VfxPool.Play("Hammer_Spark", pos + new Vector3(off.x, 1f, off.y));
            }
            lastProgress = progress;
        }

        var stage = StageOf(building);
        bool hit = lastHealth >= 0 && building.currentHealth < lastHealth;
        lastHealth = building.currentHealth;
        if ((int)stage == shown)
        {
            if (hit) BuildingFeedbackTween.Damage(building.transform.Find("VisualRoot"));
            return;
        }
        bool completed = shown >= 0 && shown <= (int)BuildingStage.Construction3 && stage > BuildingStage.Construction3;
        shown = (int)stage;
        WorldDecorator.Instance.ApplyBuildingStage(building, stage);
        var visual = building.transform.Find("VisualRoot");
        if (completed) BuildingFeedbackTween.Complete(visual);
        else if (stage <= BuildingStage.Construction3) BuildingFeedbackTween.ConstructionStep(visual);
        else if (hit) BuildingFeedbackTween.Damage(visual);
        if (completed) VfxPool.Play("Building_Complete", pos, size / 3f);
        else if (stage <= BuildingStage.Construction3) VfxPool.Play("Construction_Dust", pos, size / 3f * 0.4f);
    }
}
