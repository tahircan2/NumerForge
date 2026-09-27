using System.Collections.Generic;
using UnityEngine;

/// <summary>Academy — researches ages and technologies (technologies.json) over their researchTime.
/// Cost is paid when queued (PlayerEconomy.Research); the effect lands via CompleteResearch.</summary>
public class Academy : Building
{
    private readonly List<GameData.TechDef> researchQueue = new List<GameData.TechDef>();
    private float researchTimer;

    public GameData.TechDef CurrentResearch => researchQueue.Count > 0 ? researchQueue[0] : null;
    public int ResearchQueueCount => researchQueue.Count;
    public float ResearchProgress => CurrentResearch == null ? 0f : Mathf.Clamp01(1f - researchTimer / Mathf.Max(0.01f, ResearchTime(CurrentResearch)));
    public bool IsResearchQueued(string techKey) => researchQueue.Exists(t => t.key == techKey);

    protected override void Awake()
    {
        buildingType = BuildingType.Academy;
        base.Awake();
    }

    public void EnqueueResearch(GameData.TechDef tech)
    {
        researchQueue.Add(tech);
        if (researchQueue.Count == 1) researchTimer = ResearchTime(tech);
    }

    protected override void Update()
    {
        base.Update();
        if (IsDestroyed || researchQueue.Count == 0) return;

        researchTimer -= Time.deltaTime;
        if (researchTimer > 0) return;

        var done = researchQueue[0];
        researchQueue.RemoveAt(0);
        PlayerEconomy.Instance.CompleteResearch(done, teamId);
        if (researchQueue.Count > 0) researchTimer = ResearchTime(researchQueue[0]);
    }

    protected override void DestroyBuilding()
    {
        foreach (var tech in researchQueue) PlayerEconomy.Instance.Refund(tech.cost, 0, teamId);
        researchQueue.Clear();
        base.DestroyBuilding();
    }

    private static float ResearchTime(GameData.TechDef tech) => tech.researchTime / GameData.DevProductionSpeed;
}
