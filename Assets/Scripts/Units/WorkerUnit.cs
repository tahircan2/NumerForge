using UnityEngine;

public class WorkerUnit : Unit
{
    [Header("Worker Capacity")]
    public int carryBonus; // from technologies (e.g. Wheelbarrow), added to the per-resource base capacity

    /// <summary>Capacity for the resource currently carried (game_constants.json carryCapacity + tech bonus).</summary>
    public int CarryCapacity => GameData.CarryCapacityFor(carriedResourceType) + carryBonus;

    [Header("Carrying State")]
    public ResourceType carriedResourceType;
    public int carriedAmount = 0;

    private ResourceNode targetResource;
    private TownCenter targetDropOff;
    private float nextGatherTime;
    private GameObject carryVisualObj;

    protected override void Awake()
    {
        unitType = UnitType.Worker;
        base.Awake();
    }

    public override void ApplyTechEffect(GameData.TechEffect e)
    {
        base.ApplyTechEffect(e);
        if (e.target == "Worker" && e.stat == "carryCapacity") carryBonus += Mathf.RoundToInt(e.add);
    }

    protected override void Update()
    {
        if (IsDead) return;

        UpdateCarryVisual();

        // M7: avoidance and ground/bridge height used to only run via base.Update()'s Idle/Moving/
        // Attacking branch — meaning a worker Gathering/Carrying/Constructing never tracked terrain
        // height at all, and Idle/Moving workers got avoidance applied twice (once directly, once
        // again inside base.Update()). base.Update() now handles animation state, the lobby freeze,
        // avoidance and ground height exactly once, then dispatches to our RunStateMachine override.
        base.Update();
    }

    /// <summary>Worker-specific states on top of Unit's Idle/Moving/Attacking (M7).</summary>
    protected override void RunStateMachine()
    {
        if (isConstructing)
        {
            UpdateConstruction();
            return;
        }

        switch (state)
        {
            case UnitState.Gathering:
                UpdateGatheringLogic();
                break;
            case UnitState.Carrying:
                UpdateCarryingLogic();
                break;
            default:
                base.RunStateMachine();
                break;
        }
    }

    protected override void UpdateAnimationState()
    {
        base.UpdateAnimationState();
        if (unitAnimator != null)
        {
            bool isMoving = (currentPath != null && currentPathIndex < currentPath.Count);
            bool isHarvestingOrBuilding = !isMoving && (state == UnitState.Gathering || isConstructing);
            unitAnimator.SetBool("IsGathering", isHarvestingOrBuilding);
        }
    }

    private void UpdateCarryVisual()
    {
        if (carryVisualObj == null)
        {
            GameObject cratePrefab = Resources.Load<GameObject>("Art/Props/PF_PROP_Crate");
            if (cratePrefab != null)
            {
                carryVisualObj = Instantiate(cratePrefab, transform);
                carryVisualObj.name = "Worker_CarryBasket";
                carryVisualObj.transform.localPosition = new Vector3(0, 0.75f, -0.3f);
                carryVisualObj.transform.localRotation = Quaternion.Euler(0, 15f, 0);
                carryVisualObj.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            }
            else
            {
                carryVisualObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                carryVisualObj.name = "Worker_CarryBasket";
                carryVisualObj.transform.SetParent(transform, false);
                carryVisualObj.transform.localPosition = new Vector3(0, 1.1f, -0.4f);
                carryVisualObj.transform.localScale = new Vector3(0.4f, 0.4f, 0.4f);

                Renderer r = carryVisualObj.GetComponent<Renderer>();
                if (r != null)
                {
                    Shader shader = Shader.Find("Standard");
                    if (shader == null) shader = Shader.Find("Sprites/Default");
                    Material mat = (shader != null) ? new Material(shader) : r.material;
                    mat.color = new Color(0.45f, 0.28f, 0.15f); // Brown leather sack
                    r.material = mat;
                }
            }

            Collider c = carryVisualObj.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }

        if (carryVisualObj != null)
        {
            carryVisualObj.SetActive(carriedAmount > 0);
        }
    }

