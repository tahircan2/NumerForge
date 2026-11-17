using System;
using System.Collections.Generic;
using UnityEngine;

public class Building : MonoBehaviour
{
    [Header("Building Identity")]
    public string buildingId;
    public string teamId = "Player1";
    public BuildingType buildingType = BuildingType.TownCenter;

    /// <summary>True only for the in-progress construction-site ghost (WorkerUnit); a completed
    /// building never sets this. Single shared flag so every reader of FindObjectsByType&lt;Building&gt;()
    /// (production selection, prerequisite checks, live snapshots) can exclude a site that isn't real yet.</summary>
    public bool IsUnderConstruction;
    [NonSerialized] public AiRequestRouter.ConstructionReceipt constructionReceipt;

    /// <summary>Construction-site progress lives on the site, not a worker, so helpers stack and the
    /// site outlives any single builder. Cancel/refund happens only when the last worker leaves.</summary>
    /// <summary>Share of the build done (0..1). Workers add seconds / current build time, so a production-speed
    /// change alters the rate from now on, never the work already done (it used to finish or roll back a site).</summary>
    public float ConstructionProgress;
    public int ConstructionWorkers;

    // Each grid stamp/clear bumps NavigationRevision and makes moving units re-check their paths, so a
    // footprint is stamped once and cleared once even when several call sites reach it.
    [NonSerialized] public bool ObstacleStamped;
    [NonSerialized] public bool ObstacleCleared;

    [Header("Stats (runtime, initialised from buildings.json in Start)")]
    public int maxHealth;
    public int currentHealth;
    public int armor;
    public ResourceCost cost;

    [Header("Spawn Settings")]
    public Transform spawnPoint;
    public bool HasRallyPoint;
    public Vector3 RallyPoint;
    // Explicit AI destinations belong to the queued unit; null follows the live manual rally.
    protected Queue<(UnitType type, Vector3? target, AiRequestRouter.TrainingReceipt receipt)> buildQueue = new();
    protected float buildTimer;
    protected bool isTraining;

    // Network client: the host's queue length (>= 0 once synced). Display only; the client never trains locally.
    [NonSerialized] public int HostQueueCount = -1;

    public bool IsDestroyed => currentHealth <= 0;
    public bool IsTraining => HostQueueCount >= 0 ? HostQueueCount > 0 : isTraining;
    /// <summary>Seconds until the unit now in production pops out; -1 when idle or on a client (the host sends no timer).</summary>
    [NonSerialized] public float HostTrainEndsAt = -1f;   // client: Time.time when the host's head unit finishes
    [NonSerialized] public UnitType? HostTrainingUnit;
    public float TrainSecondsLeft => HostQueueCount >= 0 ? (HostQueueCount > 0 && HostTrainEndsAt > 0f ? Mathf.Max(0f, HostTrainEndsAt - Time.time) : -1f)
        : isTraining && buildQueue.Count > 0 ? Mathf.Max(0f, buildTimer) : -1f;
    public UnitType? TrainingUnit => HostQueueCount >= 0 ? HostTrainingUnit : buildQueue.Count > 0 ? buildQueue.Peek().type : (UnitType?)null;
    public int QueueCount => HostQueueCount >= 0 ? HostQueueCount : (buildQueue != null ? buildQueue.Count : 0);
    /// <summary>Host: every unit in the production queue, head first (empty on a network client).</summary>
    public UnitType[] QueuedUnits => Array.ConvertAll(buildQueue.ToArray(), order => order.type);
    public event Action<Building> OnBuildingDestroyed;

    // Stats are applied in Awake so a building is never "destroyed" (HP 0) between AddComponent and Start.
    // Subclasses set buildingType in their own Awake before calling base.Awake.
    protected virtual void Awake()
    {
        var d = GameData.GetBuilding(buildingType);
        maxHealth = d.hp;
        currentHealth = d.hp;
        armor = d.armor;
        cost = d.cost;
    }

    protected virtual void Start()
    {
        if (string.IsNullOrEmpty(buildingId))
            buildingId = System.Guid.NewGuid().ToString();

        // Register in FogOfWar Entity Registry (replaces FindObjectsByType every frame)
        FogOfWarManager.RegisterBuilding(this);
        // Stamp this building's footprint locally — much faster than full RefreshGrid
        if (!ObstacleStamped) GridManager.Instance?.StampBuildingObstacle(this);
        var footprint = FootprintBounds(buildingType, transform.position);
        FogOfWarManager.RemoveEnvironmentDecorationsInBounds(footprint);
        StampGround(footprint);
    }

