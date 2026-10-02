using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the local player's own units as a flat team-colour silhouette wherever trees, rocks or buildings hide
/// them. Own units only, so it reveals nothing the player does not already know.
/// </summary>
public class UnitSilhouette : MonoBehaviour
{
    private const float CoverBias = 0.5f;
    private static readonly Color Tint = new Color(1f, 1f, 1f, 0.6f);

    private Camera cam;
    private CommandBuffer cb;
    private Material mat;
    private readonly Dictionary<Unit, Renderer[]> cache = new Dictionary<Unit, Renderer[]>();
    private readonly List<Material> slots = new List<Material>();
    private readonly List<(Renderer, int)> drawn = new List<(Renderer, int)>();
    private readonly Plane[] planes = new Plane[6];
    private float nextCacheReset;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        var go = new GameObject("UnitSilhouette");
        go.AddComponent<UnitSilhouette>();
        DontDestroyOnLoad(go);
    }

    private void OnDisable() => Detach();

    private void Detach()
    {
        if (cam != null && cb != null) cam.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, cb);
        cam = null;
    }

    private void LateUpdate()
    {
        var main = Camera.main;
        if (main != cam)
        {
            Detach();
            if (main == null) return;
            var shader = Shader.Find("Custom/UnitSilhouette");
            if (shader == null) { enabled = false; return; }
            mat ??= new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            mat.SetFloat("_Bias", CoverBias);
            cb ??= new CommandBuffer { name = "UnitSilhouette" };
            cam = main;
            cam.AddCommandBuffer(CameraEvent.AfterForwardAlpha, cb);
        }

        cb.Clear();
        var sel = SelectionManager.Instance;
        if (sel == null || FogOfWarManager.RegisteredUnits == null) return;
        if (Time.unscaledTime >= nextCacheReset) { cache.Clear(); nextCacheReset = Time.unscaledTime + 2f; }

        mat.SetColor("_Color", TeamColors.Of(sel.playerTeam) * Tint);
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.teamId != sel.playerTeam) continue;
            if (!cache.TryGetValue(u, out var rends))
                cache[u] = rends = System.Array.FindAll(u.GetComponentsInChildren<Renderer>(),
                    r => (r is MeshRenderer || r is SkinnedMeshRenderer) && !r.name.Contains("UCX"));
            foreach (var r in rends)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                r.GetSharedMaterials(slots);
                for (int s = 0; s < slots.Count; s++) cb.DrawRenderer(r, mat, s, 0);
                drawn.Add((r, slots.Count));
            }
        }
        foreach (var (r, n) in drawn)
            for (int s = 0; s < n; s++) cb.DrawRenderer(r, mat, s, 1);
        drawn.Clear();
    }
}
