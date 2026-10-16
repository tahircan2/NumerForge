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

    private Camera cam;
    private CommandBuffer cb;
    private Material mat, selectedMat;
    private Shader maskShader;
    private readonly HashSet<Unit> selected = new HashSet<Unit>();
    private readonly Dictionary<Unit, Renderer[]> cache = new Dictionary<Unit, Renderer[]>();
    // Every renderer of the unit that is not a main one (cape, shield, weapon, helmet plume): they only mark the unit as
    // visible so they never read as cover.
    private readonly Dictionary<Unit, Renderer[]> trimCache = new Dictionary<Unit, Renderer[]>();
    private readonly List<Material> slots = new List<Material>();
    private readonly List<(Renderer, int, int, bool)> drawn = new List<(Renderer, int, int, bool)>();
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

    private void OnDestroy()
    {
        Detach();
        cb?.Release(); cb = null;
        if (mat != null) Destroy(mat);
        if (selectedMat != null) Destroy(selectedMat);
    }

    public static Color CoverColor(string team, bool selected)
    {
        Color color = Color.Lerp(TeamColors.Of(team), Color.white, selected ? 0.22f : 0.08f);
        color.a = selected ? 0.68f : 0.22f;
        return color;
    }

    private void Detach()
    {
        if (cam != null && cb != null) cam.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, cb);
        cam = null;
    }

    // Body, mount or hull only: capes, weapons, shields and flags add little to a flat blob but tripled the draw calls
    // (P01: 200 units ≈ 4 ms main / 2.4 ms render thread).
    private const float MinShareOfLargest = 0.25f;

    public static Renderer[] MainRenderers(GameObject unit)
    {
        var all = System.Array.FindAll(unit.GetComponentsInChildren<Renderer>(),
            r => (r is MeshRenderer || r is SkinnedMeshRenderer) && !r.name.Contains("UCX"));
        float largest = 0f;
        foreach (var r in all) largest = Mathf.Max(largest, Volume(r));
        return System.Array.FindAll(all, r => Volume(r) >= largest * MinShareOfLargest);
    }

    private static float Volume(Renderer r) { var s = r.bounds.size; return s.x * s.y * s.z; }

    private bool Mark(Renderer r, out int first, out int count)
    {
        first = count = 0;
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) return false;
        r.GetSharedMaterials(slots);
        count = slots.Count;
        if (count > 0 && maskShader != null && slots[count - 1] != null && slots[count - 1].shader == maskShader)
            first = count - 1;
        for (int s = first; s < count; s++) cb.DrawRenderer(r, mat, s, 0);
        return true;
    }

    private void LateUpdate()
    {
        var main = Camera.main;
        if (main == null) { Detach(); return; }
        if (main != cam)
        {
            Detach();
            var shader = Shader.Find("Custom/UnitSilhouette");
            if (shader == null) { enabled = false; return; }
            maskShader = Shader.Find("Hidden/UnitSilhouetteInert");
            mat ??= new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            selectedMat ??= new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            mat.SetFloat("_Bias", CoverBias);
            selectedMat.SetFloat("_Bias", CoverBias);
            cb ??= new CommandBuffer { name = "UnitSilhouette" };
            cam = main;
            cam.AddCommandBuffer(CameraEvent.AfterForwardAlpha, cb);
        }

        cb.Clear();
        var sel = SelectionManager.Instance;
        if (sel == null || FogOfWarManager.RegisteredUnits == null) return;
        if (Time.unscaledTime >= nextCacheReset) { cache.Clear(); trimCache.Clear(); nextCacheReset = Time.unscaledTime + 2f; }

        mat.SetColor("_Color", CoverColor(sel.playerTeam, false));
        selectedMat.SetColor("_Color", CoverColor(sel.playerTeam, true));
        selected.Clear();
        var units = sel.SelectedUnits;
        for (int i = 0; i < units.Count; i++) selected.Add(units[i]);
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned) continue;
            bool own = u.teamId == sel.playerTeam;
            if (!cache.TryGetValue(u, out var rends))
            {
                cache[u] = rends = MainRenderers(u.gameObject);
                trimCache[u] = System.Array.FindAll(u.GetComponentsInChildren<Renderer>(),
                    r => (r is MeshRenderer || r is SkinnedMeshRenderer) && !r.name.Contains("UCX") && System.Array.IndexOf(rends, r) < 0);
            }
            // Pass 0 for every unit, own or not, trim parts included: a body is only "covered" by scenery, never by
            // another unit or by its own shield, cape or weapon.
            foreach (var r in trimCache[u]) Mark(r, out _, out _);
            foreach (var r in rends)
            {
                if (!Mark(r, out int first, out int count) || !own) continue;
                drawn.Add((r, first, count, selected.Contains(u)));
            }
        }
        // Draw selected units first: their stencil wins where covered bodies overlap.
        for (int emphasis = 1; emphasis >= 0; emphasis--)
            foreach (var (r, first, count, isSelected) in drawn)
                if (isSelected == (emphasis == 1))
                    for (int s = first; s < count; s++) cb.DrawRenderer(r, isSelected ? selectedMat : mat, s, 1);
        drawn.Clear();
    }
}
