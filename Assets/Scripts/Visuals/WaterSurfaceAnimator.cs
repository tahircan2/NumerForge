using UnityEngine;

/// <summary>
/// WaterSurfaceAnimator — Animates river water texture UV offset to simulate flowing water and shimmering caustics.
/// Lightweight, zero allocation, adheres to Ponytail anti-bloat principles.
/// </summary>
public class WaterSurfaceAnimator : MonoBehaviour
{
    [SerializeField] private Vector2 flowSpeed = new Vector2(0.06f, 0.015f);
    private Renderer rend;
    private Material matInstance;

    private void Start()
    {
        rend = GetComponent<Renderer>();
        if (rend != null)
        {
            matInstance = rend.material; // creates an instance so shared project asset is not modified
        }
    }

    private void Update()
    {
        if (matInstance != null && matInstance.HasProperty("_MainTex"))
        {
            float offsetX = (Time.time * flowSpeed.x) % 1f;
            float offsetY = (Time.time * flowSpeed.y) % 1f;
            matInstance.mainTextureOffset = new Vector2(offsetX, offsetY);
        }
    }

    private void OnDestroy()
    {
        if (matInstance != null)
        {
            Destroy(matInstance);
        }
    }
}
