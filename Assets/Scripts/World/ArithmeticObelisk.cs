using UnityEngine;

public class ArithmeticObelisk : MonoBehaviour
{
    public string obeliskName = "Contested Arithmetic Obelisk";
    public string zoneType = "Mathematical Anomaly Zone";
    public float essenceYieldMultiplier = 1.5f;
    public bool isControlled = false;

    private void OnDestroy()
    {
        // G8-4: Unregister from FogRegistry on any destroy path
        FogOfWarManager.UnregisterObelisk(this);
    }
}
