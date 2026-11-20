using System;
using System.Collections.Generic;
using UnityEngine;

public class Unit : MonoBehaviour
{
    [Header("Unit Identity")]
    public string unitId;
    public string teamId = "Player1";
    public UnitType unitType = UnitType.Worker;

    [Header("Stats (runtime, initialised from units.json in Start)")]
    public int maxHealth;
    public int currentHealth;
    public int attackDamage;
    public int armor;
    public float attackRange;
    public float attackCooldown;
    public float moveSpeed;
    public int visionRange;
    public int populationCost;

    [Header("Combat & Value System")]
    [Range(0, 10)] public int unitValue; // Section 27: integer [0-10]
    public bool isValueRevealed = false; // Section 26: hidden by default for enemies until MEASURE or combat
    private float valueRevealExpiresAt; // 0 = no expiry (hidden, or permanently revealed by combat)

    /// <summary>seconds &lt;= 0 reveals permanently (combat); a timed reveal never shortens an existing one.</summary>
    public void RevealValue(float seconds = 0f)
    {
        if (seconds <= 0f) valueRevealExpiresAt = 0f;
        else if (!isValueRevealed || valueRevealExpiresAt > 0f)
            valueRevealExpiresAt = Mathf.Max(valueRevealExpiresAt, Time.time + seconds);
        isValueRevealed = true;
    }

    public void ModifyValue(int delta)
    {
        unitValue = ClampValue(unitValue + delta);
    }

    public void SetValue(int newValue)
    {
        unitValue = ClampValue(newValue);
    }

    public static int ClampValue(int value) => Mathf.Clamp(value, 0, 10);

    [Header("Runtime State")]
    public UnitState state = UnitState.Idle;
    public UnitState unitState => state;
    public Unit attackTarget;
    // Not serialized: an Editor fake-null would read as a lost building target (ReferenceEquals in UpdateAttacking).
    [System.NonSerialized] public Building attackTargetBuilding;
    private Vector3 attackTargetBuildingPos;

    /// <summary>buildingId of the Town Center this unit shelters in; hidden, untargetable and idle while set.</summary>
    public string garrisonedIn;
    public bool IsGarrisoned => !string.IsNullOrEmpty(garrisonedIn);
    public int OrderRevision { get; private set; }

    /// <summary>Host and replicas: enter (hide) or leave (show) a garrison. <paramref name="at"/> teleports the unit.</summary>
    public void SetGarrisoned(string buildingId, Vector3? at = null)
    {
        if (garrisonedIn != buildingId) OrderRevision++;
        garrisonedIn = buildingId;
        holdSlot = null;
        bool hidden = IsGarrisoned;
        if (at.HasValue) transform.position = at.Value;
        // Fog owns renderer state: leaving a garrison out of the local player's sight must not draw a hidden enemy.
        var fog = FogOfWarManager.Instance;
        bool drawn = !hidden && (fog == null || fog.ShowsLive(this));
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = drawn;
        foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = !hidden;
        FogOfWarManager.InvalidateVisuals(gameObject);
        FogOfWarManager.VisionChanged();
        if (hidden && CombatSystem.IsAuthority) { CancelPathRequest(); currentPath = null; attackTarget = null; attackTargetBuilding = null; attackMoveTarget = null; march = null; state = UnitState.Idle; }
    }
    public bool holdGround;
    private bool chaseTarget = true;
    // Plan 8.6: engage enemies met on the way, then resume toward this point.
    private Vector3? attackMoveTarget;
    public bool IsAttackMoving => attackMoveTarget.HasValue;
    private Vector3? leashOrigin;
    [System.NonSerialized] public float? formationMoveSpeed; // Synchronized group speed during formation movement
    [System.NonSerialized] public FormationMarch march; // NAV-03: host-side marching formation walking this unit, if any
    public bool IsPlainMove => state == UnitState.Moving && attackTarget == null && attackTargetBuilding == null && !IsDead && !IsGarrisoned;
    public bool IsMarching => march != null && IsPlainMove;
    [System.NonSerialized] public float chargeRun; // metres walked since it last stood still or struck (cavalry charge)

