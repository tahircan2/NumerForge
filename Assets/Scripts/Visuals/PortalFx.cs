using UnityEngine;

/// <summary>Spins and pulses the contested-centre portal: swirl quads, core breathing, light flicker. Visual only.</summary>
public class PortalFx : MonoBehaviour
{
    public Transform core, swirlA, swirlB, runes;
    public Light glow;
    private float seed;

    private void Awake() { seed = Random.value * 10f; }

    private void Update()
    {
        float t = Time.time + seed;
        if (core != null) core.localScale = Vector3.one * (2.6f + 0.18f * Mathf.Sin(t * 1.7f));
        if (swirlA != null) swirlA.localRotation = Quaternion.Euler(0f, 0f, t * 40f);
        if (swirlB != null) swirlB.localRotation = Quaternion.Euler(0f, 0f, -t * 65f);
        if (runes != null) runes.localRotation = Quaternion.Euler(90f, t * 12f, 0f);
        if (glow != null) glow.intensity = 2.4f + 0.5f * Mathf.Sin(t * 3.1f) + 0.3f * Mathf.PerlinNoise(t * 4f, 0f);
    }
}

/// <summary>Keeps a quad facing the main camera.</summary>
public class Billboard : MonoBehaviour
{
    private void LateUpdate()
    {
        var c = Camera.main;
        if (c != null) transform.rotation = c.transform.rotation * Quaternion.Euler(0f, 0f, transform.localEulerAngles.z);
    }
}
