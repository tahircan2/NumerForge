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

        worldPosition = BuildingPlacementManager.SnapToFootprint(buildingType, worldPosition);
        if (!BuildingPlacementManager.IsPlacementLocationValid(buildingType, worldPosition, teamId, out string locationReason))
        {
            Debug.LogWarning($"[WorkerUnit] {teamId} cannot build {buildingType} at {worldPosition}: {locationReason}");
            return false;
        }

        var def = GameData.GetBuilding(buildingType);
        PlayerEconomy.Instance.DeductResources(def.cost, 0, teamId);

        // Place a "under construction" ghost immediately, sized to the real footprint
        GameObject ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ghost.name = $"{teamId}_{buildingType}_UnderConstruction";
        ghost.transform.position = worldPosition;
        ghost.transform.localScale = Building.FootprintBounds(buildingType, worldPosition).size;
        Renderer rend = ghost.GetComponent<Renderer>();
        if (rend != null)
        {
            Material mat = new Material(Shader.Find("Standard") ?? Shader.Find("Sprites/Default"));
            Color teamColor = (teamId == "Player2") ? new Color(0.85f, 0.3f, 0.3f) : new Color(0.2f, 0.4f, 0.8f);
            teamColor.a = 0.5f;
            mat.color = teamColor;
            rend.material = mat;
        }

        ghost.SetActive(false); // so Building.Awake sees the right buildingType
        var site = ghost.AddComponent<Building>(); // placeholder component (proper construction site: F3)
        site.buildingType = buildingType;
        site.teamId = teamId;
        site.IsUnderConstruction = true;
        ghost.SetActive(true);
        site.currentHealth = 1; // grows with progress in UpdateConstruction
        // Stamp now, not in next frame's Start: a second BUILD in the same frame (AI plan) must see these tiles taken.
        GridManager.Instance?.StampBuildingObstacle(site);

        JoinConstruction(site);
        Debug.Log($"[WorkerUnit] {teamId} Worker heading to build {buildingType} at {worldPosition}");
        return true;
    }

    /// <summary>Right-click on an own construction site: join it so progress stacks with the other builders.</summary>
    public bool CommandHelpBuild(Building site)
    {
        if (site == null || !site.IsUnderConstruction || site.teamId != teamId) return false;
        if (constructionTarget == site) return true;
        CancelConstruction();
        JoinConstruction(site);
        return true;
    }

    private void JoinConstruction(Building site)
    {
        constructionTarget = site;
        site.ConstructionWorkers++;
        pendingFootprintBounds = Building.FootprintBounds(site.buildingType, site.transform.position);

        targetResource = null;
        targetObelisk = null;
        isConstructing = true;
        state = UnitState.Moving;
        // Move to perimeter of construction site (not center) to avoid ghost collider jamming
        Vector3 footprintHalfExtents = new Vector3(pendingFootprintBounds.extents.x, 0, pendingFootprintBounds.extents.z);
        MoveTo(GetPerimeterApproachPoint(site.transform.position, footprintHalfExtents), changeState: true);
    }

    public void CancelConstruction()
    {
        var site = constructionTarget;
        if (isConstructing && site != null && site.IsUnderConstruction && !site.IsDestroyed && --site.ConstructionWorkers <= 0)
        {
            // Last worker left: the site dies and its cost comes back exactly once.
            site.IsUnderConstruction = false;
            Destroy(site.gameObject);
            ResourceCost cost = GameData.GetBuilding(site.buildingType).cost;
            PlayerEconomy.Instance.Refund(cost, 0, teamId);
            Debug.Log($"[WorkerUnit] ↩️ Cancelled construction of {site.buildingType} for {teamId}. Refunded {GameData.FormatCost(cost)}.");
        }
        isConstructing = false;
        constructionTarget = null;
    }

    private float nextSiteRepathTime;

    // The direct last-gap slide must not cross water or cut through a different building.
    private bool FinalStepBlocked(Vector3 step, Vector3 surface)
    {
        Node node = GridManager.Instance != null ? GridManager.Instance.NodeFromWorldPoint(step) : null;
        if (node != null && node.terrainType == TerrainType.Water) return true;
        Vector3 up = Vector3.up * 0.5f;
        if (Physics.Linecast(transform.position + up, surface + up, out RaycastHit hit))
        {
            Building b = hit.collider.GetComponentInParent<Building>();
            return b != null && b != constructionTarget;
        }
        return false;
    }

    private void UpdateConstruction()
    {
        // A cleared flag means another worker already completed (or cancelled) this site this frame.
        if (constructionTarget == null || !constructionTarget.IsUnderConstruction || constructionTarget.IsDestroyed)
        {
            isConstructing = false; constructionTarget = null; state = UnitState.Idle; return;
        }

        Vector3 surface = pendingFootprintBounds.ClosestPoint(transform.position);
        float distToFootprint = Vector3.Distance(transform.position, surface);
        if (distToFootprint > 1.3f)
        {
            if (currentPath != null && currentPathIndex < currentPath.Count) { UpdateMovement(); return; }
            // A finished path can still end >1.3 m out (grid-node snapping, 0.35 m arrival tolerance,
            // stopping short of a comrade). Close the last short gap directly instead of idling forever.
            Vector3 step = Vector3.MoveTowards(transform.position, new Vector3(surface.x, transform.position.y, surface.z), moveSpeed * Time.deltaTime);
            if (distToFootprint <= 3f && !FinalStepBlocked(step, surface))
                transform.position = step;
            else if (Time.time >= nextSiteRepathTime) // far from the site, or water/another building in the way
            {
                nextSiteRepathTime = Time.time + 1f;
                MoveTo(GetPerimeterApproachPoint(constructionTarget.transform.position, pendingFootprintBounds.extents), changeState: false);
            }
            return;
        }

        // Worker arrived → face building, tick timer
        currentPath = null;
        state = UnitState.Idle; // stand still while building

        var site = constructionTarget;
        Vector3 dir = (site.transform.position - transform.position).normalized;
        dir.y = 0;
        if (dir != Vector3.zero)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

        float duration = GameData.GetBuilding(site.buildingType).buildTime / GameData.DevProductionSpeed;
        int hpBefore = Mathf.RoundToInt(site.maxHealth * Mathf.Clamp01(site.ConstructionWork / duration));
        site.ConstructionWork += Time.deltaTime;
        float progress = Mathf.Clamp01(site.ConstructionWork / duration);

        // Scale ghost to show progress (grows to full size). HP grows by this tick's share only, so
        // damage the site has taken stays taken instead of being overwritten by progress.
        float s = Mathf.Lerp(0.3f, 1f, progress);
        site.transform.localScale = pendingFootprintBounds.size * s;
        int hpAfter = Mathf.RoundToInt(site.maxHealth * progress);
        site.currentHealth = Mathf.Min(site.maxHealth, site.currentHealth + hpAfter - hpBefore);

        if (site.ConstructionWork >= duration)
        {
            CompleteBuilding();
        }
    }

    private void CompleteBuilding()
    {
        var site = constructionTarget;
        site.IsUnderConstruction = false; // other builders see this and stand down instead of spawning a second building
        Destroy(site.gameObject);
        constructionTarget = null;

        // Damage taken while under construction stays on the finished building.
        Building built = SpawnCompletedBuilding(site.buildingType, site.transform.position);
        int siteDamage = site.maxHealth - site.currentHealth;
        if (siteDamage > 0) built.currentHealth = Mathf.Max(1, built.maxHealth - siteDamage);
        isConstructing = false;
        state = UnitState.Idle;
        Debug.Log($"[WorkerUnit] 🏗️ {teamId} Worker completed building: {site.buildingType}!");
    }

    private Building SpawnCompletedBuilding(BuildingType type, Vector3 pos)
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

        Debug.Log($"[WorkerUnit] 🏗️ Building {type} ({teamId}) constructed and ready for operations at {pos}");
        return building;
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
            if (RetargetSameTypeNode()) StartGatheringSequence();
            else if (carriedAmount > 0) StartDropOffSequence();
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
                float weather = WeatherManager.Instance != null
                    ? WeatherManager.Instance.GetGatherMultiplier(transform.position, targetResource.resourceType) : 1f;
                // A missing JSON multiplier reads as 0; never divide by it (the timer would never fire again).
                nextGatherTime = Time.time + c.gatherIntervalSeconds / Mathf.Max(weather, 0.01f);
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
            else if (targetResource != null && (!targetResource.IsDepleted || RetargetSameTypeNode()))
            {
                StartGatheringSequence();
            }
            else
            {
                state = UnitState.Idle;
            }
        }
    }

    // Only explored, reachable nodes within resourceRetargetRadius, so auto-switch never reveals fog or crosses the map.
    private bool RetargetSameTypeNode()
    {
        if (targetResource == null) return false;
        Vector3 from = targetResource.transform.position;
        ResourceType type = targetResource.resourceType;
        ResourceNode nearest = null;
        float minDist = GameData.Constants.resourceRetargetRadius;
        int region = SelectionManager.WalkableRegionAt(transform.position);

        foreach (var node in FindObjectsByType<ResourceNode>())
        {
            if (node == targetResource || node.IsDepleted || node.resourceType != type) continue;
            if (FogOfWarManager.Instance != null &&
                FogOfWarManager.Instance.GetTileStateAtWorldPos(teamId, node.transform.position) == FogState.Unexplored) continue;
            float d = Vector3.Distance(from, node.transform.position);
            if (d >= minDist) continue;
            if (region >= 0 && SelectionManager.WalkableRegionAt(node.transform.position) != region) continue;
            minDist = d; nearest = node;
        }

        if (nearest == null) return false;
        targetResource = nearest;
        return true;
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

    protected override bool CanRetaliate => !isConstructing && base.CanRetaliate;

    protected override void Die()
    {
        CancelConstruction();
        base.Die();
    }
}