    private ArithmeticObelisk targetObelisk;

    // ── Construction State ───────────────────────────────────────────────
    [Header("Construction")]
    public bool isConstructing = false;
    private BuildingType pendingBuildingType;
    private Vector3 pendingBuildPosition;
    private float constructionTimer = 0f;
    private float constructionDuration = 0f;
    private Building constructionTarget = null;
    private Bounds pendingFootprintBounds;

    public void PlayerMoveCommand(Vector3 targetPos)
    {
        // Explicit manual move command from player: clear gather targets, obey move, preserve carried load
        targetResource = null;
        targetObelisk = null;
        CancelConstruction();
        MoveTo(targetPos, changeState: true);
    }

    /// <summary>
    /// Orders the worker to construct a new building at the given world position.
    /// The economy cost is deducted immediately; the building appears when work completes.
    /// </summary>
    public bool CommandBuildBuilding(BuildingType buildingType, Vector3 worldPosition)
    {
        CancelConstruction(); // a second build order replaces the first — refund and destroy its ghost

        // Every BUILD path (HUD, AI plan, network request) ends here, so the data-driven gate and the
        // position gate both live here too — a network client's build request reaches this method
        // directly (NetworkedActionRequest.ExecuteHostBuildValidation) without going through the HUD
        // ghost, so skipping the location check here would let a client build anywhere.
        if (!BuildingPlacementManager.CanStartBuilding(buildingType, teamId, out string reason))
        {
            Debug.LogWarning($"[WorkerUnit] {teamId} cannot build {buildingType}: {reason}");
            return false;
        }

        if (!BuildingPlacementManager.IsPlacementLocationValid(buildingType, worldPosition, teamId, out string locationReason))
        {
            Debug.LogWarning($"[WorkerUnit] {teamId} cannot build {buildingType} at {worldPosition}: {locationReason}");
            return false;
        }

        var def = GameData.GetBuilding(buildingType);
        float duration = def.buildTime / GameData.DevProductionSpeed;
        PlayerEconomy.Instance.DeductResources(def.cost, 0, teamId);

        pendingFootprintBounds = Building.FootprintBounds(buildingType, worldPosition);

        // Place a "under construction" ghost immediately, sized to the real footprint
        GameObject ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ghost.name = $"{teamId}_{buildingType}_UnderConstruction";
        ghost.transform.position = worldPosition;
        ghost.transform.localScale = pendingFootprintBounds.size;
        Renderer rend = ghost.GetComponent<Renderer>();
        if (rend != null)
        {
            Material mat = new Material(Shader.Find("Standard") ?? Shader.Find("Sprites/Default"));
            Color teamColor = (teamId == "Player2") ? new Color(0.85f, 0.3f, 0.3f) : new Color(0.2f, 0.4f, 0.8f);
            teamColor.a = 0.5f;
            mat.color = teamColor;
            rend.material = mat;
        }

        pendingBuildingType = buildingType;
        pendingBuildPosition = worldPosition;
        constructionDuration = duration;
        constructionTimer = 0f;
        ghost.SetActive(false); // so Building.Awake sees the right buildingType
        constructionTarget = ghost.AddComponent<Building>(); // placeholder component (proper construction site: F3)
        constructionTarget.buildingType = buildingType;
        constructionTarget.teamId = teamId;
        constructionTarget.IsUnderConstruction = true;
        ghost.SetActive(true);
        constructionTarget.currentHealth = 1; // grows with progress in UpdateConstruction

        targetResource = null;
        targetObelisk = null;
        isConstructing = true;
        state = UnitState.Moving;
        // Move to perimeter of construction site (not center) to avoid ghost collider jamming
        Vector3 footprintHalfExtents = new Vector3(pendingFootprintBounds.extents.x, 0, pendingFootprintBounds.extents.z);
        MoveTo(GetPerimeterApproachPoint(worldPosition, footprintHalfExtents), changeState: true);

        Debug.Log($"[WorkerUnit] {teamId} Worker heading to build {buildingType} at {worldPosition}");
        return true;
    }

