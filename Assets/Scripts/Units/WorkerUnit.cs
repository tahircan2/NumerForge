using UnityEngine;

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
    private GameObject carryVisualObj;

    protected override void Start()
    {
        unitType = UnitType.Worker;
        base.Start();
    }

    protected override void Update()
    {
        if (IsDead) return;

        UpdateCarryVisual();

        switch (state)
        {
            case UnitState.Gathering:
                UpdateGatheringLogic();
                break;
            case UnitState.Carrying:
                UpdateCarryingLogic();
                break;
            default:
                base.Update();
                break;
        }
    }

    private void UpdateCarryVisual()
    {
        if (carryVisualObj == null)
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

            Collider c = carryVisualObj.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }

        if (carryVisualObj != null)
        {
            carryVisualObj.SetActive(carriedAmount > 0);
        }
    }

    public void CommandGather(ResourceNode node)
    {
        if (node == null || node.IsDepleted) return;

        // If carrying a different resource type, drop off current load at TC first
        if (carriedAmount > 0 && node.resourceType != carriedResourceType)
        {
            targetResource = node; // Save intended target for after dropoff
            StartDropOffSequence();
            return;
        }

        targetResource = node;
        carriedResourceType = node.resourceType;

        if (carriedAmount >= carryCapacity)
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

        float dist = Vector3.Distance(transform.position, targetResource.transform.position);
        if (dist > 2.0f)
        {
            MoveTo(targetResource.transform.position);
        }
        state = UnitState.Gathering;
    }

    private void StartDropOffSequence()
    {
        TownCenter tc = FindNearestTownCenter();
        if (tc != null)
        {
            targetDropOff = tc;
            float dist = Vector3.Distance(transform.position, tc.transform.position);
            if (dist > 3.0f)
            {
                MoveTo(tc.transform.position);
            }
            state = UnitState.Carrying;
        }
        else
        {
            state = UnitState.Idle;
        }
    }

    private void UpdateGatheringLogic()
    {
        if (targetResource == null || targetResource.IsDepleted)
        {
            if (carriedAmount > 0) StartDropOffSequence();
            else state = UnitState.Idle;
            return;
        }

        float dist = Vector3.Distance(transform.position, targetResource.transform.position);
        if (dist > 2.2f)
        {
            // Walk towards resource node
            if (currentPath == null || currentPathIndex >= currentPath.Count)
            {
                MoveTo(targetResource.transform.position);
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
                nextGatherTime = Time.time + gatherRateSeconds;
                carriedResourceType = targetResource.resourceType; // Explicitly sync carried resource type
                int gathered = targetResource.Gather(gatherAmountPerTick);
                carriedAmount += gathered;

                if (carriedAmount >= carryCapacity)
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

        float dist = Vector3.Distance(transform.position, targetDropOff.transform.position);
        if (dist > 3.2f)
        {
            // Walk towards TownCenter
            if (currentPath == null || currentPathIndex >= currentPath.Count)
            {
                MoveTo(targetDropOff.transform.position);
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
            if (PlayerEconomy.Instance != null)
            {
                PlayerEconomy.Instance.AddResource(carriedResourceType, carriedAmount);
                Debug.Log($"[WorkerUnit] Deposited {carriedAmount} {carriedResourceType} to PlayerEconomy. Total Food: {PlayerEconomy.Instance.food}");
            }
            carriedAmount = 0;

            // Loop back to resource gathering
            if (targetResource != null && !targetResource.IsDepleted)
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
}
