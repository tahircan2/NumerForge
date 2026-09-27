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
    public void ModifyValue(int delta)
    {
        unitValue = Mathf.Clamp(unitValue + delta, 0, 10);
    }

    public void SetValue(int newValue)
    {
        unitValue = Mathf.Clamp(newValue, 0, 10);
    }

    [Header("Runtime State")]
    public UnitState state = UnitState.Idle;
    public UnitState unitState => state;
    public Unit attackTarget;
    public Building attackTargetBuilding;
    [System.NonSerialized] public float? formationMoveSpeed; // Synchronized group speed during formation movement

    public void Stop()
    {
        state = UnitState.Idle;
        currentPath = null;
        formationMoveSpeed = null;
        attackTarget = null;
        attackTargetBuilding = null;
    }

    protected List<Vector3> currentPath;
    protected int currentPathIndex;
    protected float nextAttackTime;
    protected Animator unitAnimator;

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

        unitAnimator = GetComponentInChildren<Animator>();

        // Register in FogOfWar Entity Registry (avoids FindObjectsByType per-frame)
        FogOfWarManager.RegisterUnit(this);

        // Researched team technologies on top of the base stats
        PlayerEconomy.Instance.ApplyResearchedTechnologies(this);
    }

    private void ApplyBaseStats()
    {
        var d = GameData.GetUnit(unitType);
        maxHealth = d.hp;
        currentHealth = d.hp;
        attackDamage = d.baseDamage;
        armor = d.armor;
        attackRange = d.attackRange;
        attackCooldown = d.attackCooldown;
        moveSpeed = d.speed;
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
            case "moveSpeed":    moveSpeed = moveSpeed * e.multiply + e.add; break;
        }
    }

    /// <summary>
    /// The one way to put a new unit into the world (training, cheats, network replicas).
    /// Stats are applied from units.json in Start.
    /// </summary>
    public static Unit Create(UnitType type, string teamId, Vector3 position)
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        obj.name = $"{teamId}_{type}";
        position.y = MapVisualBuilder.GetTerrainHeightAtWorld(position);
        obj.transform.position = position;
        obj.GetComponent<Renderer>().material.color = (teamId == "Player1") ? new Color(0.15f, 0.5f, 0.95f) : new Color(0.9f, 0.2f, 0.2f);

        // Inactive while adding the component so Awake runs after unitType is set.
        obj.SetActive(false);
        Unit unit = (type == UnitType.Worker) ? obj.AddComponent<WorkerUnit>() : obj.AddComponent<Unit>();
        unit.unitType = type;
        unit.teamId = teamId;
        obj.SetActive(true);

        if (WorldDecorator.Instance != null) WorldDecorator.Instance.DecorateUnit(unit);
        return unit;
    }

    protected virtual void Update()
    {
        if (IsDead) return;

        UpdateAnimationState();

        // Freeze actions while in lobby before match starts
        if (RTSNetworkManager.Instance != null && RTSNetworkManager.Instance.lobbyState != NetworkLobbyState.InGame)
        {
            return;
        }

        ApplyCollisionAvoidance();

        // P2-1: AutoRetaliate — if Idle and an enemy enters aggro radius, automatically attack
        if (state == UnitState.Idle)
        {
            CheckAggroRadius();
        }

        switch (state)
        {
            case UnitState.Moving:
                UpdateMovement();
                break;
            case UnitState.Attacking:
                UpdateAttacking();
                break;
        }

        UpdateGroundAndBridgeHeight();
    }

    /// <summary>
    /// Dynamic 3D Ground & Bridge Height Tracking.
    /// Smoothly snaps unit vertical position to terrain surface and arched bridge decks, and
    /// pulls the unit back onto the deck if separation/collision pushes have shoved it sideways
    /// off a bridge. Runs every frame regardless of state, so it catches drift from any source.
    /// </summary>
    protected virtual void UpdateGroundAndBridgeHeight()
    {
        Vector3 clampedXZ = BridgeCrossing.ClampToNearestBridge(transform.position);
        bool onBridge = BridgeCrossing.TryGetBridgeSurfaceY(clampedXZ, out float bridgeY);
        float targetY = onBridge ? bridgeY : MapVisualBuilder.GetTerrainHeightAtWorld(clampedXZ);

        // The bridge deck is a fully known, smooth curve (no terrain noise to hide), so track it
        // exactly instead of damping toward it — the damped lerp let a fast-moving unit visibly lag
        // behind the arch's steeper sections and clip partway through the deck. Off-bridge terrain
        // still lerps, since that damping is what hides small ground-noise jitter there.
        float newY = onBridge ? targetY : Mathf.Lerp(transform.position.y, targetY, Time.deltaTime * 18f);
        transform.position = new Vector3(clampedXZ.x, newY, clampedXZ.z);
    }

    protected virtual void UpdateAnimationState()
    {
        if (unitAnimator == null)
        {
            unitAnimator = GetComponentInChildren<Animator>();
        }
        if (unitAnimator != null)
        {
            bool isMoving = (currentPath != null && currentPathIndex < currentPath.Count);
            unitAnimator.SetFloat("Speed", isMoving ? 1f : 0f);
            unitAnimator.SetBool("IsAttacking", state == UnitState.Attacking && !isMoving);
        }
    }

    private const float AggroRadius = 4.0f;
    private float nextAggroCheckTime = 0f;

    protected virtual void CheckAggroRadius()
    {
        // Throttle check to every 0.4s to avoid per-frame OverlapSphere costs
        if (Time.time < nextAggroCheckTime) return;
        nextAggroCheckTime = Time.time + 0.4f;

        Collider[] nearby = Physics.OverlapSphere(transform.position, AggroRadius);
        Unit closestEnemy = null;
        float closestDist = float.MaxValue;
        foreach (var c in nearby)
        {
            if (c == null) continue;
            Unit u = c.GetComponentInParent<Unit>();
            if (u == null || u == this || u.IsDead || u.teamId == teamId) continue;
            float d = Vector3.Distance(transform.position, u.transform.position);
            if (d < closestDist) { closestDist = d; closestEnemy = u; }
        }
        if (closestEnemy != null)
        {
            Attack(closestEnemy);
        }
    }

    protected void ApplyCollisionAvoidance()
    {
        // On Client, do not apply local avoidance to remote replicated units (Host is authoritative for their positions)
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority && teamId != RTSNetworkManager.Instance.localPlayerId)
        {
            return;
        }

        // 1. Building / Resource Node / Obstacle Push (Displaces unit outside solid object colliders)
        Collider[] nearbyColliders = Physics.OverlapSphere(transform.position, 0.9f);
        foreach (var c in nearbyColliders)
        {
            if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;
            string cName = c.name;
            if (cName.Contains("Ground") || cName.Contains("Fog") || cName.Contains("Selection") || cName.Contains("CarryBasket")) continue;

            bool isObstacle = (c.GetComponentInParent<Building>() != null) ||
                             (c.GetComponentInParent<ResourceNode>() != null) ||
                             (c.GetComponentInParent<ArithmeticObelisk>() != null) ||
                             cName.Contains("TownCenter") || cName.Contains("Obelisk") ||
                             cName.Contains("Barracks") || cName.Contains("Node") ||
                             cName.Contains("Deposit") || cName.Contains("Forest");

            if (isObstacle)
            {
                Vector3 closestOnBuilding = c.ClosestPoint(transform.position);
                Vector3 pushOut = transform.position - closestOnBuilding;
                pushOut.y = 0;

                float pushDist = pushOut.magnitude;
                float minSafeDist = 0.85f;
                if (pushDist < minSafeDist)
                {
                    Vector3 pushNorm = (pushDist > 0.001f) ? pushOut.normalized : (transform.position - c.transform.position).normalized;
                    if (pushNorm == Vector3.zero) pushNorm = Vector3.forward;

                    float overlap = minSafeDist - pushDist;
                    transform.position += pushNorm * overlap;
                }
            }
        }

        // 2. Unit-to-Unit Separation Steering (Pushes units apart so they never overlap or ghost through each other)
        var regUnits = FogOfWarManager.RegisteredUnits;
        if (regUnits != null && regUnits.Count > 0)
        {
            foreach (var otherUnit in regUnits)
            {
                if (otherUnit == null || otherUnit == this || otherUnit.IsDead) continue;

                float d = Vector3.Distance(transform.position, otherUnit.transform.position);
                float minSafeDist = 1.15f; // 1.0m capsule diameter + 0.15m comfort radius
                if (d < minSafeDist)
                {
                    Vector3 pushDir = (transform.position - otherUnit.transform.position);
                    pushDir.y = 0;
                    if (pushDir.sqrMagnitude < 0.001f)
                    {
                        pushDir = new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), 0, UnityEngine.Random.Range(-0.5f, 0.5f));
                    }

                    float pushFactor = (minSafeDist - d) * 0.6f;
                    transform.position += pushDir.normalized * pushFactor;
                }
            }
        }
        else
        {
            Collider[] nearbyUnits = Physics.OverlapSphere(transform.position, 1.15f);
            foreach (var c in nearbyUnits)
            {
                if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;

                Unit otherUnit = c.GetComponentInParent<Unit>();
                if (otherUnit != null && !otherUnit.IsDead)
                {
                    float d = Vector3.Distance(transform.position, otherUnit.transform.position);
                    float minSafeDist = 1.15f;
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
    }

    public virtual void MoveTo(Vector3 targetPos, bool changeState = true)
    {
        if (IsDead) return;

        // If already within arrival distance of target, consider arrived
        if (Vector3.Distance(transform.position, targetPos) <= 0.35f)
        {
            currentPath = null;
            currentPathIndex = 0;
            if (changeState && state == UnitState.Moving) state = UnitState.Idle;
            return;
        }

        if (Pathfinding.Instance != null)
        {
            List<Vector3> path = Pathfinding.Instance.FindPath(transform.position, targetPos);
            if (path != null && path.Count > 0)
            {
                // Only override final waypoint with exact sub-tile targetPos if target is walkable
                // If target was unwalkable (e.g. clicking inside building/resource/water), keep the walkable perimeter node found by A*!
                Node targetNode = GridManager.Instance != null ? GridManager.Instance.NodeFromWorldPoint(targetPos) : null;
                if (targetNode != null && targetNode.isWalkable)
                {
                    path[path.Count - 1] = targetPos;
                }
                currentPath = new List<Vector3>(path);
                currentPathIndex = 0;
                if (changeState) state = UnitState.Moving;
                return;
            }
        }

        // P0-2 Fix: A* failed — DO NOT use direct line. The target may be blocked by a building.
        // Unit stays put. changeState is intentionally NOT applied.
        Debug.LogWarning($"[Unit] {unitType} ({teamId}): A* path to {targetPos:F1} returned null — unit stays put.");
    }

    protected virtual void UpdateMovement()
    {
        // On Client, remote replicated units are moved by ClientNetworkSync interpolation
        if (RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority && teamId != RTSNetworkManager.Instance.localPlayerId)
        {
            return;
        }

        if (currentPath == null || currentPathIndex >= currentPath.Count)
        {
            if (state == UnitState.Moving)
            {
                state = UnitState.Idle;
                formationMoveSpeed = null;
            }
            return;
        }

        Vector3 targetNodePos = currentPath[currentPathIndex];
        targetNodePos.y = transform.position.y;

        float distToWaypoint = Vector3.Distance(transform.position, targetNodePos);
        bool isFinalWaypoint = (currentPathIndex == currentPath.Count - 1);
        float threshold = isFinalWaypoint ? 0.35f : 0.6f;

        // If approaching final waypoint, stop cleanly if target spot is already occupied by a comrade
        if (isFinalWaypoint && distToWaypoint <= 1.2f)
        {
            bool occupied = false;
            var reg = FogOfWarManager.RegisteredUnits;
            if (reg != null)
            {
                foreach (var other in reg)
                {
                    if (other == null || other == this || other.IsDead) continue;
                    if (Vector3.Distance(other.transform.position, targetNodePos) < 0.85f)
                    {
                        occupied = true;
                        break;
                    }
                }
            }
            if (occupied)
            {
                state = UnitState.Idle;
                currentPath = null;
                formationMoveSpeed = null;
                return;
            }
        }

        if (distToWaypoint <= threshold)
        {
            currentPathIndex++;
            if (currentPathIndex >= currentPath.Count)
            {
                if (state == UnitState.Moving)
                {
                    state = UnitState.Idle;
                    formationMoveSpeed = null;
                }
                return;
            }
            targetNodePos = currentPath[currentPathIndex];
            targetNodePos.y = transform.position.y;
        }

        float baseSpeed = formationMoveSpeed.HasValue ? formationMoveSpeed.Value : moveSpeed;
        float actualSpeed = baseSpeed * (WeatherManager.Instance != null ? WeatherManager.Instance.GetSpeedMultiplier(transform.position) : 1.0f);

        // Dynamic Separation Steering: Blend avoidance vector into movement direction so units don't walk into each other
        Vector3 moveDir = (targetNodePos - transform.position);
        moveDir.y = 0;
        if (moveDir.sqrMagnitude > 0.001f) moveDir.Normalize();

        Vector3 separation = Vector3.zero;
        var rUnits = FogOfWarManager.RegisteredUnits;
        if (rUnits != null)
        {
            foreach (var other in rUnits)
            {
                if (other == null || other == this || other.IsDead) continue;
                float d = Vector3.Distance(transform.position, other.transform.position);
                float comfortDist = 1.3f;
                if (d < comfortDist && d > 0.001f)
                {
                    Vector3 away = (transform.position - other.transform.position);
                    away.y = 0;
                    float weight = (comfortDist - d) / comfortDist;
                    separation += away.normalized * weight;
                }
            }
        }

        // On a narrow bridge deck, a sideways separation push would shove units toward the rails
        // (and, once clamped, into each other's way) instead of letting them pass. Restrict the
        // push to the bridge's own lengthwise axis there, so units too wide to fit side by side
        // naturally fall in line and cross single-file instead of squeezing onto the railings.
        if (BridgeCrossing.TryGetBridgeSpanAxis(transform.position, out Vector3 bridgeAxis))
        {
            separation = Vector3.Project(separation, bridgeAxis);
        }

        Vector3 desiredVelocity = (moveDir + separation * 1.2f).normalized * actualSpeed;
        Vector3 nextPos = transform.position + desiredVelocity * Time.deltaTime;
        nextPos.y = BridgeCrossing.TryGetBridgeSurfaceY(nextPos, out float bridgeY)
            ? bridgeY
            : MapVisualBuilder.GetTerrainHeightAtWorld(nextPos);
        transform.position = nextPos;

        Vector3 faceDir = (targetNodePos - transform.position);
        faceDir.y = 0;
        if (faceDir.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(faceDir.normalized), Time.deltaTime * 10f);
    }

    public virtual void Attack(Unit target)
    {
        if (target == null || target.IsDead || target.teamId == teamId) return;

        attackTargetBuilding = null;
        attackTarget = target;
        state = UnitState.Attacking;
        MoveTo(target.transform.position, changeState: false);
    }

    public virtual void AttackBuilding(Building target)
    {
        if (target == null || target.IsDestroyed || target.teamId == teamId) return;

        attackTarget = null;
        attackTargetBuilding = target;
        state = UnitState.Attacking;

        // Move to closest point near the building edge
        Collider bc = target.GetComponentInChildren<Collider>();
        Vector3 closest = (bc != null) ? bc.ClosestPoint(transform.position) : target.transform.position;
        float standOffset = Mathf.Max(0.6f, attackRange * 0.75f);
        Vector3 approachPos = Vector3.MoveTowards(closest, transform.position, standOffset);
        approachPos.y = transform.position.y;
        MoveTo(approachPos, changeState: false);
        Debug.Log($"[Unit] {unitType} ({teamId}) ordered to attack building {target.buildingType} ({target.teamId}) at {target.transform.position}");
    }

    protected virtual void UpdateAttacking()
    {
        // ── Building attack branch ──────────────────────────────
        if (attackTargetBuilding != null)
        {
            if (attackTargetBuilding.IsDestroyed)
            {
                state = UnitState.Idle;
                attackTargetBuilding = null;
                currentPath = null;
                return;
            }

            float effectiveRange = Mathf.Max(1.5f, attackRange + (WeatherManager.Instance != null ? WeatherManager.Instance.GetRangeModifier(transform.position) : 0f));
            Collider bc = attackTargetBuilding.GetComponentInChildren<Collider>();
            Vector3 closest = (bc != null) ? bc.ClosestPoint(transform.position) : attackTargetBuilding.transform.position;

            // Measure horizontal distance to building surface
            float distToEdge = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(closest.x, closest.z));

            if (distToEdge > effectiveRange + 0.35f)
            {
                Vector3 goal = Vector3.MoveTowards(closest, transform.position, Mathf.Max(0.5f, effectiveRange * 0.65f));
                goal.y = transform.position.y;

                if (currentPath == null || currentPathIndex >= currentPath.Count ||
                    Vector3.Distance(currentPath[currentPath.Count - 1], goal) > 1.2f)
                {
                    MoveTo(goal, changeState: false);
                }
                UpdateMovement();
            }
            else
            {
                currentPath = null;
                Vector3 dir = attackTargetBuilding.transform.position - transform.position;
                dir.y = 0;
                if (dir != Vector3.zero)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

                if (Time.time >= nextAttackTime)
                {
                    nextAttackTime = Time.time + attackCooldown;
                    PerformAttackOnBuilding();
                }
            }
            return;
        }

        // ── Unit attack branch ──────────────────────────────────
        if (attackTarget == null || attackTarget.IsDead)
        {
            // P2-2: Target Re-acquisition — find nearest enemy instead of going Idle immediately
            Unit nextTarget = FindNearestEnemy(AggroRadius * 1.5f);
            if (nextTarget != null)
            {
                Attack(nextTarget);
                return;
            }
            state = UnitState.Idle;
            attackTarget = null;
            currentPath = null;
            return;
        }

        float uEffectiveRange = Mathf.Max(1.0f, attackRange + (WeatherManager.Instance != null ? WeatherManager.Instance.GetRangeModifier(transform.position) : 0f));
        float uDist = Vector3.Distance(transform.position, attackTarget.transform.position);
        if (uDist > uEffectiveRange)
        {
            if (currentPath == null || currentPathIndex >= currentPath.Count ||
                (currentPath.Count > 0 && Vector3.Distance(currentPath[currentPath.Count - 1], attackTarget.transform.position) > 2.0f))
            {
                MoveTo(attackTarget.transform.position, changeState: false);
            }
            UpdateMovement();
        }
        else
        {
            currentPath = null;
            Vector3 dir = attackTarget.transform.position - transform.position;
            dir.y = 0;
            if (dir != Vector3.zero)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

            if (Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + attackCooldown;
                PerformAttackOnTarget();
            }
        }
    }

    protected virtual void PerformAttackOnTarget()
    {
        if (attackTarget == null) return;
        CombatSystem.ExecuteAttack(this, attackTarget);

        if (gameObject.activeInHierarchy && attackTarget != null)
        {
            StartCoroutine(AnimateAttackLunge(attackTarget.transform.position));
        }
    }

    protected virtual void PerformAttackOnBuilding()
    {
        if (attackTargetBuilding == null || attackTargetBuilding.IsDestroyed) return;
        CombatSystem.ExecuteAttackOnBuilding(this, attackTargetBuilding);

        // Visual attack strike lunge
        if (gameObject.activeInHierarchy)
        {
            StartCoroutine(AnimateAttackLunge(attackTargetBuilding.transform.position));
        }
    }

    private System.Collections.IEnumerator AnimateAttackLunge(Vector3 targetPos)
    {
        Vector3 origPos = transform.position;
        Vector3 lungeDir = (targetPos - origPos).normalized;
        lungeDir.y = 0;
        transform.position += lungeDir * 0.35f;
        yield return new WaitForSeconds(0.1f);
        if (this != null && !IsDead)
        {
            transform.position -= lungeDir * 0.35f;
        }
    }

    public virtual void TakeDamage(int damage)
    {
        currentHealth -= damage;
        if (currentHealth <= 0)
        {
            currentHealth = 0;
            Die();
        }
    }

    protected virtual void Die()
    {
        state = UnitState.Idle;
        FogOfWarManager.UnregisterUnit(this);
        PlayerEconomy.Instance?.ReleasePopulation(populationCost, teamId);
        Destroy(gameObject, 0.2f);
    }

    /// <summary>
    /// P2-2 helper: finds the nearest living enemy unit within the given search radius.
    /// Used for Target Re-acquisition when an attack target dies.
    /// </summary>
    protected Unit FindNearestEnemy(float searchRadius)
    {
        Collider[] nearby = Physics.OverlapSphere(transform.position, searchRadius);
        Unit closest = null;
        float closestDist = float.MaxValue;
        foreach (var c in nearby)
        {
            if (c == null) continue;
            Unit u = c.GetComponentInParent<Unit>();
            if (u == null || u == this || u.IsDead || u.teamId == teamId) continue;
            float d = Vector3.Distance(transform.position, u.transform.position);
            if (d < closestDist) { closestDist = d; closest = u; }
        }
        return closest;
    }
}
