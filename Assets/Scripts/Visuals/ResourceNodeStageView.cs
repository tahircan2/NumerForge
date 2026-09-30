using UnityEngine;

/// <summary>
/// Picks a resource node's model stage from its remaining share, which host and client already share
/// (amountRemaining is in the snapshot). Restages only on change; a depleted node is switched off by gameplay.
/// </summary>
public class ResourceNodeStageView : MonoBehaviour
{
    private ResourceNode node;
    private string shown;
    private int lastAmount = -1;
    private float nextBits;

    public string CurrentStage
    {
        get
        {
            if (node == null) node = GetComponent<ResourceNode>();
            float share = (float)node.amountRemaining / Mathf.Max(1, node.maxAmount);
            return share > 0.66f ? "Full" : share > 0.33f ? "Medium" : "Low";
        }
    }

    public void MarkShown() => shown = CurrentStage;

    private void LateUpdate()
    {
        string stage = CurrentStage;
        // Amount drops only when a worker gathers (host) or the snapshot says one did (client).
        if (node.amountRemaining < lastAmount && Time.time >= nextBits)
        {
            nextBits = Time.time + 0.4f;
            VfxPool.Play("Gather_" + node.resourceType, node.transform.position + Vector3.up * 0.8f);
        }
        lastAmount = node.amountRemaining;
        if (stage == shown) return;
        shown = stage;
        WorldDecorator.Instance?.DecorateResourceNode(node);
    }
}
