using System;
using System.Collections.Generic;
using UnityEngine;
using RTS.Core;
using RTS.Grid;

namespace RTS.Units
{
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

        [Header("Combat & Value System")]
        public CounterType counterType = CounterType.None;
        [Range(0, 10)] public int unitValue = 5; // Section 27: integer [0-10]

        [Header("Runtime State")]
        public UnitState state = UnitState.Idle;
        public Unit attackTarget;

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

        public virtual void MoveTo(Vector3 targetPos)
        {
            List<Vector3> path = Pathfinding.Instance.FindPath(transform.position, targetPos);
            if (path != null && path.Count > 0)
            {
                currentPath = path;
                currentPathIndex = 0;
                state = UnitState.Moving;
            }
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
                // Move towards target
                MoveTo(attackTarget.transform.position);
                state = UnitState.Attacking; // keep attacking intent
            }
            else
            {
                // In attack range, perform attack tick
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
            Combat.CombatSystem.ExecuteAttack(this, attackTarget);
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
}
