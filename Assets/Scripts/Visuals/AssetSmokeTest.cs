using UnityEngine;

/// <summary>
/// AssetSmokeTest — 10-minute isolated visual smoke test requested by the user.
/// Spawns 4 core assets deterministically at fixed coordinates to prove the pipeline:
///   1. Highlands Town Center at (0, 0, 0)
///   2. Highlands Barracks at (8, 0, 0)
///   3. Nature Tree at (-8, 0, 0)
///   4. Nature Rock at (-8, 0, 8)
/// Outputs comprehensive diagnostics (prefab, source, instantiate, bounds, renderer, materials).
/// </summary>
public class AssetSmokeTest : MonoBehaviour
{
    [Header("Smoke Test Controls")]
    public bool autoRunOnStart = true;
    public bool clearPreviousOnRun = true;

    [Header("Asset Prefabs (Inspector or Resources fallback)")]
    public GameObject townCenterPrefab;
    public GameObject barracksPrefab;
    public GameObject treePrefab;
    public GameObject rockPrefab;

    private void Start()
    {
        if (autoRunOnStart)
        {
            RunSmokeTest();
        }
    }

    [ContextMenu("Run Smoke Test")]
    public void RunSmokeTest()
    {
        Debug.Log("<b><color=#00FF7F>[AssetSmokeTest] Starting isolated visual smoke test...</color></b>");

        // 1. Resolve Prefabs
        if (townCenterPrefab == null)
            townCenterPrefab = Resources.Load<GameObject>("Art/Buildings/PF_BLD_TownCenter");
        if (barracksPrefab == null)
            barracksPrefab = Resources.Load<GameObject>("Art/Buildings/PF_BLD_Barracks");
        if (treePrefab == null)
            treePrefab = Resources.Load<GameObject>("Art/Environment/PF_ENV_TreeCommon");
        if (rockPrefab == null)
            rockPrefab = Resources.Load<GameObject>("Art/Environment/PF_ENV_RockMedium");

        // 2. Setup Container
        GameObject container = GameObject.Find("AssetSmokeTest_Container");
        if (container != null && clearPreviousOnRun)
        {
            if (Application.isPlaying) Destroy(container);
            else DestroyImmediate(container);
            container = null;
        }

        if (container == null)
        {
            container = new GameObject("AssetSmokeTest_Container");
        }

        // 3. Spawn Test Elements at fixed coordinates
        SpawnTestAsset(container.transform, "Highlands Town Center", townCenterPrefab, new Vector3(0, 0, 0));
        SpawnTestAsset(container.transform, "Highlands Barracks", barracksPrefab, new Vector3(8, 0, 0));
        SpawnTestAsset(container.transform, "Nature Tree", treePrefab, new Vector3(-8, 0, 0));
        SpawnTestAsset(container.transform, "Nature Rock", rockPrefab, new Vector3(-8, 0, 8));

        Debug.Log("<b><color=#00FF7F>[AssetSmokeTest] Smoke test complete. 4 test assets spawned and logged.</color></b>");
    }

    private void SpawnTestAsset(Transform parent, string label, GameObject prefab, Vector3 worldPos)
    {
        if (prefab == null)
        {
            Debug.LogError($"[AssetSmokeTest] ❌ FAILED: {label} prefab is NULL! Could not resolve from Resources or Inspector.");
            return;
        }

        GameObject instance = Instantiate(prefab, parent);
        instance.name = $"SmokeTest_{label.Replace(" ", "_")}";
        instance.transform.position = worldPos;
        instance.transform.rotation = Quaternion.identity;

        // Ensure active and visible
        instance.SetActive(true);

        Renderer rend = instance.GetComponentInChildren<Renderer>();
        string matInfo = "No Renderer";
        string boundsInfo = "N/A";
        string shaderInfo = "N/A";

        if (rend != null)
        {
            rend.enabled = true;
            boundsInfo = $"Bounds Center: {rend.bounds.center}, Size: {rend.bounds.size}, Min.Y: {rend.bounds.min.y:F2}, Max.Y: {rend.bounds.max.y:F2}";
            if (rend.sharedMaterial != null)
            {
                matInfo = rend.sharedMaterial.name;
                shaderInfo = rend.sharedMaterial.shader != null ? rend.sharedMaterial.shader.name : "NULL Shader";
            }
        }

        Debug.Log($"[AssetSmokeTest] ✅ SPAWNED {label}:\n" +
                  $"  • Name: {instance.name}\n" +
                  $"  • World Pos: {instance.transform.position}\n" +
                  $"  • Local Scale: {instance.transform.localScale}\n" +
                  $"  • ActiveSelf: {instance.activeSelf}\n" +
                  $"  • Renderer: {(rend != null ? (rend.enabled ? "ENABLED" : "DISABLED") : "MISSING")}\n" +
                  $"  • Material: {matInfo} (Shader: {shaderInfo})\n" +
                  $"  • {boundsInfo}");
    }
}
