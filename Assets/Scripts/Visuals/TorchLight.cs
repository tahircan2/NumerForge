using UnityEngine;

/// <summary>
/// R7-04/W-01: flickering fire light. Visual only. On only from Medium quality up and while the flame is drawn (fog toggles
/// renderers, not lights), so fogged or Low-tier torches cost nothing. Intensity, colour and height all breathe a little,
/// so walls and ground near a fire never sit under a steady lamp.
/// </summary>
[RequireComponent(typeof(Light))]
public class TorchLight : MonoBehaviour
{
    private const int MinQuality = 2; // Medium
    private const int VertexBelowQuality = 4; // Very High
    [SerializeField] private float baseIntensity = 2.2f;
    [SerializeField] private Renderer flame;
    private static readonly Color Ember = new Color(1f, 0.52f, 0.2f), Gold = new Color(1f, 0.74f, 0.36f);
    private Vector3 rest;
    private Light lamp;
    private float seed;
    public static readonly System.Collections.Generic.List<TorchLight> Lit = new System.Collections.Generic.List<TorchLight>();

    private void Awake() { lamp = GetComponent<Light>(); seed = Random.value * 100f; rest = transform.localPosition; }

    /// <summary>For fires made at run time (burning buildings): light follows the given flame renderer's fog visibility.</summary>
    public void Bind(Renderer flameRenderer, float intensity) { flame = flameRenderer; baseIntensity = intensity; }

    private void OnDisable() => Lit.Remove(this);

    private void Update()
    {
        lamp.enabled = QualitySettings.GetQualityLevel() >= MinQuality && (flame == null || flame.enabled);
        if (lamp.enabled != Lit.Contains(this)) { if (lamp.enabled) Lit.Add(this); else Lit.Remove(this); }
        if (!lamp.enabled) return;
        // OPT-03: as a pixel light every lit renderer (an army rallied at the Town Center) draws an extra ForwardAdd pass;
        // per-vertex fire light costs nothing. Very High+ keeps the pixel light.
        lamp.renderMode = QualitySettings.GetQualityLevel() >= VertexBelowQuality ? LightRenderMode.Auto : LightRenderMode.ForceVertex;
        float slow = Mathf.PerlinNoise(Time.time * 2.1f, seed), quick = Mathf.PerlinNoise(Time.time * 9f, seed + 40f);
        lamp.intensity = baseIntensity * (0.62f + 0.3f * quick + 0.2f * slow + 0.08f * Mathf.Sin(Time.time * 27f + seed));
        lamp.color = Color.Lerp(Ember, Gold, quick);
        transform.localPosition = rest + new Vector3(quick - 0.5f, (slow - 0.5f) * 0.6f, 0.5f - quick) * 0.12f;
    }
}