    private void StampGround(Bounds footprint) =>
        TerrainPathGenerator.StampPad(transform.position, new Vector2(footprint.extents.x, footprint.extents.z), 1.4f);

    /// <summary>Host: shoots <paramref name="arrows"/> arrows at the nearest enemy units in buildings.json arrowRange (shared by Town Center and Tower).</summary>
    protected void FireArrows(GameData.BuildingDef def, int arrows, float originHeight)
    {
        var targets = new List<(float d, Unit u)>();
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned || u.teamId == teamId) continue;
            Vector3 off = u.transform.position - transform.position;
            off.y = 0f;
            float distance = off.magnitude;
            if (distance <= def.arrowRange && VisibilityService.IsEnemyVisible(teamId, u.transform.position))
                targets.Add((distance, u));
        }
        if (targets.Count == 0) return;
        targets.Sort((a, b) => a.d.CompareTo(b.d));

        for (int i = 0; i < arrows; i++)
        {
            Unit t = targets[i % targets.Count].u;
            if (t == null || t.IsDead) continue;
            VfxPool.Fly("Arrow", transform.position + Vector3.up * originHeight, t.transform.position + Vector3.up * 0.8f, 24f, 0.4f, "Arrow_Impact");
            t.lastAttackerTeam = teamId;
            t.TakeDamage(CombatSystem.ComputeArrowDamage(transform.position, def.arrowDamage, t));
        }
    }

    protected virtual void Update()
    {
        if (IsDestroyed) return;
        ProcessTrainingQueue();
    }

    protected virtual void ProcessTrainingQueue()
    {
        if (buildQueue.Count == 0 || GameVictoryManager.Instance?.IsGameEnded == true) return;

        buildTimer -= Time.deltaTime;
        if (buildTimer <= 0)
        {
            var order = buildQueue.Dequeue();
            SpawnUnit(order.type, order.target, order.receipt);

            if (buildQueue.Count > 0)
            {
                buildTimer = GetUnitTrainTime(buildQueue.Peek().type);
            }
            else
            {
                isTraining = false;
            }
        }
    }

    /// <summary>World-space AABB of a building type's real buildings.json footprint, centered at
    /// the given point. Used to judge worker arrival/approach against the footprint surface instead
    /// of a fixed radius from the center.</summary>
    public static Bounds FootprintBounds(BuildingType type, Vector3 center)
    {
        float cellSize = GridManager.Instance != null ? GridManager.Instance.nodeRadius * 2f : 1f;
        float size = GameData.GetBuilding(type).footprintTiles * cellSize;
        return new Bounds(center, new Vector3(size, 2f, size));
    }

    /// <summary>
    /// The one way to put a building into the world (start spawn, construction site, completed construction, network
    /// replica, cheat). The body is data: a footprint-sized BoxCollider on an unscaled root. The model is only a
    /// child visual (WorldDecorator), so swapping it never changes the grid, collider or selection shape.
    /// A construction site is a plain Building: no type behaviour (vision, research, forecast) until it is finished.
    /// </summary>
    public static Building Create(BuildingType type, string teamId, Vector3 position, string buildingId = null, bool underConstruction = false)
    {
        var obj = new GameObject($"{teamId}_{type}");
        obj.transform.position = position;
        Vector3 size = FootprintBounds(type, Vector3.zero).size;
        var col = obj.AddComponent<BoxCollider>();
        col.size = size;
        col.center = new Vector3(0f, size.y * 0.5f, 0f);

        // Inactive while adding the component so Awake reads the right buildingType for its stats.
        obj.SetActive(false);
        Building b = underConstruction ? obj.AddComponent<Building>() : type switch
        {
            BuildingType.TownCenter    => obj.AddComponent<TownCenter>(),
            BuildingType.Barracks      => obj.AddComponent<Barracks>(),
            BuildingType.ArcheryRange  => obj.AddComponent<ArcheryRange>(),
            BuildingType.Stable        => obj.AddComponent<Stable>(),
            BuildingType.SiegeWorkshop => obj.AddComponent<SiegeWorkshop>(),
            BuildingType.Observatory   => obj.AddComponent<Observatory>(),
            BuildingType.Academy       => obj.AddComponent<Academy>(),
            BuildingType.House         => obj.AddComponent<House>(),
            BuildingType.GatheringCamp => obj.AddComponent<GatheringCamp>(),
            BuildingType.Farm          => obj.AddComponent<Farm>(),
            BuildingType.Tower         => obj.AddComponent<Tower>(),
            _                          => obj.AddComponent<Building>(),
        };
        b.buildingType = type;
        b.teamId = teamId;
        b.IsUnderConstruction = underConstruction;
        // Id from birth: StampBuildingObstacle registers a new site before Start, and fog lookups key on this id.
        b.buildingId = string.IsNullOrEmpty(buildingId) ? System.Guid.NewGuid().ToString() : buildingId;
        obj.SetActive(true);

        WorldDecorator.Instance?.DecorateBuilding(b);
        return b;
    }

    /// <summary>The unit this building trains (buildings.json "produces"), or null for non-production buildings.</summary>
    public UnitType? ProducedUnit
    {
        get
        {
            var produces = GameData.GetBuilding(buildingType).produces;
            return (produces != null && produces.Length > 0 && Enum.TryParse(produces[0], out UnitType t)) ? t : (UnitType?)null;
        }
    }

    /// <summary>Whether buildings.json lists this unit in the building's "produces".</summary>
    public bool Produces(UnitType type) => Array.IndexOf(GameData.GetBuilding(buildingType).produces ?? Array.Empty<string>(), type.ToString()) >= 0;

    /// <summary>Checks production, age, queue limit, cost and population for training one unit here.</summary>
    public bool CanTrain(UnitType type, out string reason)
    {
        var ud = GameData.GetUnit(type);
        var eco = PlayerEconomy.Instance.GetEconomy(teamId);

        if (!Produces(type)) reason = $"{buildingType} cannot train {type}";
        else if (eco.currentAge < ud.minAge) reason = $"{type} requires Age {ud.minAge}";
        else if (buildQueue.Count >= GameData.Constants.productionQueueLimit) reason = $"Queue full ({GameData.Constants.productionQueueLimit})";
        else if (eco.currentPopulation + ud.populationCost > eco.maxPopulation) reason = $"Population cap reached ({eco.currentPopulation}/{eco.maxPopulation})";
        else if (!PlayerEconomy.Instance.CanAfford(ud.cost, 0, teamId)) reason = $"{type} needs {GameData.FormatCost(ud.cost)}";
        else reason = null;

        return reason == null;
    }

    /// <summary>
    /// Queues one unit (cost and population are paid now). A network client forwards the request
    /// to the host, which runs the same checks authoritatively.
    /// </summary>
    public bool TrainUnit(UnitType type, Vector3? target = null, string planId = null, int actionIndex = -1)
    {
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority && NetworkedActionRequest.Instance != null)
        {
            return !target.HasValue && planId == null && NetworkedActionRequest.Instance.RequestTrainUnitAuthoritative(teamId, buildingType, buildingId, type);
        }

        if (!CanTrain(type, out string reason))
        {
            Debug.LogWarning($"[Building] {teamId} {buildingType}: cannot train {type} — {reason}");
            return false;
        }

        var ud = GameData.GetUnit(type);
        PlayerEconomy.Instance.DeductResources(ud.cost, ud.populationCost, teamId);
        buildQueue.Enqueue((type, target, AiRequestRouter.RecordTraining(teamId, planId, actionIndex, buildingId, type)));
        if (!isTraining)
        {
            isTraining = true;
            buildTimer = GetUnitTrainTime(type);
        }
        return true;
    }

    private static float GetUnitTrainTime(UnitType type) => GameData.GetUnit(type).trainTime / GameData.ProductionSpeed;

    /// <summary>Cancels the most recently queued (last) unit, refunding its resource and
    /// population cost. With a single queued unit that is the one currently training.</summary>
    public bool CancelLastQueuedUnit()
    {
        if (buildQueue.Count == 0) return false;

        var items = new List<(UnitType type, Vector3? target, AiRequestRouter.TrainingReceipt receipt)>(buildQueue);
        UnitType cancelled = items[items.Count - 1].type;
        items[items.Count - 1].receipt?.Finish(AiRequestRouter.TrainingState.Cancelled);
        items.RemoveAt(items.Count - 1);
        buildQueue = new(items);

        var ud = GameData.GetUnit(cancelled);
        PlayerEconomy.Instance.Refund(ud.cost, ud.populationCost, teamId);
        if (buildQueue.Count == 0) isTraining = false;

        Debug.Log($"[Building] {teamId} {buildingType}: cancelled queued {cancelled}, refunded {GameData.FormatCost(ud.cost)} + {ud.populationCost}P");
        return true;
    }

    private void SpawnUnit(UnitType type, Vector3? orderTarget, AiRequestRouter.TrainingReceipt receipt)
    {
        // Spawn just outside the footprint (1 tile = 1 m) and spiral out to the nearest free cell so units never stack.
        float offset = GameData.GetBuilding(buildingType).footprintTiles * 0.5f + 1f;
        Vector3 baseSpawn = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.back * offset;
        Unit unit = Unit.Create(type, teamId, FindSpiralSpawnPosition(baseSpawn));
        if (string.IsNullOrEmpty(unit.unitId)) unit.unitId = Guid.NewGuid().ToString();
        receipt?.Finish(AiRequestRouter.TrainingState.Completed, unit.unitId);
        VfxPool.Play("Unit_Spawn", unit.transform.position);
        // A worker rallied onto a resource or own site starts working there (AoE rule); see OrderAt.
        if (orderTarget.HasValue || HasRallyPoint)
        {
            Vector3 destination = orderTarget ?? RallyPoint;
            if (orderTarget.HasValue || unit is WorkerUnit) NetworkedActionRequest.OrderAt(unit, destination, destination);
            else unit.MoveTo(destination);
        }
        Debug.Log($"[Building] {teamId} {buildingType} trained {type} at {unit.transform.position:F1}");
    }

    /// <summary>
    /// P1-4: Searches for the nearest walkable, physics-clear spawn position in a spiral
    /// pattern around the base spawn point, preventing unit stacking.
    /// </summary>
    private Vector3 FindSpiralSpawnPosition(Vector3 basePos)
    {
        // Try the base position first
        if (IsSpawnPositionFree(basePos)) return basePos;

        // Spiral outward: radius 1..5 tiles in 8 compass directions
        for (int r = 1; r <= 5; r++)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 pt = basePos + SpawnDirections[i] * r;
                if (IsSpawnPositionFree(pt)) return pt;
            }
        }
        return basePos; // Final fallback
    }

    private static readonly Vector3[] SpawnDirections =
    {
        new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1),
        new Vector3(1, 0, 1), new Vector3(-1, 0, 1), new Vector3(1, 0, -1), new Vector3(-1, 0, -1),
    };
    private static readonly Collider[] SpawnOverlapBuffer = new Collider[32];

    private bool IsSpawnPositionFree(Vector3 pos)
    {
        // Check grid walkability
        if (GridManager.Instance != null)
        {
            Node n = GridManager.Instance.NodeFromWorldPoint(pos);
            if (n == null || !n.isWalkable) return false;
        }
        // Check physics: no overlapping unit or building collider
        int count = Physics.OverlapSphereNonAlloc(pos, 0.6f, SpawnOverlapBuffer);
        for (int i = 0; i < count; i++)
        {
            Collider c = SpawnOverlapBuffer[i];
            if (c == null) continue;
            if (c.GetComponentInParent<Unit>() != null || c.GetComponentInParent<Building>() != null) return false;
        }
        return true;
    }

    /// <summary>Owner demolish (host): an unfinished site returns its full cost, a finished building
    /// demolishRefundRatio of it and goes through the normal destruction path. The Town Center cannot be demolished.</summary>
    public bool Demolish()
    {
        if (IsDestroyed || buildingType == BuildingType.TownCenter) return false;
        ResourceCost cost = GameData.GetBuilding(buildingType).cost;
        if (IsUnderConstruction)
        {
            IsUnderConstruction = false; // workers leaving afterwards must not refund it again
            PlayerEconomy.Instance.Refund(cost, 0, teamId);
            Destroy(gameObject);
            return true;
        }
        float k = GameData.Constants.demolishRefundRatio;
        PlayerEconomy.Instance.Refund(new ResourceCost { food = (int)(cost.food * k), wood = (int)(cost.wood * k), gold = (int)(cost.gold * k) }, 0, teamId);
        TakeDamage(currentHealth);
        return true;
    }

    public virtual void TakeDamage(int damage)
    {
        if (IsDestroyed || GameVictoryManager.Instance?.IsGameEnded == true) return;

        currentHealth -= damage;

        if (currentHealth <= 0)
        {
            currentHealth = 0;
            DestroyBuilding();
        }
    }

    protected virtual void DestroyBuilding()
    {
        constructionReceipt?.Finish(AiRequestRouter.ConstructionState.Destroyed);
        Debug.Log($"[Building] 💥 {buildingType} ({teamId}) has been DESTROYED!");
        MatchStats.BuildingLost(teamId);

        // Refund every unit still waiting in the queue — their cost was paid at TrainUnit time
        // and the building can no longer produce them.
        foreach (var order in buildQueue)
        {
            order.receipt?.Finish(AiRequestRouter.TrainingState.ProducerLost);
            var ud = GameData.GetUnit(order.type);
            PlayerEconomy.Instance.Refund(ud.cost, ud.populationCost, teamId);
        }
        buildQueue.Clear();
        isTraining = false;

        OnBuildingDestroyed?.Invoke(this);
        FogOfWarManager.Instance?.LeaveGhost(this);
        FogOfWarManager.UnregisterBuilding(this);
        if (buildingType == BuildingType.TownCenter) GameVictoryManager.Instance?.OnTownCenterDestroyed(teamId);

        // Disable colliders immediately so pathing, raycasts, and movement pass through destroyed building
        Collider[] colliders = GetComponentsInChildren<Collider>();
        foreach (var col in colliders)
        {
            if (col != null) col.enabled = false;
        }

        // OV-30: a collapse the local player sees sinks the detached model into the dust; anywhere else the model just
        // goes (a hidden enemy building must not be shown falling).
        var visual = transform.Find("VisualRoot");
        if (visual != null && (FogOfWarManager.Instance == null || FogOfWarManager.Instance.ShowsLive(this)))
        {
            float height = TryGetComponent(out BoxCollider box) ? box.size.y : 2f;
            visual.SetParent(null, true);
            BuildingFeedbackTween.Sink(visual, height * 1.05f);
        }

        // Hide renderers and destroy overhead health bar immediately
        Renderer[] rends = GetComponentsInChildren<Renderer>();
        foreach (var r in rends)
        {
            if (r != null) r.enabled = false;
        }
        WorldHealthBar hb = GetComponentInChildren<WorldHealthBar>();
        if (hb != null) Destroy(hb.gameObject);

        if (RTSCameraController.Instance != null) RTSCameraController.Instance.Shake(transform.position, 0.6f);
        VfxPool.Play("Building_Collapse", transform.position, FootprintBounds(buildingType, transform.position).size.x / 3f);
        GameObject rubblePrefab = Resources.Load<GameObject>("Buildings/PF_BLD_Destroyed");
        if (rubblePrefab != null)
        {
            GameObject rubble = Instantiate(rubblePrefab, transform.position, transform.rotation);
            float footprint = FootprintBounds(buildingType, transform.position).size.x;
            rubble.transform.localScale *= footprint;
            BuildingFeedbackTween.Collapse(rubble.transform);
            GroundDecal.Create(rubble.transform, transform.position, footprint * 1.4f, "M_Decal_Soot");
            Destroy(rubble, 60f);
        }

        // P0-4 ClearBuildingObstacle: locally restore walkability for this footprint
        GridManager.Instance?.ClearBuildingObstacle(this);
        Destroy(gameObject, 0.05f);
    }

    protected virtual void OnDestroy()
    {
        constructionReceipt?.Finish(AiRequestRouter.ConstructionState.Destroyed);
        foreach (var order in buildQueue) order.receipt?.Finish(AiRequestRouter.TrainingState.ProducerLost);
        FogOfWarManager.UnregisterBuilding(this);
        // Note: ClearBuildingObstacle is called in DestroyBuilding for buildings killed in combat.
        // OnDestroy covers editor-time or force-destroyed scenarios.
        GridManager.Instance?.ClearBuildingObstacle(this);
    }
}