    public Vector3 GetPerimeterApproachPoint(Vector3 center, Vector3 halfExtents)
    {
        // Test 8 compass points around the footprint perimeter
        Vector3[] candidates = new Vector3[]
        {
            center + new Vector3( halfExtents.x + 0.8f, 0,  0),
            center + new Vector3(-halfExtents.x - 0.8f, 0,  0),
            center + new Vector3( 0, 0,  halfExtents.z + 0.8f),
            center + new Vector3( 0, 0, -halfExtents.z - 0.8f),
            center + new Vector3( halfExtents.x + 0.7f, 0,  halfExtents.z + 0.7f),
            center + new Vector3(-halfExtents.x - 0.7f, 0,  halfExtents.z + 0.7f),
            center + new Vector3( halfExtents.x + 0.7f, 0, -halfExtents.z - 0.7f),
            center + new Vector3(-halfExtents.x - 0.7f, 0, -halfExtents.z - 0.7f),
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

    public virtual void Stop()
    {
        OrderRevision++;
        attackMoveTarget = null;
        state = UnitState.Idle;
        currentPath = null;
        formationMoveSpeed = null;
        march = null;
        holdSlot = null;
        returningToSlot = false;
        attackTarget = null;
        attackTargetBuilding = null;
        leashOrigin = null;
        CancelPathRequest();
    }

    public void AttackMove(Vector3 targetPos)
    {
        MoveTo(targetPos);
        attackMoveTarget = targetPos;
    }

    private void ResumeAttackMoveOrIdle()
    {
        attackTarget = null;
        attackTargetBuilding = null;
        leashOrigin = null;
        currentPath = null;
        state = UnitState.Idle;
        // NAV-03: after a fight on the way, back to its slot while the march still walks.
        if (attackMoveTarget.HasValue && march != null && march.Contains(this)) { state = UnitState.Moving; return; }
        if (attackMoveTarget.HasValue) AttackMove(attackMoveTarget.Value);
    }

    protected List<Vector3> currentPath;
    protected int currentPathIndex;
    protected float nextAttackTime;
    protected Animator unitAnimator;
    private Animator mountAnimator; // Cavalry horse: mirrors Speed and Die only

    private void FindAnimators()
    {
        foreach (var a in GetComponentsInChildren<Animator>())
            if (a.name == "Mount") mountAnimator = a;
            else if (unitAnimator == null || a.name == "Model") unitAnimator = a; // props (the bow) carry their own Animator; the rig holder is "Model"
        if (unitAnimator == null) return;
        unitAnimator.fireEvents = false; // Impact is a timing marker, not a callback
        // A crowd that starts every cycle on the same frame moves like one machine: each unit starts somewhere in its loop.
        float phase = UnityEngine.Random.Range(0f, 4f);
        unitAnimator.Update(phase);
        if (mountAnimator != null) mountAnimator.Update(phase);
    }

    public Animator RigAnimator => unitAnimator;
    public Animator MountAnimator => mountAnimator;

    // M5: minimum time between attack-chase repaths, so a fast-moving target can't trigger a new
    // A* search every single frame.
    private float nextChaseRepathTime;
    private const float ChaseRepathInterval = 0.25f;

    // M1: repath when the grid changes mid-route (a building finishes on the path ahead).
    private Vector3 lastPathTargetPos;
    private int pathNavigationRevision = -1;

    // M2: stuck detection — if barely moving while "Moving" for a while, try one repath, then give up.
    private Vector3 stuckCheckPos;
    private float stuckCheckTime;
    private int stuckRepathAttempts;
    private const float StuckCheckInterval = 1.0f;
    private const float StuckMinProgress = 0.3f;
    private const int MaxStuckRepathAttempts = 5;
    private float nextShortcutCheckTime;
    private const float ShortcutCheckInterval = 0.1f;
    private int queueWaitChecks;
    private const int MaxQueueWaitChecks = 10;

    // Steering: velocity eases toward the desired one, so a turn is an arc and pushes never snap the heading.
    private Vector3 velocity;
    private int lastSteerFrame = -1;
    private const float AccelerationPerSpeed = 5f; // full speed in 0.2 s; a 90° turn bends over ~0.3 s
    private const float ArriveSlowdown = 3f;       // speed cap = distance × this on the last leg, so no overshoot
    private const float CatchUp = 1.18f;           // a group member behind its place closes up this much faster
    private const float MaxTurnDegPerSec = 480f;   // body turn-rate cap: an about-face takes ~0.4 s, never a snap
    // A stuck plain move this close to its goal has arrived: the crowd already holds the spot.
    private const float CrowdArriveRadius = 2.5f;
    private float sidestepUntil;
    private float sidestepSign = 1f;
    // NAV-05: the formation slot a group order left this unit on. An idle unit shoved off it (a comrade walking
    // through, a short fight) walks back, so a formation keeps its shape at rest.
    private Vector3? holdSlot;
    private float nextHoldCheck, returnUntil;
    private bool returningToSlot;
    private int holdReturns;                     // walks back without settling; a slot it cannot keep is given up
    private const float HoldDrift = 0.7f, HoldGiveUp = 8f;
    private const float AvoidHorizon = 0.9f;     // seconds ahead a walking unit sees a collision course coming
    private const float MaxPushSpeed = 4f;       // m/s a crowd may shove a unit sideways

    /// <summary>Idle friendly units step aside for traffic instead of blocking it.</summary>
    private bool YieldsToTraffic => (state == UnitState.Idle || returningToSlot) && !holdGround; // a unit stepping back to its slot shoves no one

    protected static int CurrentNavigationRevision()
    {
        var ctx = GridManager.Instance != null ? GridManager.Instance.Context : null;
        return ctx != null ? ctx.NavigationRevision : -1;
    }

    public bool IsDead => currentHealth <= 0;

    // Base stats are applied in Awake so a unit is never "dead" (HP 0) between AddComponent and Start.
    // Unit.Create sets unitType before Awake runs; subclasses fix their type in their own Awake.
    protected virtual void Awake()
    {
        ApplyBaseStats();
    }

    protected virtual void Start()
    {
        if (string.IsNullOrEmpty(unitId))
            unitId = System.Guid.NewGuid().ToString();

        FindAnimators();

        // Register in FogOfWar Entity Registry (avoids FindObjectsByType per-frame)
        FogOfWarManager.RegisterUnit(this);

        // Researched team technologies on top of the base stats
        if (CombatSystem.IsAuthority) PlayerEconomy.Instance.ApplyResearchedTechnologies(this);
    }

    private void ApplyBaseStats()
    {
        var d = GameData.GetUnit(unitType);
        maxHealth = Mathf.Max(1, Mathf.RoundToInt(d.hp * MatchModifiers.UnitHp));
        currentHealth = maxHealth;
        attackDamage = d.baseDamage;
        armor = d.armor;
        attackRange = d.attackRange;
        attackCooldown = d.attackCooldown;
        moveSpeed = d.speed * MatchModifiers.UnitSpeed;
        visionRange = d.visionRadius;
        populationCost = d.populationCost;
        unitValue = d.baseValue;
    }

    /// <summary>Applies one technologies.json effect if it targets this unit ("Military" = every non-Worker unit).</summary>
    public virtual void ApplyTechEffect(GameData.TechEffect e)
    {
        bool targeted = e.target == unitType.ToString() || (e.target == "Military" && unitType != UnitType.Worker);
        if (!targeted) return;

        switch (e.stat)
        {
            case "attackDamage": attackDamage = Mathf.RoundToInt(attackDamage * e.multiply + e.add); break;
            case "armor":        armor = Mathf.RoundToInt(armor * e.multiply + e.add); break;
            case "attackRange":  attackRange = attackRange * e.multiply + e.add; break;
            case "maxHealth":    { int grown = Mathf.RoundToInt(maxHealth * e.multiply + e.add); currentHealth += grown - maxHealth; maxHealth = grown; break; }
            case "moveSpeed":    moveSpeed = moveSpeed * e.multiply + e.add; break;
        }
    }

    /// <summary>
    /// The one way to put a new unit into the world (training, cheats, network replicas).
    /// Stats are applied from units.json in Start.
    /// </summary>
    public static Unit Create(UnitType type, string teamId, Vector3 position)
    {
        // Body = collider standing on the ground at the root; the model is only a child visual (WorldDecorator).
        var obj = new GameObject($"{teamId}_{type}");
        position.y = MapVisualBuilder.GetTerrainHeightAtWorld(position);
        obj.transform.position = position;
        var body = obj.AddComponent<CapsuleCollider>();
        body.center = new Vector3(0f, 1f, 0f);
        body.height = 2f;
        body.radius = 0.5f;

        // Inactive while adding the component so Awake runs after unitType is set.
        obj.SetActive(false);
        Unit unit = (type == UnitType.Worker) ? obj.AddComponent<WorkerUnit>() : obj.AddComponent<Unit>();
        unit.unitType = type;
        unit.teamId = teamId;
        obj.SetActive(true);

        if (WorldDecorator.Instance != null) WorldDecorator.Instance.DecorateUnit(unit);
        if (type == UnitType.Cavalry || type == UnitType.Siege) obj.AddComponent<FootDust>();
        return unit;
    }

    protected virtual void Update()
    {
        if (IsDead || GameVictoryManager.Instance?.IsGameEnded == true) return;

        if (valueRevealExpiresAt > 0f && Time.time >= valueRevealExpiresAt)
        {
            isValueRevealed = false;
            valueRevealExpiresAt = 0f;
        }

        UpdateAnimationState();

        // Freeze actions while in lobby before match starts
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
        {
            return;
        }

        // A client replica never simulates; ClientNetworkSync applies host position and state.
        if (!CombatSystem.IsAuthority)
        {
            UpdateGroundAndBridgeHeight();
            return;
        }

        if (IsGarrisoned) return;

        // M7: avoidance and ground/bridge height are common per-frame steps that must run exactly
        // once regardless of which state-specific logic runs below — WorkerUnit overrides
        // RunStateMachine (not Update) for its Gathering/Carrying/Constructing states so it always
        // gets both without duplicating (or skipping) either.
        ApplyCollisionAvoidance();
        // Gathering, building or carrying ends the formation stand; a fight (auto-engage) does not.
        if (holdSlot.HasValue && state != UnitState.Idle && state != UnitState.Moving && state != UnitState.Attacking) holdSlot = null;
        // Path still queued: no state logic may run (and replace the order) until it is planned.
        if (pendingMove.HasValue) { UpdateGroundAndBridgeHeight(); return; }
        RunStateMachine();
        UpdateGroundAndBridgeHeight();
    }

    /// <summary>State-specific behaviour only — no avoidance/ground-height here (see Update()).</summary>
    protected virtual void RunStateMachine()
    {
        // P2-1: AutoRetaliate — if Idle and an enemy enters aggro radius, automatically attack
        bool simulatesCombat = CombatSystem.IsAuthority;
        // Every arrival/give-up path ends in Idle, so Idle is where an attack-move ends.
        if (state == UnitState.Idle) { attackMoveTarget = null; chargeRun = 0f; }
        if ((state == UnitState.Idle || (state == UnitState.Moving && attackMoveTarget.HasValue)) && simulatesCombat)
        {
            CheckAggroRadius();
        }

        switch (state)
        {
            case UnitState.Idle:
                ReturnToHoldSlot();
                break;
            case UnitState.Moving:
                UpdateMovement();
                break;
            case UnitState.Attacking:
                if (simulatesCombat) UpdateAttacking();
                break;
        }
    }

    /// <summary>
    /// Dynamic 3D Ground & Bridge Height Tracking.
    /// Smoothly snaps unit vertical position to terrain surface and arched bridge decks. The grid alone keeps a
    /// unit on the deck (NAV-05). Runs every frame regardless of state, so it catches drift from any source.
    /// </summary>
    protected virtual void UpdateGroundAndBridgeHeight()
    {
        Vector3 clampedXZ = ClampToMap(transform.position);
        bool onBridge = BridgeCrossing.TryGetBridgeSurfaceY(clampedXZ, out float bridgeY);
        float targetY = onBridge ? bridgeY : MapVisualBuilder.GetTerrainHeightAtWorld(clampedXZ);

        // The bridge deck is a fully known, smooth curve (no terrain noise to hide), so track it
        // exactly instead of damping toward it — the damped lerp let a fast-moving unit visibly lag
        // behind the arch's steeper sections and clip partway through the deck. Off-bridge terrain
        // still lerps, since that damping is what hides small ground-noise jitter there.
        float newY = onBridge ? targetY : Mathf.Lerp(transform.position.y, targetY, Time.deltaTime * 18f);
        transform.position = new Vector3(clampedXZ.x, newY, clampedXZ.z);
    }

    // A client replica has no path (it never plans one); the host's Moving state drives its walk animation.
    protected bool IsWalking => CombatSystem.IsAuthority
        ? currentPath != null && currentPathIndex < currentPath.Count || IsMarching && velocity.sqrMagnitude > 0.04f
        : state == UnitState.Moving;

    // Separation pushes are not grid-checked off the map (NodeFromWorldPoint clamps), so keep units on the grid.
    private static Vector3 ClampToMap(Vector3 p)
    {
        var gm = GridManager.Instance;
        if (gm == null) return p;
        float cell = gm.nodeRadius * 2f;
        float hx = gm.gridSizeX * cell * 0.5f - cell * 0.5f, hz = gm.gridSizeY * cell * 0.5f - cell * 0.5f;
        p.x = Mathf.Clamp(p.x, -hx, hx);
        p.z = Mathf.Clamp(p.z, -hz, hz);
        return p;
    }

    // Animation only. A path that exists for a single frame (re-approach, retarget) must not drop a gatherer out of its
    // work pose and back; walking has to hold for WalkDebounce to show, and ends at once.
    private const float WalkDebounce = 0.15f;
    private float walkingFor;
    protected bool animWalking;

    // Feet must not slide: locomotion is driven by the ground the unit really covers. Speed is the measured planar speed in
    // the animated model's own units (world speed / its scale); the blend tree thresholds are the clips' no-slide speeds
    // (UnitAnimatorBuilder), so stride and cadence follow speed, slope slow-downs and tech bonuses alike.
    private Vector3 lastAnimPos;
    private float groundSpeed;
    private const float SpeedSmoothing = 0.12f; // seconds: one corrective nudge never reads as a stride

    private static void DriveLocomotion(Animator a, float worldSpeed)
    {
        float s = worldSpeed / Mathf.Max(0.01f, a.transform.lossyScale.x);
        float walk = a.GetFloat(WalkNaturalId), run = a.GetFloat(RunNaturalId);
        a.SetFloat(SpeedId, s);
        a.SetFloat(LocoRateId, run > 0.01f && s > run ? s / run : 1f); // past the run clip, play it faster
        a.SetFloat(CarryRateId, walk > 0.01f ? Mathf.Clamp(s / walk, 0.6f, 1.8f) : 1f);
    }

    private static readonly int SpeedId = Animator.StringToHash("Speed"), LocoRateId = Animator.StringToHash("LocoRate"),
        CarryRateId = Animator.StringToHash("CarryRate"), WalkNaturalId = Animator.StringToHash("WalkNatural"),
        RunNaturalId = Animator.StringToHash("RunNatural");

    protected virtual void UpdateAnimationState()
    {
        if (unitAnimator == null) FindAnimators();
        walkingFor = IsWalking ? walkingFor + Time.deltaTime : 0f;
        animWalking = walkingFor > 0f && (animWalking || walkingFor >= WalkDebounce);
        Vector3 pos = transform.position, step = pos - lastAnimPos;
        step.y = 0f;
        lastAnimPos = pos;
        float dt = Time.deltaTime;
        if (dt > 0f)
        {
            float measured = step.magnitude / dt;
            if (measured > moveSpeed * 3f + 1f) measured = 0f; // a snap (spawn, teleport, resync) is not a stride
            groundSpeed = Mathf.Lerp(groundSpeed, animWalking ? measured : 0f, 1f - Mathf.Exp(-dt / SpeedSmoothing));
        }
        if (unitAnimator != null)
        {
            bool isMoving = animWalking;
            if (mountAnimator != null) DriveLocomotion(mountAnimator, groundSpeed);
            bool attacking = state == UnitState.Attacking && !isMoving;
            DriveLocomotion(unitAnimator, groundSpeed);
            unitAnimator.SetBool("IsAttacking", attacking);
            unitAnimator.SetFloat("StrikeSpeed", StrikeSpeed);
            // Raised shield; while attacking the Spearman's AttackIdle is already the block pose.
            if (unitType == UnitType.Spearman) unitAnimator.SetBool("IsBracing", !attacking && IsShieldWall);
            // A client never runs UpdateAttacking; it swings on the same cooldown from the synced Attacking state.
            if (attacking && !CombatSystem.IsAuthority && Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + attackCooldown;
                PlayStrike();
                float untilImpact = StrikeTiming.y / StrikeSpeed;
                if (IsRanged) clientShotAt = Time.time + untilImpact;   // loosed with the animation, not when the draw starts
                else AudioService.PlaySwing(transform.position + Vector3.up, untilImpact);
            }
            // A client does not know the target; the nearest visible enemy is close enough for a visual.
            if (clientShotAt > 0f && Time.time >= clientShotAt)
            {
                clientShotAt = -1f;
                Unit near = FindNearestEnemy(WeatherAttackRange + 1f);
                if (near != null) FireProjectile(near.transform.position);
            }
        }
    }

    private float clientShotAt = -1f;

    /// <summary>rules.md "Formation Combat": standing Spearman with enough standing Spearmen of its team beside it.</summary>
    // ponytail: GatherNearbyUnits reaches >= 2 m, enough for shieldWallRadius 2; a larger radius needs a wider query.
    public bool IsShieldWall
    {
        get
        {
            if (unitType != UnitType.Spearman || IsDead || IsWalking) return false;
            var c = GameData.Constants.combat;
            int n = 0;
            foreach (var o in GatherNearbyUnits(transform.position))
                if (o != null && o != this && o.unitType == UnitType.Spearman && o.teamId == teamId && !o.IsWalking
                    && FlatDistance(o.transform.position, transform.position) <= c.shieldWallRadius && ++n >= c.shieldWallMinNeighbours)
                    return true;
            return false;
        }
    }

    /// <summary>Upper-body hit reaction (Spearman: block) and hit VFX; visual only (host damage, client HP drop).</summary>
    public void PlayHit(Vector3? attackerPos = null)
    {
        if (IsDead) return;
        if (unitAnimator != null) unitAnimator.SetTrigger("Hit");
        Vector3 at = transform.position + Vector3.up;
        bool blocked = unitType == UnitType.Spearman;
        if (attackerPos.HasValue)
        {
            // The burst is spherical, so direction comes from where it appears: on the face the blow landed on.
            Vector3 toward = attackerPos.Value - transform.position;
            toward.y = 0f;
            if (toward.sqrMagnitude > 0.01f)
            {
                toward.Normalize();
                at += toward * 0.45f;
                blocked &= !IsWalking && Vector3.Dot(transform.forward, toward) > 0.3f; // shield only answers blows from the front
            }
        }
        VfxPool.Play(blocked ? "Block_Spark" : "Hit_Flash", at);
    }

    public void PlayCast()
    {
        if (unitAnimator != null) unitAnimator.SetTrigger("Cast");
    }

    // Strike clip length and its "Impact" marker (seconds), per controller. The marker is read, never fired.
    private static readonly Dictionary<RuntimeAnimatorController, Vector2> StrikeTimings = new Dictionary<RuntimeAnimatorController, Vector2>();
    private Vector2 StrikeTiming
    {
        get
        {
            var rac = unitAnimator != null ? unitAnimator.runtimeAnimatorController : null;
            if (rac == null) return Vector2.zero;
            if (!StrikeTimings.TryGetValue(rac, out var t))
            {
                foreach (var clip in rac.animationClips)
                    foreach (var e in clip.events)
                        if (e.functionName == "Impact") t = new Vector2(clip.length, e.time);
                StrikeTimings[rac] = t;
            }
            return t;
        }
    }

    // A strike clip longer than the cooldown is sped up so every swing finishes before the next one.
    private float StrikeSpeed => attackCooldown > 0f ? Mathf.Max(1f, StrikeTiming.x / attackCooldown) : 1f;

    private float impactAt = -1f;
    private int lastStrikeFrame;

    // The swing starts on the frame its damage timer starts. A trigger waits for a state that accepts it (a unit nudged by
    // its neighbours is briefly walking), then swings late with no blow, the next swing lands with no swing: lost sync.
    private static readonly int StrikeState = Animator.StringToHash("Strike");
    private void PlayStrike()
    {
        if (unitAnimator == null) return;
        for (int layer = unitAnimator.layerCount - 1; layer >= 0; layer--)
            if (unitAnimator.HasState(layer, StrikeState)) { unitAnimator.CrossFadeInFixedTime(StrikeState, 0.06f, layer, 0f); return; }
    }

    /// <summary>
    /// Host: a swing starts on the cooldown tick and its damage lands at the clip's Impact point, only if the unit is
    /// still in range then (this is called every in-range frame; a skipped frame means the swing was interrupted).
    /// </summary>
    private bool StrikeLands()
    {
        if (lastStrikeFrame != Time.frameCount - 1) impactAt = -1f;
        lastStrikeFrame = Time.frameCount;
        if (impactAt < 0f && Time.time >= nextAttackTime)
        {
            nextAttackTime = Time.time + attackCooldown;
            impactAt = Time.time + StrikeTiming.y / StrikeSpeed;
            PlayStrike();
            if (!IsRanged) AudioService.PlaySwing(transform.position + Vector3.up, impactAt - Time.time);
        }
        if (impactAt < 0f || Time.time < impactAt) return false;
        impactAt = -1f;
        return true;
    }

    private const float AggroRadius = 4.0f;
    private const float UnitSeparation = 1.15f; // 1.0m capsule diameter + 0.15m comfort radius
    // Separation holds units >= UnitSeparation apart, so a shorter melee reach could never land a hit.
    private const float MinUnitReach = UnitSeparation + 0.25f;
    private const float RiderStrikeAngle = 40f;   // target this far to the right of the horse's heading
    // The walkable tile nearest a footprint sits 0.5 m off a face and ~0.7 m off a corner (the grid blocks
    // only the footprint), so a melee unit strikes from right against the wall.
    private const float MinBuildingReach = 1.2f;
    private float nextAggroCheckTime = 0f;

    // M6 (partial): shared NonAlloc buffer for all per-unit overlap checks — removes the per-call
    // Collider[] heap allocation Physics.OverlapSphere makes internally. Safe to share because all
    // calls happen sequentially on the main thread with no reentrancy between them.
    // 64, not 24: in a crowd, unit capsules alone filled 24 slots and the building collider was never seen.
    private static readonly Collider[] SharedOverlapBuffer = new Collider[64];

    protected virtual void CheckAggroRadius()
    {
        // Throttle check to every 0.4s to avoid per-frame overlap costs
        if (Time.time < nextAggroCheckTime) return;
        nextAggroCheckTime = Time.time + 0.4f;

        float radius = holdGround ? Mathf.Max(MinUnitReach, attackRange) : AggroRadius;
        int count = Physics.OverlapSphereNonAlloc(transform.position, radius, SharedOverlapBuffer);
        Unit closestEnemy = null;
        float closestDist = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider c = SharedOverlapBuffer[i];
            if (c == null) continue;
            Unit u = c.GetComponentInParent<Unit>();
            if (u == null || u == this || u.IsDead || u.teamId == teamId || !CanSee(u)) continue;
            float d = Vector3.Distance(transform.position, u.transform.position);
            if (d < closestDist) { closestDist = d; closestEnemy = u; }
        }
        if (closestEnemy != null)
        {
            AutoEngage(closestEnemy);
        }
    }

    // Per-frame spatial hash over RegisteredUnits. Separation and occupancy only look <= 1.3 m away, so a
    // 3x3 cell query replaces a full scan per unit (O(N^2) per frame). 2 m cells leave margin for units that
    // moved after this frame's bucketing. The returned list is shared: never nest two queries.
    private const float NeighbourCellSize = 2f;
    private static readonly Dictionary<long, List<Unit>> NeighbourCells = new Dictionary<long, List<Unit>>();
    private static readonly Stack<List<Unit>> NeighbourListPool = new Stack<List<Unit>>();
    private static readonly List<Unit> NearbyUnits = new List<Unit>(32);
    private static int neighbourCellsFrame = -1;

    private static long NeighbourCellKey(int cx, int cz) => ((long)cx << 32) | (uint)cz;

    protected static List<Unit> GatherNearbyUnits(Vector3 pos)
    {
        if (neighbourCellsFrame != Time.frameCount)
        {
            neighbourCellsFrame = Time.frameCount;
            foreach (var list in NeighbourCells.Values) { list.Clear(); NeighbourListPool.Push(list); }
            NeighbourCells.Clear();
            foreach (var u in FogOfWarManager.RegisteredUnits)
            {
                if (u == null || u.IsDead) continue;
                Vector3 p = u.transform.position;
                long key = NeighbourCellKey(Mathf.FloorToInt(p.x / NeighbourCellSize), Mathf.FloorToInt(p.z / NeighbourCellSize));
                if (!NeighbourCells.TryGetValue(key, out var cell))
                {
                    cell = NeighbourListPool.Count > 0 ? NeighbourListPool.Pop() : new List<Unit>(8);
                    NeighbourCells[key] = cell;
                }
                cell.Add(u);
            }
        }

        NearbyUnits.Clear();
        int ccx = Mathf.FloorToInt(pos.x / NeighbourCellSize), ccz = Mathf.FloorToInt(pos.z / NeighbourCellSize);
        for (int ox = -1; ox <= 1; ox++)
            for (int oz = -1; oz <= 1; oz++)
                if (NeighbourCells.TryGetValue(NeighbourCellKey(ccx + ox, ccz + oz), out var cell))
                    NearbyUnits.AddRange(cell);
        return NearbyUnits;
    }

    protected void ApplyCollisionAvoidance()
    {
        Vector3 positionBeforePush = transform.position;

        // 1. Building / Resource Node / Obstacle Push (Displaces unit outside solid object colliders)
        int obstacleCount = Physics.OverlapSphereNonAlloc(transform.position, 0.9f, SharedOverlapBuffer);
        for (int i = 0; i < obstacleCount; i++)
        {
            Collider c = SharedOverlapBuffer[i];
            if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;

            bool isObstacle = (c.GetComponentInParent<Building>() != null) ||
                             (c.GetComponentInParent<ResourceNode>() != null) ||
                             (c.GetComponentInParent<ArithmeticObelisk>() != null);

            if (isObstacle)
            {
                Vector3 closestOnBuilding = c.ClosestPoint(transform.position);
                Vector3 pushOut = transform.position - closestOnBuilding;
                pushOut.y = 0;

                float pushDist = pushOut.magnitude;
                float minSafeDist = GridManager.ObstacleClearance; // = the grid's gap, so path and push agree
                if (pushDist < minSafeDist)
                {
                    Vector3 pushNorm = (pushDist > 0.001f) ? pushOut : transform.position - c.transform.position;
                    pushNorm.y = 0f; // Separation is planar; terrain and bridges own ground height.
                    pushNorm = pushNorm == Vector3.zero ? Vector3.forward : pushNorm.normalized;

                    float overlap = minSafeDist - pushDist;
                    transform.position += pushNorm * overlap;
                }
            }
        }

        Vector3 positionAfterObstaclePush = transform.position;

        // 2. Unit-to-Unit Separation Steering (Pushes units apart so they never overlap or ghost through each other)
        var regUnits = FogOfWarManager.RegisteredUnits;
        if (regUnits != null && regUnits.Count > 0)
        {
            // NAV-05: an overlap resolves over a few frames (at most MaxPushSpeed), never in one visible pop.
            Vector3 unitPush = Vector3.zero;
            foreach (var otherUnit in GatherNearbyUnits(transform.position))
            {
                if (otherUnit == null || otherUnit == this || otherUnit.IsDead) continue;

                float d = Vector3.Distance(transform.position, otherUnit.transform.position);
                float minSafeDist = UnitSeparation;
                if (d < minSafeDist)
                {
                    Vector3 pushDir = (transform.position - otherUnit.transform.position);
                    pushDir.y = 0;
                    if (pushDir.sqrMagnitude < 0.001f)
                    {
                        pushDir = new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), 0, UnityEngine.Random.Range(-0.5f, 0.5f));
                    }

                    unitPush += pushDir.normalized * ((minSafeDist - d) * PushShare(otherUnit));
                }
            }
            transform.position += Vector3.ClampMagnitude(unitPush, MaxPushSpeed * Time.deltaTime);
        }
        else
        {
            int unitCount = Physics.OverlapSphereNonAlloc(transform.position, UnitSeparation, SharedOverlapBuffer);
            for (int i = 0; i < unitCount; i++)
            {
                Collider c = SharedOverlapBuffer[i];
                if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;

                Unit otherUnit = c.GetComponentInParent<Unit>();
                if (otherUnit != null && !otherUnit.IsDead)
                {
                    float d = Vector3.Distance(transform.position, otherUnit.transform.position);
                    float minSafeDist = UnitSeparation;
                    if (d < minSafeDist)
                    {
                        Vector3 pushDir = (transform.position - otherUnit.transform.position);
                        pushDir.y = 0;
                        if (pushDir == Vector3.zero) pushDir = new Vector3(UnityEngine.Random.Range(-0.1f, 0.1f), 0, UnityEngine.Random.Range(-0.1f, 0.1f));

                        float pushFactor = (minSafeDist - d) * 0.6f;
                        transform.position += pushDir.normalized * pushFactor;
                    }
                }
            }
        }

