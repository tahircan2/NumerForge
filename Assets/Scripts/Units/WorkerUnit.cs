using System.Collections.Generic;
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
    public ResourceNode TargetResource => targetResource;
    private Building targetDropOff;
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

    public override void Stop()
    {
        CancelConstruction();
        targetResource = null;
        targetDropOff = null;
        targetObelisk = null;
        base.Stop();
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
            bool isMoving = animWalking;
            bool isHarvestingOrBuilding = !isMoving && (state == UnitState.Gathering || state == UnitState.Constructing || isConstructing);
            unitAnimator.SetBool("IsGathering", isHarvestingOrBuilding);
            unitAnimator.SetInteger("WorkKind", WorkKind);
            unitAnimator.SetBool("IsCarrying", carriedAmount > 0);
            WorkContacts(isHarvestingOrBuilding);
            ApplyTool(WorkKind, isHarvestingOrBuilding);
        }
    }

    // The baked work clips drive the axe prop; its mesh stands in for the pick (ore) or mallet (building), and crops are gathered bare-handed.
    private MeshFilter toolFilter;
    private MeshRenderer toolRenderer;
    private Mesh axeMesh;
    private Material[] axeMaterials;
    private int shownTool = -1;
    private float lastWorking = -10f;
    private static Mesh pickMesh, hammerMesh;
    private static Material[] toolMaterials;

    private void ApplyTool(int kind, bool working)
    {
        if (working) lastWorking = Time.time;
        // The work flag drops for a frame between gather ticks; a short hold keeps the hands from flickering between bare and armed.
        int want = kind == 1 ? 1 : kind == 3 ? 3 : kind == 2 && Time.time - lastWorking < 0.6f ? 2 : 0;
        if (want == shownTool) return;
        if (toolFilter == null)
        {
            Transform axe = FindChildRecursive(transform, "PT_ShortWaraxe_01_a");
            if (axe == null) { shownTool = want; return; }
            toolFilter = axe.GetComponent<MeshFilter>();
            toolRenderer = axe.GetComponent<MeshRenderer>();
            if (toolFilter == null || toolRenderer == null) { shownTool = want; return; }
            axeMesh = toolFilter.sharedMesh;
            axeMaterials = UnitSilhouette.WithoutMask(toolRenderer.sharedMaterials);
        }
        if (pickMesh == null)
        {
            pickMesh = Resources.Load<Mesh>("Props/Tool_Pickaxe");
            hammerMesh = Resources.Load<Mesh>("Props/Tool_Hammer");
            toolMaterials = new[] { Resources.Load<Material>("Props/M_Tool_Wood"), Resources.Load<Material>("Props/M_Tool_Steel") };
        }
        shownTool = want;
        bool custom = want == 1 || want == 3;
        // No mesh = nothing drawn; the fog of war owns Renderer.enabled and would switch the prop back on.
        toolFilter.sharedMesh = want == 2 ? null : !custom ? axeMesh : want == 1 ? pickMesh : hammerMesh;
        toolRenderer.sharedMaterials = custom ? toolMaterials : axeMaterials;
        UnitSilhouette.MarkDirty(this);
    }

    // Chips, sparks and the hit sound come when the tool meets the tree, rock or wall in the animation ("Contact" markers
    // of the work clips), on host and client alike, from where the tool is.
    private float lastWorkTime = -1f;
    private int lastWorkState;
    private static readonly Dictionary<AnimationClip, float[]> ContactTimes = new Dictionary<AnimationClip, float[]>();

    private static readonly List<AnimatorClipInfo> ClipInfo = new List<AnimatorClipInfo>();

    private void WorkContacts(bool working)
    {
        if (!working || unitAnimator.IsInTransition(0)) { lastWorkTime = -1f; return; }
        var st = unitAnimator.GetCurrentAnimatorStateInfo(0);
        unitAnimator.GetCurrentAnimatorClipInfo(0, ClipInfo);
        if (ClipInfo.Count == 0) { lastWorkTime = -1f; return; }
        var clip = ClipInfo[0].clip;
        if (!ContactTimes.TryGetValue(clip, out var contacts))
        {
            var list = new List<float>();
            foreach (var e in clip.events) if (e.functionName == "Contact") list.Add(e.time / clip.length);
            ContactTimes[clip] = contacts = list.ToArray();
        }
        float t = st.normalizedTime;
        if (st.fullPathHash != lastWorkState || lastWorkTime < 0f || t < lastWorkTime) { lastWorkState = st.fullPathHash; lastWorkTime = t; return; }
        foreach (float c in contacts)
            if (Mathf.Floor(lastWorkTime - c) < Mathf.Floor(t - c))
            {
                int kind = WorkKind;
                string fx = kind == 3 ? "Hammer_Spark" : kind == 0 ? "Gather_Wood" : kind == 1 ? "Gather_Gold" : "Gather_Food";
                Transform hand = unitAnimator.isHuman ? unitAnimator.GetBoneTransform(HumanBodyBones.RightHand) : null;
                VfxPool.Play(fx, hand != null ? hand.position : transform.position + transform.forward * 0.6f + Vector3.up);
            }
        lastWorkTime = t;
    }

    // AC_UNIT_Humanoid Work states: 0 Chop, 1 Mine, 2 Gather, 3 Build. The obelisk is gathered by hand.
    // A client replica has no target node: it plays the work animation the host reports.
    [System.NonSerialized] public int HostWorkKind = -1;
    public int SyncedWorkKind => WorkKind;
    private int WorkKind =>
        HostWorkKind >= 0 && !CombatSystem.IsAuthority ? HostWorkKind
        : state == UnitState.Constructing || isConstructing ? 3
        : targetResource == null ? 2
        : targetResource.resourceType == ResourceType.Wood ? 0
        : targetResource.resourceType == ResourceType.Gold ? 1 : 2;

    private ResourceType shownCarry;
    public static Vector3 CarryOnPack = new Vector3(-0.05f, -0.02f, -0.36f);   // pack-local: strapped on its back face

    private void UpdateCarryVisual()
    {
        if (carryVisualObj != null && shownCarry != carriedResourceType) { Destroy(carryVisualObj); carryVisualObj = null; }
        if (carryVisualObj == null)
        {
            GameObject prefab = Resources.Load<GameObject>($"Props/PF_PROP_Carry_{carriedResourceType}");
            if (prefab == null) return; // Essence is never carried
            shownCarry = carriedResourceType;
            // The load rides strapped on the pack, so it moves with the back (not at the hips of the unit root).
            Transform pack = FindChildRecursive(transform, "OV_pack");
            carryVisualObj = Instantiate(prefab, pack != null ? pack : transform, false);
            carryVisualObj.name = "Worker_CarryBasket";
            UnitSilhouette.MarkDirty(this);
            if (pack != null)
            {
                carryVisualObj.transform.localScale = prefab.transform.localScale / pack.lossyScale.x;
                carryVisualObj.transform.localPosition = CarryOnPack;
                carryVisualObj.transform.localRotation = Quaternion.identity;
            }
            else
            {
                carryVisualObj.transform.localPosition = new Vector3(0, 1.4f, -0.35f);
                carryVisualObj.transform.localRotation = Quaternion.Euler(0, 15f, 0);
            }
        }
        carryVisualObj.SetActive(carriedAmount > 0);
    }

    private static Transform FindChildRecursive(Transform t, string name)
    {
        foreach (Transform c in t)
        {
            if (c.name == name) return c;
            var f = FindChildRecursive(c, name);
            if (f != null) return f;
        }
        return null;
    }

    private ArithmeticObelisk targetObelisk;

    // ── Construction State ───────────────────────────────────────────────
    [Header("Construction")]
    public bool isConstructing = false;
    private Building constructionTarget = null;
    private readonly Queue<Building> wallQueue = new Queue<Building>();   // wall segments laid in one drag-free chain; built one after another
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
    public bool CommandBuildBuilding(BuildingType buildingType, Vector3 worldPosition, string planId = null, int actionIndex = -1)
    {
        bool chainWall = buildingType == BuildingType.Wall && isConstructing && constructionTarget != null && constructionTarget.buildingType == BuildingType.Wall;
        if (!chainWall) CancelConstruction(); // a second build order replaces the first — refund and destroy its ghost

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

        var site = Building.Create(buildingType, teamId, worldPosition, underConstruction: true);
        site.constructionReceipt = AiRequestRouter.RecordConstruction(teamId, planId, actionIndex, site);
        site.currentHealth = 1; // grows with progress in UpdateConstruction
        // Stamp now, not in next frame's Start: a second BUILD in the same frame (AI plan) must see these tiles taken.
        GridManager.Instance?.StampBuildingObstacle(site);

        if (chainWall) wallQueue.Enqueue(site); else JoinConstruction(site);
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
        if (isConstructing && site != null && site.IsUnderConstruction && !site.IsDestroyed && --site.ConstructionWorkers <= 0) AbandonSite(site);
        while (wallQueue.Count > 0)   // any new order drops the segments still waiting
        {
            var queued = wallQueue.Dequeue();
            if (queued != null && queued.IsUnderConstruction && !queued.IsDestroyed && queued.ConstructionWorkers <= 0) AbandonSite(queued);
        }
        isConstructing = false;
        constructionTarget = null;
        if (state == UnitState.Constructing) state = UnitState.Idle; // a failed follow-up order must not leave it stuck
    }

    /// <summary>Last worker left: the site dies and its cost comes back exactly once.</summary>
    private void AbandonSite(Building site)
    {
        site.constructionReceipt?.Finish(AiRequestRouter.ConstructionState.Cancelled);
        site.IsUnderConstruction = false;
        Destroy(site.gameObject);
        ResourceCost cost = GameData.GetBuilding(site.buildingType).cost;
        PlayerEconomy.Instance.Refund(cost, 0, teamId);
        Debug.Log($"[WorkerUnit] ↩️ Cancelled construction of {site.buildingType} for {teamId}. Refunded {GameData.FormatCost(cost)}.");
    }

    /// <summary>Walks on to the next queued wall segment that still exists.</summary>
    private bool JoinNextQueuedSite()
    {
        while (wallQueue.Count > 0)
        {
            var next = wallQueue.Dequeue();
            if (next == null || !next.IsUnderConstruction || next.IsDestroyed) continue;
            JoinConstruction(next);
            return true;
        }
        return false;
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
            isConstructing = false; constructionTarget = null; state = UnitState.Idle; JoinNextQueuedSite(); return;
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
        state = UnitState.Constructing; // stand still while building

        var site = constructionTarget;
        Vector3 dir = (site.transform.position - transform.position).normalized;
        dir.y = 0;
        if (dir != Vector3.zero)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

        float duration = GameData.GetBuilding(site.buildingType).buildTime / GameData.ProductionSpeed;
        int hpBefore = Mathf.RoundToInt(site.maxHealth * site.ConstructionProgress);
        site.ConstructionProgress = Mathf.Min(1f, site.ConstructionProgress + Time.deltaTime / Mathf.Max(0.01f, duration));
        float progress = site.ConstructionProgress;

        // HP grows by this tick's share only, so damage the site has taken stays taken instead of being
        // overwritten by progress. BuildingStageView shows the progress.
        int hpAfter = Mathf.RoundToInt(site.maxHealth * progress);
        site.currentHealth = Mathf.Min(site.maxHealth, site.currentHealth + hpAfter - hpBefore);

        if (progress >= 1f)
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
        built.constructionReceipt = site.constructionReceipt;
        built.constructionReceipt?.Finish(AiRequestRouter.ConstructionState.Completed, built.buildingId);
        int siteDamage = site.maxHealth - site.currentHealth;
        if (siteDamage > 0) built.currentHealth = Mathf.Max(1, built.maxHealth - siteDamage);
        isConstructing = false;
        state = UnitState.Idle;
        if (!JoinNextQueuedSite() && built is Farm farm) CommandGather(farm.Field);   // the builder starts working the new field
        Debug.Log($"[WorkerUnit] 🏗️ {teamId} Worker completed building: {site.buildingType}!");
    }

    private Building SpawnCompletedBuilding(BuildingType type, Vector3 pos)
    {
        Building building = Building.Create(type, teamId, pos);
        Debug.Log($"[WorkerUnit] 🏗️ Building {type} ({teamId}) constructed and ready for operations at {pos}");
        return building;
    }

    /// <summary>
    /// Returns the closest walkable perimeter point around a rectangular construction site.
    /// Prevents the worker from walking into the ghost building's collider.
    /// </summary>
    private static Vector3 HalfExtents(Component c) => GridManager.ObstacleFootprint(c).extents;

    // Arrival = standing on the walkable ring the grid leaves around the target. Collider distances missed it
    // wherever the collider and the grid stamp differ (a Town Center's 5-tile footprint vs its 3 m collider).
    private bool InReach(Component target)
    {
        var gm = GridManager.Instance;
        if (gm != null) return gm.IsWithinObstacleReach(target, transform.position);
        var col = target.GetComponent<Collider>();
        return col != null && Vector3.Distance(col.ClosestPoint(transform.position), transform.position) <= 1.3f;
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
        Vector3 approach = GetPerimeterApproachPoint(targetObelisk.transform.position, HalfExtents(targetObelisk));
        MoveTo(approach, changeState: false);
    }

    public void CommandGather(ResourceNode node)
    {
        if (node == null || node.IsDepleted || !node.UsableBy(teamId)) return;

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
        Vector3 approach = GetPerimeterApproachPoint(targetResource.transform.position, HalfExtents(targetResource));
        MoveTo(approach, changeState: false);
    }

    private void StartDropOffSequence()
    {
        Building tc = FindNearestDropOff();
        if (tc != null)
        {
            targetDropOff = tc;
            state = UnitState.Carrying;
            Vector3 approach = GetPerimeterApproachPoint(tc.transform.position, HalfExtents(tc));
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

            if (!InReach(targetObelisk))
            {
                if (currentPath == null || currentPathIndex >= currentPath.Count)
                {
                    Vector3 approach = GetPerimeterApproachPoint(targetObelisk.transform.position, HalfExtents(targetObelisk));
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


        if (!InReach(targetResource))
        {
            // Walk towards resource node perimeter
            if (currentPath == null || currentPathIndex >= currentPath.Count)
            {
                Vector3 approach = GetPerimeterApproachPoint(targetResource.transform.position, HalfExtents(targetResource));
                MoveTo(approach, changeState: false);
            }
            else
            {
                UpdateMovement();
            }
        }
        else
        {
            // Reached resource node — gather! A farm with every slot taken sends the worker to a free one.
            currentPath = null;
            if (!targetResource.TryOccupy(this))
            {
                if (RetargetSameTypeNode()) StartGatheringSequence();
                return;
            }
            Vector3 dir = (targetResource.transform.position - transform.position).normalized;
            dir.y = 0;
            if (dir != Vector3.zero) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

            if (Time.time >= nextGatherTime)
            {
                var c = GameData.Constants;
                float weather = WeatherManager.Instance != null
                    ? WeatherManager.Instance.GetGatherMultiplier(transform.position, targetResource.resourceType) : 1f;
                // A missing JSON multiplier reads as 0; never divide by it (the timer would never fire again).
                nextGatherTime = Time.time + c.gatherIntervalSeconds / (Mathf.Max(weather, 0.01f) * MatchModifiers.Gather);
                carriedResourceType = targetResource.resourceType; // Explicitly sync carried resource type
                int got = targetResource.Gather(Mathf.Min(c.gatherAmountPerTick, CarryCapacity - carriedAmount));
                carriedAmount += got;
                if ((targetResource.renewable || targetResource.IsField) && got > 0) MatchStats.FarmGathered(teamId, got);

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
            Building tc = FindNearestDropOff();
            if (tc != null) targetDropOff = tc;
            else { state = UnitState.Idle; return; }
        }


        if (!InReach(targetDropOff))
        {
            // Walk towards TownCenter perimeter
            if (currentPath == null || currentPathIndex >= currentPath.Count)
            {
                Vector3 approach = GetPerimeterApproachPoint(targetDropOff.transform.position, HalfExtents(targetDropOff));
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
                if (carriedResourceType != ResourceType.NumberEssence) MatchStats.Gathered(teamId, carriedAmount);
                TrainingFlow.Instance?.RecordDeposit(teamId);
                VfxPool.Play("Deposit_" + carriedResourceType, transform.position + Vector3.up);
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
            if (node == targetResource || node.IsDepleted || node.IsFull || node.resourceType != type || !node.UsableBy(teamId)) continue;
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

    // The Town Center or a finished Gathering Camp, whichever is nearest.
    private Building FindNearestDropOff()
    {
        Building nearest = null;
        float minDist = float.MaxValue;

        foreach (var tc in FogOfWarManager.RegisteredBuildings)
        {
            if (tc == null || tc.IsDestroyed || tc.IsUnderConstruction || tc.teamId != teamId) continue;
            if (tc.buildingType != BuildingType.TownCenter && tc.buildingType != BuildingType.GatheringCamp) continue;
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
        // Host only: the enemy that lands the killing blow takes the carried load (clients get it from the snapshot).
        if (CombatSystem.IsAuthority && carriedAmount > 0 && lastAttackerTeam != null && lastAttackerTeam != teamId
            && carriedResourceType != ResourceType.NumberEssence && PlayerEconomy.Instance != null)
        {
            PlayerEconomy.Instance.AddResource(carriedResourceType, carriedAmount, lastAttackerTeam);
            VfxPool.Play("Deposit_" + carriedResourceType, transform.position + Vector3.up);
            carriedAmount = 0;
        }
        base.Die();
    }
}
