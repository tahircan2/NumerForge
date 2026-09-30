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
        var stage = StageOf(building);
        if ((int)stage == shown) return;
        shown = (int)stage;
        WorldDecorator.Instance.ApplyBuildingStage(building, stage);
    }
}
