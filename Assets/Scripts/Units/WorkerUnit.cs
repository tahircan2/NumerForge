using UnityEngine;
using RTS.Core;
using RTS.Resources;
using RTS.Buildings;

namespace RTS.Units
{
    public class WorkerUnit : Unit
    {
        [Header("Worker Capacity")]
        public int carryCapacity = 10;
        public float gatherRateSeconds = 1.0f;
        public int gatherAmountPerTick = 2;

        [Header("Carrying State")]
        public ResourceType carriedResourceType;
        public int carriedAmount = 0;

        private ResourceNode targetResource;
        private TownCenter targetDropOff;
        private float nextGatherTime;

        protected override void Start()
        {
            unitType = UnitType.Worker;
            base.Start();
        }

        protected override void Update()
        {
            if (IsDead) return;

            switch (state)
            {
                case UnitState.Gathering:
                    UpdateGathering();
                    break;
                case UnitState.Carrying:
                    UpdateCarrying();
                    break;
                default:
                    base.Update();
                    break;
            }
        }

        public void CommandGather(ResourceNode node)
        {
            if (node == null || node.IsDepleted) return;

            targetResource = node;
            carriedResourceType = node.resourceType;

            if (carriedAmount >= carryCapacity)
            {
                FindAndMoveToDropOff();
            }
            else
            {
                MoveTo(targetResource.transform.position);
                state = UnitState.Gathering;
            }
        }

        private void UpdateGathering()
        {
            if (targetResource == null || targetResource.IsDepleted)
            {
                if (carriedAmount > 0)
                    FindAndMoveToDropOff();
                else
                    state = UnitState.Idle;
                return;
            }

            float dist = Vector3.Distance(transform.position, targetResource.transform.position);
            if (dist > attackRange)
            {
                MoveTo(targetResource.transform.position);
                state = UnitState.Gathering;
            }
            else
            {
                if (Time.time >= nextGatherTime)
                {
                    nextGatherTime = Time.time + gatherRateSeconds;
                    int gathered = targetResource.Gather(gatherAmountPerTick);
                    carriedAmount += gathered;

                    if (carriedAmount >= carryCapacity)
                    {
                        FindAndMoveToDropOff();
                    }
                }
            }
        }

        private void FindAndMoveToDropOff()
        {
            TownCenter tc = FindNearestTownCenter();
            if (tc != null)
            {
                targetDropOff = tc;
                MoveTo(tc.transform.position);
                state = UnitState.Carrying;
            }
            else
            {
                state = UnitState.Idle;
            }
        }

        private void UpdateCarrying()
        {
            if (targetDropOff == null)
            {
                state = UnitState.Idle;
                return;
            }

            float dist = Vector3.Distance(transform.position, targetDropOff.transform.position);
            if (dist > attackRange + 1.0f)
            {
                MoveTo(targetDropOff.transform.position);
                state = UnitState.Carrying;
            }
            else
            {
                // Deposit resources
                PlayerEconomy.Instance.AddResource(carriedResourceType, carriedAmount);
                carriedAmount = 0;

                // Loop back to gathering if resource still exists
                if (targetResource != null && !targetResource.IsDepleted)
                {
                    CommandGather(targetResource);
                }
                else
                {
                    state = UnitState.Idle;
                }
            }
        }

        private TownCenter FindNearestTownCenter()
        {
            TownCenter[] tcs = FindObjectsOfType<TownCenter>();
            TownCenter nearest = null;
            float minDist = float.MaxValue;

            foreach (var tc in tcs)
            {
                if (tc.teamId == teamId)
                {
                    float d = Vector3.Distance(transform.position, tc.transform.position);
                    if (d < minDist)
                    {
                        minDist = d;
                        nearest = tc;
                    }
                }
            }

            return nearest;
        }
    }
}