    public void CancelConstruction()
    {
        if (isConstructing)
        {
            if (constructionTarget != null)
            {
                Destroy(constructionTarget.gameObject);
            }
            ResourceCost cost = GameData.GetBuilding(pendingBuildingType).cost;
            PlayerEconomy.Instance.Refund(cost, 0, teamId);
            Debug.Log($"[WorkerUnit] ↩️ Cancelled construction of {pendingBuildingType} for {teamId}. Refunded {GameData.FormatCost(cost)}.");
        }
        isConstructing = false;
        constructionTarget = null;
    }

    private void UpdateConstruction()
    {
        if (constructionTarget == null) { isConstructing = false; state = UnitState.Idle; return; }

        float distToFootprint = Vector3.Distance(transform.position, pendingFootprintBounds.ClosestPoint(transform.position));
        if (distToFootprint > 1.3f)
        {
            UpdateMovement();
            return;
        }

        // Worker arrived → face building, tick timer
        currentPath = null;
        state = UnitState.Idle; // stand still while building

        Vector3 dir = (pendingBuildPosition - transform.position).normalized;
        dir.y = 0;
        if (dir != Vector3.zero)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

        constructionTimer += Time.deltaTime;
        float progress = Mathf.Clamp01(constructionTimer / constructionDuration);

        // Scale ghost to show progress (grows to full size) and grow HP with it so a snapshot's
        // currentHealth/maxHealth reads as "under construction" rather than a near-dead building
        if (constructionTarget != null)
        {
            float s = Mathf.Lerp(0.3f, 1f, progress);
            constructionTarget.transform.localScale = new Vector3(pendingFootprintBounds.size.x * s, pendingFootprintBounds.size.y * s, pendingFootprintBounds.size.z * s);
            constructionTarget.currentHealth = Mathf.Max(1, Mathf.RoundToInt(constructionTarget.maxHealth * progress));
        }

        if (constructionTimer >= constructionDuration)
        {
            CompleteBuilding();
        }
    }

    private void CompleteBuilding()
    {
        if (constructionTarget != null) Destroy(constructionTarget.gameObject);
        constructionTarget = null;

        // Spawn the real building
        SpawnCompletedBuilding(pendingBuildingType, pendingBuildPosition);
        isConstructing = false;
        state = UnitState.Idle;
        Debug.Log($"[WorkerUnit] 🏗️ {teamId} Worker completed building: {pendingBuildingType}!");
    }

    private void SpawnCompletedBuilding(BuildingType type, Vector3 pos)
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = $"{teamId}_{type}";
        obj.transform.position = pos;

        Vector3 bScale = (type == BuildingType.TownCenter) ? new Vector3(3f, 2f, 3f) : new Vector3(2.5f, 2f, 2.5f);
        obj.transform.localScale = bScale;

        Color teamColor = (teamId == "Player2") ? new Color(0.85f, 0.3f, 0.3f) : new Color(0.2f, 0.4f, 0.8f);
        obj.GetComponent<Renderer>().material.color = teamColor;

