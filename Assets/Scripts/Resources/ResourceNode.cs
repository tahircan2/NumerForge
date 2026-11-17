using System.Collections.Generic;
using UnityEngine;

public class ResourceNode : MonoBehaviour
{
    [Header("Resource Config")]
    public ResourceType resourceType = ResourceType.Food;
    public int amountRemaining = 500;
    public int maxAmount = 500;

    [Header("Farm (renewable, owned)")]
    public bool renewable;             // never depletes: a farm
    public string ownerTeam;           // null = wild node anyone may work; set = only that team's workers
    public int maxGatherers;           // 0 = unlimited
    public float gatherYield = 1f;     // share of the requested amount that is delivered (fractions carry over)
    public int reseedWood;             // farm field: wood the owner pays to re-sow it once empty
    public float reseedSeconds;        // > 0 marks a re-sowable farm field (never deactivated, refilled after sowing)

    private float carry;
    private readonly Dictionary<WorkerUnit, float> occupants = new Dictionary<WorkerUnit, float>();
    private const float OccupancyHold = 0.75f;   // a worker that has not touched the node for this long has left it

    public bool IsField => reseedSeconds > 0f;
    public bool IsDepleted => !renewable && !IsField && amountRemaining <= 0;
    [System.NonSerialized] public float sowEnd;   // host: Time.time the sowing under way finishes (0 = none)
    public float SowingSecondsLeft => Mathf.Max(0f, sowEnd - Time.time);

    public bool UsableBy(string teamId) => string.IsNullOrEmpty(ownerTeam) || ownerTeam == teamId;

    public bool IsFull { get { Prune(); return maxGatherers > 0 && occupants.Count >= maxGatherers; } }
    public int GathererCount { get { Prune(); return occupants.Count; } }

    /// <summary>Claims a working slot (or keeps one); false when every slot is held by another worker.</summary>
    public bool TryOccupy(WorkerUnit worker)
    {
        if (maxGatherers <= 0) return true;
        Prune();
        if (!occupants.ContainsKey(worker) && occupants.Count >= maxGatherers) return false;
        occupants[worker] = Time.time;
        return true;
    }

    private void Prune()
    {
        if (occupants.Count == 0) return;
        List<WorkerUnit> gone = null;
        foreach (var kv in occupants)
            if (kv.Key == null || Time.time - kv.Value > OccupancyHold) (gone ??= new List<WorkerUnit>()).Add(kv.Key);
        if (gone != null) foreach (var w in gone) occupants.Remove(w);
    }

    public int Gather(int amountRequested)
    {
        if (IsDepleted) return 0;

        if (IsField && amountRemaining <= 0 && !Sow()) return 0;
        if (renewable || IsField)
        {
            carry += amountRequested * gatherYield;
            int whole = Mathf.FloorToInt(carry);
            carry -= whole;
            if (renewable) return whole;
            whole = Mathf.Min(whole, amountRemaining);
            amountRemaining -= whole;
            return whole;
        }

        int gathered = Mathf.Min(amountRequested, amountRemaining);
        amountRemaining -= gathered;

        if (amountRemaining <= 0)
        {
            amountRemaining = 0;
            OnDepleted();
        }

        return gathered;
    }

    // Host: the worker on an empty field re-sows it as soon as the owner can pay; it yields again after reseedSeconds.
    private bool Sow()
    {
        if (sowEnd > 0f)
        {
            if (Time.time < sowEnd) return false;
            sowEnd = 0f;
            amountRemaining = maxAmount;
            return true;
        }
        var eco = PlayerEconomy.Instance;
        if (eco == null || !eco.DeductResources(new ResourceCost { wood = reseedWood }, 0, ownerTeam)) return false;
        sowEnd = Time.time + reseedSeconds;
        return false;
    }

    private void OnDepleted()
    {
        Debug.Log($"[ResourceNode] {resourceType} node depleted.");
        FogOfWarManager.Instance?.LeaveResourceGhost(this);
        // G8-4: Unregister from FogRegistry when resource is exhausted
        FogOfWarManager.UnregisterResource(this);
        gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        // G8-4: Unregister on any destroy path (scene reload, reroll, etc.)
        FogOfWarManager.UnregisterResource(this);
    }
}
