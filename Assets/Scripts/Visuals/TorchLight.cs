using UnityEngine;

/// <summary>
/// R7-04: flickering torch light. Visual only. On only from Medium quality up and while the flame is drawn (fog toggles
/// renderers, not lights), so fogged or Low-tier torches cost nothing.
/// </summary>
[RequireComponent(typeof(Light))]
public class TorchLight : MonoBehaviour
{
    private const int MinQuality = 2; // Medium
    private const float BaseIntensity = 1.3f;

    [SerializeField] private Renderer flame;
    private Light lamp;
    private float seed;
    public static readonly System.Collections.Generic.List<TorchLight> Lit = new System.Collections.Generic.List<TorchLight>();

    private void Awake() { lamp = GetComponent<Light>(); seed = Random.value * 100f; }

    private void OnDisable() => Lit.Remove(this);

    private void Update()
    {
        lamp.enabled = QualitySettings.GetQualityLevel() >= MinQuality && (flame == null || flame.enabled);
        if (lamp.enabled != Lit.Contains(this)) { if (lamp.enabled) Lit.Add(this); else Lit.Remove(this); }
        if (lamp.enabled) lamp.intensity = BaseIntensity * (0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 7f, seed) + 0.1f * Mathf.Sin(Time.time * 23f + seed));
    }
}
