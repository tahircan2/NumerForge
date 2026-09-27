using UnityEngine;

public class ResourceNode : MonoBehaviour
{
    [Header("Resource Config")]
    public ResourceType resourceType = ResourceType.Food;
    public int amountRemaining = 500;
    public int maxAmount = 500;

    public bool IsDepleted => amountRemaining <= 0;

    public int Gather(int amountRequested)
    {
        if (IsDepleted) return 0;

        int gathered = Mathf.Min(amountRequested, amountRemaining);
        amountRemaining -= gathered;

        if (amountRemaining <= 0)
        {
            amountRemaining = 0;
            OnDepleted();
        }

        return gathered;
    }

    private void OnDepleted()
    {
        Debug.Log($"[ResourceNode] {resourceType} node depleted.");
        // G8-4: Unregister from FogRegistry when resource is exhausted
        FogOfWarManager.UnregisterResource(this);
        gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        // G8-4: Unregister on any destroy path (scene reload, reroll, etc.)
        FogOfWarManager.UnregisterResource(this);
    }
}