        Building building;
        switch (type)
        {
            case BuildingType.Barracks:
                Barracks bk = obj.AddComponent<Barracks>();
                bk.teamId = teamId;
                building = bk;
                break;
            case BuildingType.ArcheryRange:
                ArcheryRange ar = obj.AddComponent<ArcheryRange>();
                ar.teamId = teamId;
                building = ar;
                break;
            case BuildingType.Stable:
                Stable stb = obj.AddComponent<Stable>();
                stb.teamId = teamId;
                building = stb;
                break;
            case BuildingType.SiegeWorkshop:
                SiegeWorkshop sw = obj.AddComponent<SiegeWorkshop>();
                sw.teamId = teamId;
                building = sw;
                break;
            case BuildingType.Observatory:
                Observatory obs = obj.AddComponent<Observatory>();
                obs.teamId = teamId;
                building = obs;
                break;
            case BuildingType.Academy:
                Academy ac = obj.AddComponent<Academy>();
                ac.teamId = teamId;
                building = ac;
                break;
            case BuildingType.TownCenter:
                TownCenter tc = obj.AddComponent<TownCenter>();
                tc.teamId = teamId;
                building = tc;
                if (GameVictoryManager.Instance != null)
                {
                    TownCenter p1 = (teamId == "Player1") ? tc : FindAnyObjectByType<TownCenter>();
                    TownCenter p2 = (teamId == "Player2") ? tc : FindAnyObjectByType<TownCenter>();
                    GameVictoryManager.Instance.RegisterTownCenters(p1, p2);
                }
                break;
            default:
                Building b = obj.AddComponent<Building>();
                b.buildingType = type;
                b.teamId = teamId;
                building = b;
                break;
        }

        if (WorldDecorator.Instance != null)
        {
            WorldDecorator.Instance.DecorateBuilding(building);
        }

        // ── P0-3 Fix: Immediately stamp this building's footprint into the navigation grid ──
        if (GridManager.Instance != null)
        {
            GridManager.Instance.StampBuildingObstacle(building);
        }