        // M3: if the combined pushes above shoved the unit onto an unwalkable tile (e.g. squeezed
        // between two obstacles into a water/building cell), undo the displacement rather than let the
        // unit stand somewhere the grid doesn't consider walkable. Exception: a unit that already stood
        // on an unwalkable tile (a building was placed on top of it) keeps the obstacle push out of the
        // footprint — otherwise it could never leave. Unit separation and water stay strict.
        var grid = GridManager.Instance;
        if (grid != null)
        {
            Node afterPush = grid.NodeFromWorldPoint(transform.position);
            if (afterPush != null && !afterPush.isWalkable)
            {
                Node before = grid.NodeFromWorldPoint(positionBeforePush);
                Node afterObstacle = grid.NodeFromWorldPoint(positionAfterObstaclePush);
                bool keepObstaclePush = afterObstacle != null && (afterObstacle.isWalkable ||
                    (before != null && !before.isWalkable && afterObstacle.terrainType != TerrainType.Water));
                transform.position = keepObstaclePush ? positionAfterObstaclePush : positionBeforePush;
            }
        }
    }

    // Each unit of an overlapping pair applies its own share of the separation (shares sum to 1). An idle
    // friendly takes most of it, so a walking unit shoulders through a resting crowd instead of stalling.
    private float PushShare(Unit other)
    {
        if (other.teamId != teamId || YieldsToTraffic == other.YieldsToTraffic) return 0.5f;
        return YieldsToTraffic ? 0.85f : 0.15f;
    }

    public virtual void MoveTo(Vector3 targetPos, bool changeState = true)
    {
        // A client replica never simulates (host position/state arrive by snapshot), so it never searches a path.
        if (IsDead || IsGarrisoned || !CombatSystem.IsAuthority) return;
        if (changeState) { OrderRevision++; attackMoveTarget = null; leashOrigin = null; march = null; holdSlot = null; returningToSlot = false; holdReturns = 0; }
        PlanPath(targetPos, changeState, resetStuck: true);
    }

    // NAV-02: paths come from the one Pathfinding queue (FIFO, per-frame time budget). While a request is pending
    // the unit's state logic waits, so an idle-only reaction (retaliation) can't replace the order before it is planned.
    private Vector3? pendingMove;
    private bool pendingChangeState, pendingResetStuck;
    private Vector3 pendingFrom;
    private System.Action<List<Vector3>> onPathResult;

    private void PlanPath(Vector3 targetPos, bool changeState, bool resetStuck)
    {
        pendingMove = null;

        // If already within arrival distance of target, consider arrived
        if (Vector3.Distance(transform.position, targetPos) <= 0.35f)
        {
            CancelPathRequest();
            currentPath = null;
            currentPathIndex = 0;
            if (changeState && state == UnitState.Moving) state = UnitState.Idle;
            return;
        }

        if (Pathfinding.Instance == null)
        {
            Debug.LogWarning($"[Unit] {unitType} ({teamId}): no Pathfinding — unit stays put.");
            return;
        }

        if (string.IsNullOrEmpty(unitId)) unitId = System.Guid.NewGuid().ToString();
        pendingMove = targetPos;
        pendingChangeState = changeState;
        pendingResetStuck = resetStuck;
        pendingFrom = transform.position;
        if (changeState) state = UnitState.Moving;
        onPathResult ??= ApplyPath;
        Pathfinding.Instance.RequestPath(unitId, pendingFrom, targetPos, onPathResult);
    }

    private void CancelPathRequest()
    {
        if (!pendingMove.HasValue) return;
        pendingMove = null;
        Pathfinding.Instance?.CancelRequest(unitId);
    }

    private void ApplyPath(List<Vector3> path)
    {
        if (!pendingMove.HasValue || IsDead || IsGarrisoned || !CombatSystem.IsAuthority) { pendingMove = null; return; }
        Vector3 targetPos = pendingMove.Value;
        bool changeState = pendingChangeState, resetStuck = pendingResetStuck;

        // Pushed more than about a tile while waiting: the route's start no longer fits, so ask again.
        if (FlatDistance(transform.position, pendingFrom) > 1f)
        {
            PlanPath(targetPos, changeState, resetStuck);
            return;
        }
        pendingMove = null;

        if (path != null && path.Count > 0)
        {
            currentPath = path;
            // path[0] is the centre of the tile the unit already stands in; walking back to it first
            // makes a unit near a tile edge step backwards. A far path[0] is a substituted start
            // (unit stood on an unwalkable tile) and must be reached first.
            Vector3 first = path[0];
            currentPathIndex = (path.Count > 1 &&
                new Vector2(first.x - transform.position.x, first.z - transform.position.z).sqrMagnitude < 0.75f * 0.75f) ? 1 : 0;
            lastPathTargetPos = targetPos;
            pathNavigationRevision = CurrentNavigationRevision();
            stuckCheckPos = transform.position;
            stuckCheckTime = Time.time + StuckCheckInterval;
            if (resetStuck) { stuckRepathAttempts = 0; queueWaitChecks = 0; }
            if (changeState) state = UnitState.Moving;
            return;
        }

        // P0-2: no route — never a direct line (the target may be inside a building), and never the old route either.
        currentPath = null;
        if (changeState) StopWalking();
        Debug.LogWarning($"[Unit] {unitType} ({teamId}): A* path to {targetPos:F1} returned null — unit stays put.");
    }

    protected virtual void UpdateMovement()
    {
        if (IsMarching && MarchStep()) return;
        if (returningToSlot && Time.time > returnUntil) { StopWalking(); return; } // close enough: never an endless shuffle
        if (currentPath == null || currentPathIndex >= currentPath.Count)
        {
            returningToSlot = false;
            if (state == UnitState.Moving)
            {
                state = UnitState.Idle;
                formationMoveSpeed = null;
            }
            return;
        }

        // M1: the grid changed since this path was planned (a building finished or was destroyed
        // somewhere on the map) — repath to the same destination instead of walking a stale route.
        // Every building stamp/clear on the map bumps the revision, so only units whose remaining route
        // now crosses a blocked tile, or whose destination had been substituted (it may be reachable
        // now), re-plan; the rest keep their still-valid path.
        int navRev = CurrentNavigationRevision();
        if (navRev != pathNavigationRevision)
        {
            pathNavigationRevision = navRev;
            Vector3 end = currentPath[currentPath.Count - 1];
            bool endSubstituted = new Vector2(end.x - lastPathTargetPos.x, end.z - lastPathTargetPos.z).sqrMagnitude > 1f;
            if (endSubstituted || RemainingPathBlocked())
            {
                MoveTo(lastPathTargetPos, changeState: false);
                if (currentPath == null || currentPathIndex >= currentPath.Count) return;
            }
        }

        // M2: stuck detection — barely moving for a full second while trying to. A unit queued behind a
        // walking comrade waits; otherwise it sidesteps and repaths. A plain move already close to its goal
        // has arrived (the crowd holds the spot); only a far move with no progress gives up, after several tries.
        if (Time.time >= stuckCheckTime)
        {
            float progressed = FlatDistance(transform.position, stuckCheckPos);
            stuckCheckPos = transform.position;
            stuckCheckTime = Time.time + StuckCheckInterval;

            if (progressed < StuckMinProgress && queueWaitChecks < MaxQueueWaitChecks && IsQueuedBehindUnit())
            {
                queueWaitChecks++;
            }
            else if (progressed < StuckMinProgress)
            {
                bool closeEnough = state == UnitState.Moving &&
                    FlatDistance(transform.position, currentPath[currentPath.Count - 1]) <= CrowdArriveRadius;
                if (closeEnough || stuckRepathAttempts >= MaxStuckRepathAttempts)
                {
                    // Only a plain move ends here; a gather/carry/attack/build order keeps its state and
                    // re-plans its own approach instead of silently dropping the job.
                    StopWalking();
                    return;
                }
                // A stuck repath keeps counting toward the give-up (a fresh order resets the counters).
                stuckRepathAttempts++;
                sidestepSign = -sidestepSign;
                sidestepUntil = Time.time + 0.75f;
                PlanPath(lastPathTargetPos, changeState: false, resetStuck: false);
                if (currentPath == null || currentPathIndex >= currentPath.Count) return;
            }
            else
            {
                stuckRepathAttempts = 0;
                queueWaitChecks = 0;
            }
        }

        // Once a turn or a push lets the unit see past its waypoint, it heads straight for the next one; near a
        // corner this switches early, and the eased velocity below rounds the turn into an arc.
        if (Time.time >= nextShortcutCheckTime && currentPathIndex + 1 < currentPath.Count && Pathfinding.Instance != null)
        {
            nextShortcutCheckTime = Time.time + ShortcutCheckInterval;
            if (Pathfinding.Instance.HasClearLine(transform.position, currentPath[currentPathIndex + 1])) currentPathIndex++;
        }

        Vector3 targetNodePos = currentPath[currentPathIndex];
        targetNodePos.y = transform.position.y;

        float distToWaypoint = FlatDistance(transform.position, targetNodePos);
        bool isFinalWaypoint = (currentPathIndex == currentPath.Count - 1);
        float threshold = isFinalWaypoint ? 0.35f : 0.6f;

        // A plain move stops cleanly if a resting comrade already stands on its target spot. Gather, carry,
        // attack and build approaches share this path but end by their own range checks, so they walk on.
        // A formation member walks on: its slot is its own, and a comrade resting there steps back to its own slot.
        if (isFinalWaypoint && state == UnitState.Moving && distToWaypoint <= 1.2f && !formationMoveSpeed.HasValue && !holdSlot.HasValue)
        {
            bool occupied = false;
            if (FogOfWarManager.RegisteredUnits != null)
            {
                foreach (var other in GatherNearbyUnits(targetNodePos))
                {
                    if (other == null || other == this || other.IsDead || other.IsWalking) continue;
                    if (FlatDistance(other.transform.position, targetNodePos) < 0.85f)
                    {
                        occupied = true;
                        break;
                    }
                }
            }
            if (occupied)
            {
                StopWalking();
                return;
            }
        }

        if (distToWaypoint <= threshold)
        {
            currentPathIndex++;
            if (currentPathIndex >= currentPath.Count)
            {
                StopWalking();
                return;
            }
            targetNodePos = currentPath[currentPathIndex];
            targetNodePos.y = transform.position.y;
            distToWaypoint = FlatDistance(transform.position, targetNodePos);
            isFinalWaypoint = (currentPathIndex == currentPath.Count - 1);
        }

        // A plain group mover on its own path is off its place (outside the march, detouring, finishing late): it
        // catches up instead of crawling at the group's pace. Attack-move groups keep the shared pace.
        float baseSpeed = formationMoveSpeed.HasValue ? formationMoveSpeed.Value * (attackMoveTarget == null ? CatchUp : 1f) : moveSpeed;
        float actualSpeed = baseSpeed * WeatherSpeed;
        if (isFinalWaypoint) actualSpeed = Mathf.Min(actualSpeed, Mathf.Max(0.5f, distToWaypoint * ArriveSlowdown));
        SteerToward(targetNodePos, baseSpeed, actualSpeed);
    }

    private float WeatherSpeed => WeatherManager.Instance != null ? WeatherManager.Instance.GetSpeedMultiplier(transform.position) : 1.0f;

    // NAV-03: heads for the slot the march holds. False hands the frame to the unit's own path: the shared route is
    // still pending, or no clear line reaches the slot. Once the anchor arrives the unit walks its own path to its
    // final slot and leaves the march.
    private bool MarchStep()
    {
        if (!march.TryGetTarget(this, out Vector3 target, out bool final))
        {
            if (!march.Contains(this)) { march = null; return false; }
            return currentPath == null || currentPathIndex >= currentPath.Count;
        }
        if (Time.time >= nextMarchLineCheck)
        {
            nextMarchLineCheck = Time.time + 0.25f;
            marchLineClear = Pathfinding.Instance != null && Pathfinding.Instance.HasClearLine(transform.position, target);
            // NAV-05: no straight line to the slot: the member's spot on the route itself is the reachable stand-in.
            marchTrail = !marchLineClear && !final ? march.TrailOf(this) : (Vector3?)null;
            if (marchTrail.HasValue && !Pathfinding.Instance.HasClearLine(transform.position, marchTrail.Value)) marchTrail = null;
        }
        if (final)
        {
            // The block arrived facing the ordered way, so the last step is a short straight walk into the slot.
            // The walk in gets the time its distance needs plus slack; blocked or jostled past that, the own path
            // (with its stuck handling) finishes it.
            if (marchFinalSince < 0f) marchFinalSince = Time.time + 3f + 1.5f * FlatDistance(transform.position, target) / Mathf.Max(0.5f, moveSpeed);
            if (!marchLineClear || Time.time > marchFinalSince)
            {
                march = null;
                PlanPath(target, changeState: false, resetStuck: true);
                return true;
            }
            target.y = transform.position.y;
            float left = FlatDistance(transform.position, target);
            if (left <= 0.3f)
            {
                march = null;
                holdSlot = target;
                currentPath = null;
                velocity = Vector3.zero;
                state = UnitState.Idle;
                formationMoveSpeed = null;
                return true;
            }
            SteerToward(target, moveSpeed, Mathf.Min(moveSpeed * WeatherSpeed * CatchUp, Mathf.Max(0.5f, left * ArriveSlowdown)));
            return true;
        }
        if (!marchLineClear && !marchTrail.HasValue)
        {
            if (currentPath == null || Time.time >= nextMarchRepath)
            {
                nextMarchRepath = Time.time + 1f;
                PlanPath(target, changeState: false, resetStuck: false);
            }
            return currentPath == null;
        }
        currentPath = null;
        if (!marchLineClear) target = marchTrail.Value;
        target.y = transform.position.y;
        float dist = FlatDistance(transform.position, target);
        // Keeps pace with the slot; behind it, closes the gap at up to CatchUp × its own (weather) speed.
        SteerToward(target, moveSpeed, Mathf.Min(moveSpeed * WeatherSpeed * CatchUp, march.Pace + dist * ArriveSlowdown));
        return true;
    }

    /// <summary>NAV-05: a group order enlisted this unit in a march; its own pending path is dropped (the shared route
    /// leads) and it stands until the route comes.</summary>
    public void JoinMarch(FormationMarch m)
    {
        CancelPathRequest();
        marchFinalSince = -1f;
        currentPath = null;
        holdSlot = null;
        march = m;
    }

    /// <summary>The march found no shared route: walk the own path to the final slot instead.</summary>
    public void MarchReleased(Vector3 finalSlot)
    {
        march = null;
        if (state == UnitState.Moving) PlanPath(finalSlot, changeState: false, resetStuck: true);
    }

    private void ReturnToHoldSlot()
    {
        if (!holdSlot.HasValue || Time.time < nextHoldCheck) return;
        nextHoldCheck = Time.time + 0.5f;
        Vector3 slot = holdSlot.Value;
        float off = FlatDistance(transform.position, slot);
        if (off < HoldDrift) { holdReturns = 0; return; }
        // Chased far away, or shoved off again and again (a crowd that wants the spot): it stands where it is now.
        if (off > HoldGiveUp || holdReturns >= 4) { holdSlot = null; holdReturns = 0; return; }
        // A resting unit already on the spot keeps it. If that one stands off its own slot (two members settled in
        // each other's places), they swap: it now holds where it stands and this one takes its old slot, so a chain
        // of misplaced members untangles instead of each waiting on the next forever.
        Unit occupant = null;
        foreach (var other in GatherNearbyUnits(slot))
            if (other != null && other != this && !other.IsDead && !other.IsWalking && FlatDistance(other.transform.position, slot) < 0.6f) { occupant = other; break; }
        if (occupant != null)
        {
            if (occupant.teamId != teamId || !occupant.holdSlot.HasValue || FlatDistance(occupant.transform.position, occupant.holdSlot.Value) < HoldDrift) return;
            (holdSlot, occupant.holdSlot) = (occupant.holdSlot, slot);
            occupant.holdReturns = 0;
            slot = holdSlot.Value;
            off = FlatDistance(transform.position, slot);
            if (off < HoldDrift) { holdReturns = 0; return; }
        }
        holdReturns++;
        returningToSlot = true;
        returnUntil = Time.time + 2f + off / Mathf.Max(0.5f, moveSpeed);
        PlanPath(slot, changeState: true, resetStuck: true);
    }

    private float nextMarchLineCheck, nextMarchRepath;
    private bool marchLineClear;
    private Vector3? marchTrail;
    private float marchFinalSince = -1f;

    private void SteerToward(Vector3 targetNodePos, float baseSpeed, float actualSpeed)
    {
        Vector3 moveDir = (targetNodePos - transform.position);
        moveDir.y = 0;
        moveDir = moveDir.sqrMagnitude > 0.001f ? moveDir.normalized : Vector3.zero;

        Vector3 separation = Vector3.zero;
        if (FogOfWarManager.RegisteredUnits != null)
        {
            foreach (var other in GatherNearbyUnits(transform.position))
            {
                if (other == null || other == this || other.IsDead) continue;
                float d = FlatDistance(transform.position, other.transform.position);
                float comfortDist = 1.3f;
                if (d < comfortDist && d > 0.001f)
                {
                    Vector3 away = (transform.position - other.transform.position);
                    away.y = 0;
                    float weight = (comfortDist - d) / comfortDist;
                    separation += away.normalized * weight;
                }
                // NAV-05: anticipation. A walking unit on a collision course within AvoidHorizon is passed early to
                // the side, instead of being met head-on and shoved: crowds crossing each other flow round.
                if (moveDir != Vector3.zero && Time.frameCount - other.lastSteerFrame <= 2 && other.velocity.sqrMagnitude > 0.04f && (march == null || other.march != march))
                {
                    Vector3 rp = other.transform.position - transform.position;
                    Vector3 rv = other.velocity - moveDir * actualSpeed;
                    rp.y = rv.y = 0f;
                    float rv2 = rv.sqrMagnitude;
                    if (rv2 < 1e-4f) continue;
                    float t = -Vector3.Dot(rp, rv) / rv2;
                    if (t <= 0f || t > AvoidHorizon) continue;
                    Vector3 miss = rp + rv * t;
                    float missDist = miss.magnitude;
                    if (missDist >= UnitSeparation) continue;
                    Vector3 dodge = missDist > 0.05f ? -miss / missDist : Vector3.Cross(Vector3.up, moveDir) * sidestepSign;
                    separation += dodge * ((1f - t / AvoidHorizon) * (1f - missDist / UnitSeparation));
                }
            }
        }

        // A push straight against the walking direction used to cancel it, leaving a near-zero vector that
        // normalized into a random full-speed twitch. Its backward part now only slows the unit, and
        // it becomes a sideways slip (right-hand rule when dead ahead), so units flow around each other.
        float brake = 1f;
        float back = Vector3.Dot(separation, moveDir);
        if (back < 0f)
        {
            separation -= moveDir * back;
            brake = 1f - Mathf.Clamp01(-back) * 0.6f;
            Vector3 side = separation.sqrMagnitude > 1e-4f ? separation.normalized : Vector3.Cross(Vector3.up, moveDir) * sidestepSign;
            separation += side * -back;
        }
        if (Time.time < sidestepUntil) separation += Vector3.Cross(Vector3.up, moveDir) * (sidestepSign * 0.8f);

        // On a bridge the grid's deck edge (water) stops a sideways step like any other blocked tile (below).
        Vector3 steer = moveDir + separation * 1.2f;
        // Turning round on the spot (a fresh order behind the unit) starts slowly while the body comes about.
        Vector3 forward = transform.forward;
        forward.y = 0f;
        float align = moveDir == Vector3.zero ? 1f : Vector3.Dot(forward.normalized, moveDir);
        Vector3 desiredVelocity = Vector3.ClampMagnitude(steer, 1f) * (actualSpeed * brake * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(align)));

        if (Time.frameCount - lastSteerFrame > 3) velocity = Vector3.zero; // a fresh walk starts from rest
        lastSteerFrame = Time.frameCount;
        velocity = Vector3.MoveTowards(velocity, desiredVelocity, AccelerationPerSpeed * Mathf.Max(1f, baseSpeed) * Time.deltaTime);

        Vector3 step = velocity * Time.deltaTime;
        Vector3 nextPos = transform.position + step;
        // Never step onto a blocked tile (water, a footprint): slide along its edge instead of stopping dead.
        if (!IsWalkableAt(nextPos) && IsWalkableAt(transform.position))
        {
            Vector3 alongX = transform.position + new Vector3(step.x, 0f, 0f);
            Vector3 alongZ = transform.position + new Vector3(0f, 0f, step.z);
            bool xOk = IsWalkableAt(alongX), zOk = IsWalkableAt(alongZ);
            if (xOk && (!zOk || step.x * moveDir.x >= step.z * moveDir.z)) { nextPos = alongX; velocity.z = 0f; }
            else if (zOk) { nextPos = alongZ; velocity.x = 0f; }
            else { nextPos = transform.position; velocity = Vector3.zero; }
        }
        nextPos.y = BridgeCrossing.TryGetBridgeSurfaceY(nextPos, out float bridgeY)
            ? bridgeY
            : MapVisualBuilder.GetTerrainHeightAtWorld(nextPos);
        chargeRun += FlatDistance(transform.position, nextPos);
        transform.position = nextPos;

        // Face where the unit actually goes, not the waypoint: pushes and arcs never twitch the body.
        Vector3 faceDir = velocity.sqrMagnitude > 0.04f ? velocity : moveDir;
        faceDir.y = 0;
        if (faceDir.sqrMagnitude > 0.001f)
        {
            Quaternion eased = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(faceDir.normalized), Time.deltaTime * 8f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, eased, MaxTurnDegPerSec * Time.deltaTime);
        }
    }

    private void StopWalking()
    {
        currentPath = null;
        velocity = Vector3.zero;
        returningToSlot = false;
        if (IsMarching) return; // NAV-03: the march, not the end of a catch-up path, ends this walk
        if (state == UnitState.Moving)
        {
            // A group order's slot becomes the spot this unit holds (and walks back to when shoved off).
            // Stopped short (crowd, stuck): still its slot, so it walks back once the crowd settles (ReturnToHoldSlot).
            if (formationMoveSpeed.HasValue && FlatDistance(transform.position, lastPathTargetPos) <= HoldGiveUp) holdSlot = lastPathTargetPos;
            state = UnitState.Idle;
            formationMoveSpeed = null;
        }
    }

    private static bool IsWalkableAt(Vector3 p)
    {
        var gm = GridManager.Instance;
        if (gm == null) return true;
        // Off the map is blocked: NodeFromWorldPoint clamps the point onto the edge tile.
        if (!CoordinateUtility.IsInBounds(CoordinateUtility.WorldToGrid(p, gm.gridSizeX, gm.gridSizeY, gm.nodeRadius * 2f), gm.gridSizeX, gm.gridSizeY)) return false;
        Node n = gm.NodeFromWorldPoint(p);
        return n != null && n.isWalkable;
    }

    private bool IsQueuedBehindUnit()
    {
        Vector3 toWaypoint = currentPath[currentPathIndex] - transform.position;
        toWaypoint.y = 0f;
        if (toWaypoint.sqrMagnitude < 0.0001f) return false;
        toWaypoint.Normalize();
        foreach (var other in GatherNearbyUnits(transform.position))
        {
            // Only a walking comrade forms a queue that will clear; a resting one yields instead.
            if (other == null || other == this || other.IsDead || other.teamId != teamId || !other.IsWalking) continue;
            Vector3 toOther = other.transform.position - transform.position;
            toOther.y = 0f;
            float d = toOther.magnitude;
            if (d > 0.001f && d < 1.6f && Vector3.Dot(toWaypoint, toOther / d) > 0.5f) return true;
        }
        return false;
    }

    private bool RemainingPathBlocked()
    {
        var gm = GridManager.Instance;
        if (gm == null) return false;
        Vector3 from = transform.position;
        for (int i = currentPathIndex; i < currentPath.Count; i++)
        {
            Vector3 to = currentPath[i];
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / 0.5f));
            for (int s = 1; s <= steps; s++)
            {
                Node n = gm.NodeFromWorldPoint(Vector3.Lerp(from, to, (float)s / steps));
                if (n != null && !n.isWalkable) return true;
            }
            from = to;
        }
        return false;
    }

    public virtual void Attack(Unit target)
    {
        if (target == null || target.IsDead || target.teamId == teamId || !CanSee(target)) return;

        OrderRevision++;

        attackTargetBuilding = null;
        attackMoveTarget = null;
        leashOrigin = null;
        march = null;
        holdSlot = null;
        formationMoveSpeed = null; // the chase runs at this unit's own speed, not the group's slowest
        attackTarget = target;
        state = UnitState.Attacking;
        chaseTarget = true;
        MoveTo(target.transform.position, changeState: false);
    }

    // Plan 4.5: combat targets only enemies visible in this unit's team fog.
    public bool CanSee(Unit other) => VisibilityService.IsEnemyVisible(teamId, other.transform.position);

    // Aggro, retaliation and re-acquisition: under Hold Ground the unit fights only what is in range.
    // An auto-acquired chase ends this far from where it started (first engage, kept across re-acquisitions).
    private void AutoEngage(Unit target)
    {
        var resumeTo = attackMoveTarget;
        var marchTo = march;
        var standAt = holdSlot;
        Vector3 origin = leashOrigin ?? transform.position;
        Attack(target);
        attackMoveTarget = resumeTo;
        march = marchTo;
        holdSlot = standAt;
        if (attackTarget != target) return;
        leashOrigin = origin;
        if (!holdGround) return;
        chaseTarget = false;
        currentPath = null;
    }

    public virtual void AttackBuilding(Building target)
    {
        if (target == null || target.IsDestroyed || target.teamId == teamId) return;
        // Only a building this team sees now or remembers as last seen; never one it has not discovered.
        if (!VisibilityService.IsBuildingVisible(teamId, target)
            && (FogOfWarManager.Instance == null || !FogOfWarManager.Instance.LastSeenBuildings(teamId).ContainsKey(target.buildingId))) return;

        OrderRevision++;
        attackTarget = null;
        attackMoveTarget = null;
        leashOrigin = null;
        march = null;
        holdSlot = null;
        formationMoveSpeed = null;
        attackTargetBuilding = target;
        attackTargetBuildingPos = target.transform.position;
        state = UnitState.Attacking;

        // Move to closest point near the building edge
        // Footprint, not collider: a TC's collider is smaller than its blocked tiles, so its edge is unreachable.
        Vector3 closest = Building.FootprintBounds(target.buildingType, target.transform.position).ClosestPoint(transform.position);
        float standOffset = Mathf.Max(0.6f, attackRange * 0.75f);
        Vector3 approachPos = Vector3.MoveTowards(closest, transform.position, standOffset);
        approachPos.y = transform.position.y;
        MoveTo(approachPos, changeState: false);
        Debug.Log($"[Unit] {unitType} ({teamId}) ordered to attack building {target.buildingType} ({target.teamId}) at {target.transform.position}");
    }

    protected virtual void UpdateAttacking()
    {
        // ── Building attack branch ──────────────────────────────
        // Damage only while the building is seen. Out of sight the unit closes in on where it was last seen to
        // re-acquire it; its destruction is learned only by seeing that spot (a destroyed object still counts here).
        if (!ReferenceEquals(attackTargetBuilding, null))
        {
            bool seen = FogOfWarManager.Instance != null
                && FogOfWarManager.Instance.IsFootprintVisible(teamId, attackTargetBuilding.buildingType, attackTargetBuildingPos);
            if (attackTargetBuilding == null || attackTargetBuilding.IsDestroyed)
            {
                attackTargetBuilding = null;
                state = seen || currentPath == null ? UnitState.Idle : UnitState.Moving;
                if (seen) currentPath = null;
                return;
            }

            float effectiveRange = seen ? Mathf.Max(MinBuildingReach, WeatherAttackRange) : MinBuildingReach;
            Vector3 closest = Building.FootprintBounds(attackTargetBuilding.buildingType, attackTargetBuilding.transform.position).ClosestPoint(transform.position);

            // Measure horizontal distance to building surface
            float distToEdge = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(closest.x, closest.z));

            if (distToEdge > effectiveRange + 0.35f)
            {
                Vector3 goal = Vector3.MoveTowards(closest, transform.position, Mathf.Max(0.5f, effectiveRange * 0.65f));
                goal.y = transform.position.y;

                bool needsRepath = currentPath == null || currentPathIndex >= currentPath.Count ||
                    Vector3.Distance(currentPath[currentPath.Count - 1], goal) > 1.2f;
                if (needsRepath && Time.time >= nextChaseRepathTime)
                {
                    nextChaseRepathTime = Time.time + ChaseRepathInterval;
                    MoveTo(goal, changeState: false);
                }
                UpdateMovement();
            }
            else if (!seen)
            {
                state = UnitState.Idle;
                attackTargetBuilding = null;
                currentPath = null;
            }
            else
            {
                currentPath = null;
                Vector3 dir = attackTargetBuilding.transform.position - transform.position;
                dir.y = 0;
                if (dir != Vector3.zero)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

                if (StrikeLands()) PerformAttackOnBuilding();
            }
            return;
        }

        // ── Unit attack branch ──────────────────────────────────
        if (attackTarget == null || attackTarget.IsDead || !CanSee(attackTarget))
        {
            // P2-2: Target Re-acquisition — find nearest enemy instead of going Idle immediately
            Unit nextTarget = FindNearestEnemy(AggroRadius * 1.5f);
            if (nextTarget != null)
            {
                AutoEngage(nextTarget);
                return;
            }
            ResumeAttackMoveOrIdle();
            return;
        }

        float uEffectiveRange = Mathf.Max(MinUnitReach, WeatherAttackRange);
        float uDist = Vector3.Distance(transform.position, attackTarget.transform.position);
        if (uDist > uEffectiveRange && !chaseTarget)
        {
            ResumeAttackMoveOrIdle();
            return;
        }
        if (uDist > uEffectiveRange)
        {
            if (leashOrigin.HasValue && FlatDistance(transform.position, leashOrigin.Value) > GameData.Constants.combat.leashRadius)
            {
                Vector3 home = leashOrigin.Value;
                bool resumesAttackMove = attackMoveTarget.HasValue;
                ResumeAttackMoveOrIdle();
                if (!resumesAttackMove) MoveTo(home);
                return;
            }
            bool needsRepath = currentPath == null || currentPathIndex >= currentPath.Count ||
                (currentPath.Count > 0 && Vector3.Distance(currentPath[currentPath.Count - 1], attackTarget.transform.position) > 2.0f);
            if (needsRepath && Time.time >= nextChaseRepathTime)
            {
                nextChaseRepathTime = Time.time + ChaseRepathInterval;
                MoveTo(attackTarget.transform.position, changeState: false);
            }
            UpdateMovement();
        }
        else
        {
            currentPath = null;
            Vector3 dir = attackTarget.transform.position - transform.position;
            dir.y = 0;
            // A rider sits mid-horse: facing the target square puts the horse's head between blade and enemy. The horse turns
            // its sword side to the target instead, so the blow lands beside the shoulder where the swing actually passes.
            if (mountAnimator != null && !IsRanged) dir = Quaternion.Euler(0f, -RiderStrikeAngle, 0f) * dir;
            if (dir != Vector3.zero)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

            if (StrikeLands()) PerformAttackOnTarget();
        }
    }

    protected virtual void PerformAttackOnTarget()
    {
        if (attackTarget == null) return;
        CombatSystem.ExecuteAttack(this, attackTarget);
        if (attackTarget != null) FireProjectile(attackTarget.transform.position);
    }

    protected virtual void PerformAttackOnBuilding()
    {
        if (attackTargetBuilding == null || attackTargetBuilding.IsDestroyed) return;
        CombatSystem.ExecuteAttackOnBuilding(this, attackTargetBuilding);
        FireProjectile(attackTargetBuilding.transform.position);
    }

    // ponytail: melee reach in units.json is <= 1; anything beyond it fires a projectile.
    public bool IsRanged => attackRange > 2f;

    private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(b.x - a.x, b.z - a.z).magnitude;

    private float WeatherAttackRange =>
        attackRange * (WeatherManager.Instance != null ? WeatherManager.Instance.GetRangeMultiplier(this) : 1f);

    // Ranged shot, visual only: host damage already landed at the strike's Impact point.
    private void FireProjectile(Vector3 targetPos)
    {
        if (!IsRanged) return;
        bool siege = unitType == UnitType.Siege;
        string fx = siege ? "Siege" : unitType == UnitType.Archer ? "Arrow" : "Bolt";
        // The stone leaves the catapult's bucket (mid-swing at the Impact point), the arrow the bow hand, the bolt the staff hand.
        Transform from = unitAnimator == null ? null
            : siege ? unitAnimator.transform.Find("Body/ArmPivot/Cup")
            : unitAnimator.isHuman ? unitAnimator.GetBoneTransform(unitType == UnitType.Archer ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand) : null;
        VfxPool.Fly(fx, from != null ? from.position : transform.position + Vector3.up * 1.2f, targetPos + Vector3.up * 0.8f, siege ? 14f : 24f, siege ? 2.5f : 0.4f, fx + "_Impact");
    }

    /// <summary>Team of the last hit (unit or Town Center arrow); decides who loots a killed worker's load.</summary>
    [System.NonSerialized] public string lastAttackerTeam;

    public virtual void TakeDamage(int damage, Unit source = null)
    {
        if (IsDead || GameVictoryManager.Instance?.IsGameEnded == true) return;

        if (source != null) lastAttackerTeam = source.teamId;
        currentHealth -= damage;
        if (currentHealth <= 0)
        {
            currentHealth = 0;
            MatchStats.UnitDied(teamId, lastAttackerTeam, unitType);
            Die();
            return;
        }

        PlayHit(source != null ? source.transform.position : (Vector3?)null);
        if (CanRetaliate && source != null && CombatSystem.IsAuthority)
            AutoEngage(source);
    }

    protected virtual bool CanRetaliate => state == UnitState.Idle;

    // Die() unregisters a killed unit; a unit destroyed any other way (scene reload, client despawn) must not stay in the static set.
    private void OnDestroy()
    {
        FogOfWarManager.UnregisterUnit(this);
        CancelPathRequest();
    }

    protected virtual void Die()
    {
        state = UnitState.Idle;
        CancelPathRequest();
        FogOfWarManager.UnregisterUnit(this);
        PlayerEconomy.Instance?.ReleasePopulation(populationCost, teamId);

        foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
        AudioService.PlayDeath(unitType.ToString(), transform.position);
        if (unitAnimator == null) FindAnimators();
        if (mountAnimator != null) mountAnimator.CrossFadeInFixedTime("Die", 0.2f);
        if (unitAnimator != null)
        {
            // AnyState -> Attack on IsAttacking would otherwise override Die.
            unitAnimator.SetBool("IsAttacking", false);
            unitAnimator.CrossFadeInFixedTime("Die", 0.12f);
            StartCoroutine(Corpse());
        }
        else { VfxPool.Play("Death_Dust", transform.position); Destroy(gameObject, 0.2f); }
    }

    // The body falls (dust and thud when it reaches the ground: Death_A ~0.5 s, the archer's forward dive ~1.5 s, a horse
    // ~0.9 s) and lies still for a moment, then sinks out of sight; it never blinks out mid-fall.
    private System.Collections.IEnumerator Corpse()
    {
        float landed = unitType == UnitType.Archer ? 1.5f : unitType == UnitType.Cavalry ? 0.9f : unitType == UnitType.Siege ? 0.6f : 0.5f;
        yield return new WaitForSeconds(landed);
        VfxPool.Play("Death_Dust", transform.position);
        yield return new WaitForSeconds(2.6f - landed);
        Transform visual = transform.Find("VisualRoot");
        float sink = unitType == UnitType.Cavalry || unitType == UnitType.Siege ? 1.4f : 0.9f;
        for (float t = 0f; t < 1f && visual != null; t += Time.deltaTime / 1.2f)
        {
            visual.localPosition = Vector3.down * (sink * t * t);
            yield return null;
        }
        Destroy(gameObject);
    }

    /// <summary>
    /// P2-2 helper: finds the nearest living enemy unit within the given search radius.
    /// Used for Target Re-acquisition when an attack target dies.
    /// </summary>
    protected Unit FindNearestEnemy(float searchRadius)
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, searchRadius, SharedOverlapBuffer);
        Unit closest = null;
        float closestDist = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider c = SharedOverlapBuffer[i];
            if (c == null) continue;
            Unit u = c.GetComponentInParent<Unit>();
            if (u == null || u == this || u.IsDead || u.teamId == teamId || !CanSee(u)) continue;
            float d = Vector3.Distance(transform.position, u.transform.position);
            if (d < closestDist) { closestDist = d; closest = u; }
        }
        return closest;
    }
}
