using System;
using System.Collections.Generic;
using UnityEngine;

public class Unit : MonoBehaviour
{
    [Header("Unit Identity")]
    public string unitId;
    public string teamId = "Player1";
    public UnitType unitType = UnitType.Worker;

    [Header("Stats (Section 8.1 Data Contract)")]
    public int maxHealth = 100;
    public int currentHealth = 100;
    public int attackDamage = 10;
    public int armor = 2;
    public float attackRange = 1.5f;
    public float attackSpeed = 1.2f;
    public float moveSpeed = 3.5f;
    public int visionRange = 5;

    [Header("Combat & Value System")]
    public CounterType counterType = CounterType.None;
    [Range(0, 10)] public int unitValue = 5; // Section 27: integer [0-10]
    public float arithmeticValue => (float)unitValue;

    [Header("Runtime State")]
    public UnitState state = UnitState.Idle;
    public UnitState unitState => state;
    public Unit attackTarget;

    public void Stop()
    {
        state = UnitState.Idle;
        currentPath = null;
        attackTarget = null;
    }

    protected List<Vector3> currentPath;
    protected int currentPathIndex;
    protected float nextAttackTime;

    public bool IsDead => currentHealth <= 0;
    public event Action<Unit> OnUnitDied;

    protected virtual void Start()
    {
        if (string.IsNullOrEmpty(unitId))
            unitId = System.Guid.NewGuid().ToString();
        currentHealth = maxHealth;
    }

    protected virtual void Update()
    {
        if (IsDead) return;

        ApplyCollisionAvoidance();

        switch (state)
        {
            case UnitState.Moving:
                UpdateMovement();
                break;
            case UnitState.Attacking:
                UpdateAttacking();
                break;
        }
    }

    protected void ApplyCollisionAvoidance()
    {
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
                if (pushDist < 0.75f)
                {
                    Vector3 norm = (pushDist > 0.001f) ? pushOut.normalized : (transform.position - c.transform.position).normalized;
                    if (norm == Vector3.zero) norm = Vector3.forward;
                    transform.position = closestOnBuilding + norm * 0.80f;
                }
            }
        }

        // 2. Unit-to-Unit Separation Steering (Pushes units apart so they never overlap or ghost through each other)
        Collider[] nearbyUnits = Physics.OverlapSphere(transform.position, 0.85f);
        foreach (var c in nearbyUnits)
        {
            if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;

            Unit otherUnit = c.GetComponentInParent<Unit>();
            if (otherUnit != null && !otherUnit.IsDead)
            {
                float d = Vector3.Distance(transform.position, otherUnit.transform.position);
                float minDist = 0.85f;
                if (d < minDist)
                {
                    Vector3 pushDir = (transform.position - otherUnit.transform.position);
                    pushDir.y = 0;
                    if (pushDir == Vector3.zero) pushDir = new Vector3(UnityEngine.Random.Range(-0.1f, 0.1f), 0, UnityEngine.Random.Range(-0.1f, 0.1f));
                    
                    float pushFactor = (minDist - d) * 0.5f;
                    transform.position += pushDir.normalized * pushFactor;
                }
            }
        }
    }

    public virtual void MoveTo(Vector3 targetPos)
    {
        if (Pathfinding.Instance != null)
        {
            List<Vector3> path = Pathfinding.Instance.FindPath(transform.position, targetPos);
            if (path != null && path.Count > 0)
            {
                currentPath = path;
                currentPathIndex = 0;
                state = UnitState.Moving;
                return;
            }
        }

        // Direct line pathfinding fallback
        currentPath = new List<Vector3> { targetPos };
        currentPathIndex = 0;
        state = UnitState.Moving;
    }

    protected virtual void UpdateMovement()
    {
        if (currentPath == null || currentPathIndex >= currentPath.Count)
        {
            state = UnitState.Idle;
            return;
        }

        Vector3 targetNodePos = currentPath[currentPathIndex];
        targetNodePos.y = transform.position.y;
        transform.position = Vector3.MoveTowards(transform.position, targetNodePos, moveSpeed * Time.deltaTime);

        Vector3 dir = (targetNodePos - transform.position).normalized;
        if (dir != Vector3.zero)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);

        if (Vector3.Distance(transform.position, targetNodePos) < 0.1f)
        {
            currentPathIndex++;
        }
    }

    public virtual void Attack(Unit target)
    {
        if (target == null || target.IsDead || target.teamId == teamId) return;

        attackTarget = target;
        state = UnitState.Attacking;
    }

    protected virtual void UpdateAttacking()
    {
        if (attackTarget == null || attackTarget.IsDead)
        {
            state = UnitState.Idle;
            attackTarget = null;
            return;
        }

        float dist = Vector3.Distance(transform.position, attackTarget.transform.position);
        if (dist > attackRange)
        {
            MoveTo(attackTarget.transform.position);
            state = UnitState.Attacking;
        }
        else
        {
            if (Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + attackSpeed;
                PerformAttackOnTarget();
            }
        }
    }

    protected virtual void PerformAttackOnTarget()
    {
        if (attackTarget == null) return;
        CombatSystem.ExecuteAttack(this, attackTarget);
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
        OnUnitDied?.Invoke(this);
        PlayerEconomy.Instance?.ReleasePopulation(1);
        Destroy(gameObject, 0.2f);
    }
}