        Debug.Log($"[WorkerUnit] 🏗️ Building {type} ({teamId}) constructed and ready for operations at {pos}");
    }

    /// <summary>
    /// Returns the closest walkable perimeter point around a rectangular construction site.
    /// Prevents the worker from walking into the ghost building's collider.
    /// </summary>
    private Vector3 GetPerimeterApproachPoint(Vector3 center, Vector3 halfExtents)
    {
        // Test 8 compass points around the footprint perimeter
        Vector3[] candidates = new Vector3[]
        {
            center + new Vector3( halfExtents.x + 1.2f, 0,  0),
            center + new Vector3(-halfExtents.x - 1.2f, 0,  0),
            center + new Vector3( 0, 0,  halfExtents.z + 1.2f),
            center + new Vector3( 0, 0, -halfExtents.z - 1.2f),
            center + new Vector3( halfExtents.x + 1.0f, 0,  halfExtents.z + 1.0f),
            center + new Vector3(-halfExtents.x - 1.0f, 0,  halfExtents.z + 1.0f),
            center + new Vector3( halfExtents.x + 1.0f, 0, -halfExtents.z - 1.0f),
            center + new Vector3(-halfExtents.x - 1.0f, 0, -halfExtents.z - 1.0f),
        };

        Vector3 closest = center;
        float minDist = float.MaxValue;
        foreach (var pt in candidates)
        {
            float d = Vector3.Distance(transform.position, pt);
            if (d < minDist)
            {
                Node n = GridManager.Instance != null ? GridManager.Instance.NodeFromWorldPoint(pt) : null;
                if (n != null && n.isWalkable) { minDist = d; closest = pt; }
                else if (n == null) { minDist = d; closest = pt; } // fallback if no grid
            }
        }
        closest.y = transform.position.y;
        return closest;
    }

    public void CommandDropOff()
    {
        CancelConstruction();
        targetResource = null;
        targetObelisk = null;
        StartDropOffSequence();
    }

    public void CommandHarvestObelisk(ArithmeticObelisk obelisk)
    {
        if (obelisk == null) return;

        // Smart Resource Switch: If worker has carried load, drop off at TC first before harvesting Obelisk
        if (carriedAmount > 0)
        {
            CancelConstruction();
            targetObelisk = obelisk;
            targetResource = null;
            Debug.Log($"[WorkerUnit] Smart Switch: Carried {carriedAmount} {carriedResourceType} load, returning to TC first before harvesting Obelisk.");
            StartDropOffSequence();
            return;
        }

        CancelConstruction();
        targetObelisk = obelisk;
        targetResource = null;
        StartObeliskHarvestSequence();
    }

    private void StartObeliskHarvestSequence()
    {
        if (targetObelisk == null)
        {
            state = UnitState.Idle;
            return;
        }

        state = UnitState.Gathering;
        Vector3 approach = GetPerimeterApproachPoint(targetObelisk.transform.position, targetObelisk.transform.lossyScale * 0.5f);
        MoveTo(approach, changeState: false);
    }

    public void CommandGather(ResourceNode node)
    {
        if (node == null || node.IsDepleted) return;

        CancelConstruction();
        targetObelisk = null; // Clear obelisk target when assigned to a resource node

        // Smart Resource Switch: If worker is carrying a DIFFERENT resource type (e.g. Wood on back, commanded to Food), drop off current load at TC first!
        if (carriedAmount > 0 && node.resourceType != carriedResourceType)
        {
            targetResource = node; // Save intended target for after dropoff
            Debug.Log($"[WorkerUnit] Smart Switch: Carried {carriedAmount} {carriedResourceType} load, returning to TC first before gathering {node.resourceType}.");
            StartDropOffSequence();
            return;
        }

        targetResource = node;
        carriedResourceType = node.resourceType;

        if (carriedAmount >= CarryCapacity)
        {
            StartDropOffSequence();
        }
        else
        {
            StartGatheringSequence();
        }
    }

    private void StartGatheringSequence()
    {
        if (targetResource == null || targetResource.IsDepleted)
        {
            state = UnitState.Idle;
            return;
        }

        state = UnitState.Gathering;
        Vector3 approach = GetPerimeterApproachPoint(targetResource.transform.position, targetResource.transform.lossyScale * 0.5f);
        MoveTo(approach, changeState: false);
    }

    private void StartDropOffSequence()
    {
        TownCenter tc = FindNearestTownCenter();
        if (tc != null)
        {
            targetDropOff = tc;
            state = UnitState.Carrying;
            Vector3 approach = GetPerimeterApproachPoint(tc.transform.position, tc.transform.lossyScale * 0.5f);
            MoveTo(approach, changeState: false);
        }
        else
        {
            state = UnitState.Idle;
        }
    }

    private void UpdateGatheringLogic()
    {
        if (targetObelisk != null)
        {
            Vector3 closestObPoint = (targetObelisk.GetComponent<Collider>() != null) ? targetObelisk.GetComponent<Collider>().ClosestPoint(transform.position) : targetObelisk.transform.position;
            float distToObCollider = Vector3.Distance(transform.position, closestObPoint);
            float distObelisk = Vector3.Distance(transform.position, targetObelisk.transform.position);

            if (distToObCollider > 1.3f && distObelisk > 2.8f)
            {
                if (currentPath == null || currentPathIndex >= currentPath.Count)
                {
                    Vector3 approach = GetPerimeterApproachPoint(targetObelisk.transform.position, targetObelisk.transform.lossyScale * 0.5f);
                    MoveTo(approach, changeState: false);
                }
                else
                    UpdateMovement();
            }
            else
            {
                currentPath = null;
                Vector3 dir = (targetObelisk.transform.position - transform.position).normalized;
                dir.y = 0;
                if (dir != Vector3.zero) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

                if (Time.time >= nextGatherTime)
                {
                    var c = GameData.Constants;
                    nextGatherTime = Time.time + c.obeliskEssenceIntervalSeconds;
                    PlayerEconomy.Instance.AddResource(ResourceType.NumberEssence, c.obeliskEssenceAmount, teamId);
                }
            }
            return;
        }

        if (targetResource == null || targetResource.IsDepleted)
        {
            if (carriedAmount > 0) StartDropOffSequence();
            else state = UnitState.Idle;
            return;
        }

        Vector3 closestResPoint = (targetResource.GetComponent<Collider>() != null) ? targetResource.GetComponent<Collider>().ClosestPoint(transform.position) : targetResource.transform.position;
        float distToResCollider = Vector3.Distance(transform.position, closestResPoint);
        float dist = Vector3.Distance(transform.position, targetResource.transform.position);

        if (distToResCollider > 1.3f && dist > 2.5f)
        {
            // Walk towards resource node perimeter
            if (currentPath == null || currentPathIndex >= currentPath.Count)
            {
                Vector3 approach = GetPerimeterApproachPoint(targetResource.transform.position, targetResource.transform.lossyScale * 0.5f);
                MoveTo(approach, changeState: false);
            }
            else
            {
                UpdateMovement();
            }
        }
        else
        {
            // Reached resource node — gather!
            currentPath = null;
            Vector3 dir = (targetResource.transform.position - transform.position).normalized;
            dir.y = 0;
            if (dir != Vector3.zero) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

            if (Time.time >= nextGatherTime)
            {
                var c = GameData.Constants;
                nextGatherTime = Time.time + c.gatherIntervalSeconds;
                carriedResourceType = targetResource.resourceType; // Explicitly sync carried resource type
                carriedAmount += targetResource.Gather(Mathf.Min(c.gatherAmountPerTick, CarryCapacity - carriedAmount));

                if (carriedAmount >= CarryCapacity)
                {
                    StartDropOffSequence();
                }
            }
        }
    }

    private void UpdateCarryingLogic()
    {
        if (targetDropOff == null || targetDropOff.IsDestroyed)
        {
            TownCenter tc = FindNearestTownCenter();
            if (tc != null) targetDropOff = tc;
            else { state = UnitState.Idle; return; }
        }

        Vector3 closestTcPoint = (targetDropOff.GetComponent<Collider>() != null) ? targetDropOff.GetComponent<Collider>().ClosestPoint(transform.position) : targetDropOff.transform.position;
        float distToTcCollider = Vector3.Distance(transform.position, closestTcPoint);
        float dist = Vector3.Distance(transform.position, targetDropOff.transform.position);

        if (distToTcCollider > 1.35f && dist > 3.8f)
        {
            // Walk towards TownCenter perimeter
            if (currentPath == null || currentPathIndex >= currentPath.Count)
            {
                Vector3 approach = GetPerimeterApproachPoint(targetDropOff.transform.position, targetDropOff.transform.lossyScale * 0.5f);
                MoveTo(approach, changeState: false);
            }
            else
            {
                UpdateMovement();
            }
        }
        else
        {
            // Reached TownCenter — deposit resources!
            currentPath = null;
            if (PlayerEconomy.Instance != null && carriedAmount > 0)
            {
                PlayerEconomy.Instance.AddResource(carriedResourceType, carriedAmount, teamId);
                Debug.Log($"[WorkerUnit] Deposited {carriedAmount} {carriedResourceType} to {teamId} Economy. Total Food: {PlayerEconomy.Instance.GetEconomy(teamId).food}");
            }
            carriedAmount = 0;

            // Loop back to resource/obelisk harvesting after Smart Switch dropoff!
            if (targetObelisk != null)
            {
                StartObeliskHarvestSequence();
            }
            else if (targetResource != null && !targetResource.IsDepleted)
            {
                StartGatheringSequence();
            }
            else
            {
                state = UnitState.Idle;
            }
        }
    }

    private TownCenter FindNearestTownCenter()
    {
        TownCenter[] tcs = FindObjectsByType<TownCenter>();
        TownCenter nearest = null;
        float minDist = float.MaxValue;

        foreach (var tc in tcs)
        {
            if (tc == null || tc.IsDestroyed || tc.teamId != teamId) continue;
            float d = Vector3.Distance(transform.position, tc.transform.position);
            if (d < minDist)
            {
                minDist = d;
                nearest = tc;
            }
        }

        return nearest;
    }

    protected override void Die()
    {
        CancelConstruction();
        base.Die();
    }
}
