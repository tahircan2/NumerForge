using UnityEngine;
using RTS.Core;

namespace RTS.Resources
{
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
            gameObject.SetActive(false);
        }
    }
}
