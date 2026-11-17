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

    /// <summary>Diagnostic: draw pass 0 from the command buffer for every renderer (pre-PERF-201 path).</summary>
    public static bool LegacyPass0;
    private static readonly HashSet<Unit> Dirty = new HashSet<Unit>();
    /// <summary>A unit's renderers or their materials changed (tool swap, carried load): re-mask it this frame.</summary>
    public static void MarkDirty(Unit unit) { if (unit != null) Dirty.Add(unit); }
    /// <summary>A unit's own materials without the mask slot this component may have appended.</summary>
    public static Material[] WithoutMask(Material[] materials) =>
        System.Array.FindAll(materials, m => m == null || m.shader == null || m.shader.name != "Hidden/UnitSilhouetteMask");

    private Camera cam;
    private CommandBuffer cb;
    private Material mat, selectedMat, stencilMat, inertMat;
    private Shader maskShader;
    private bool legacyApplied;
    private readonly HashSet<Unit> selected = new HashSet<Unit>();
    private readonly List<Material> slots = new List<Material>();
    private readonly List<Renderer> found = new List<Renderer>();
    private readonly List<(Renderer, int, int, bool)> drawn = new List<(Renderer, int, int, bool)>();
    private readonly List<Unit> gone = new List<Unit>();
    private readonly Plane[] planes = new Plane[6];

    // Pass 0 marks the pixels where a live unit is itself visible (stencil 64). PERF-201: the camera draws it as a last
    // material slot (Hidden/UnitSilhouetteMask, queue 5000) in its own render loop; only renderers that cannot carry that
    // slot (several submeshes without the OV-27 union submesh) are still drawn here.
    private sealed class Entry
    {
        public Renderer[] main = System.Array.Empty<Renderer>();
        public int[] first = System.Array.Empty<int>(), count = System.Array.Empty<int>();
        public readonly List<Renderer> masked = new List<Renderer>();
        public readonly List<Renderer> unmaskable = new List<Renderer>();
        public float nextRefresh;
        public int frame;
    }
    private readonly Dictionary<Unit, Entry> entries = new Dictionary<Unit, Entry>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        var go = new GameObject("UnitSilhouette");
        go.AddComponent<UnitSilhouette>();
        DontDestroyOnLoad(go);
    }

    private void OnDisable() { Detach(); StripAll(); }

    private void OnDestroy()
    {
        Detach();
        StripAll();
        cb?.Release(); cb = null;
        if (mat != null) Destroy(mat);
        if (selectedMat != null) Destroy(selectedMat);
        if (stencilMat != null) Destroy(stencilMat);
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
        var all = System.Array.FindAll(unit.GetComponentsInChildren<Renderer>(), IsUnitMesh);
        float largest = 0f;
        foreach (var r in all) largest = Mathf.Max(largest, Volume(r));
        return System.Array.FindAll(all, r => Volume(r) >= largest * MinShareOfLargest);
    }

    private static bool IsUnitMesh(Renderer r) => (r is MeshRenderer || r is SkinnedMeshRenderer) && !r.name.Contains("UCX");
    private static float Volume(Renderer r) { var s = r.bounds.size; return s.x * s.y * s.z; }

    private static int SubMeshes(Renderer r)
    {
        var mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
        return mesh != null ? mesh.subMeshCount : 0;
    }

    private bool IsMask(Material m) => m != null && (m == stencilMat || m.shader == maskShader);

    // A renderer carries the mask when its last slot draws the whole mesh again: one submesh (slot appended) or the
    // OV-27 union submesh (inert slot swapped). Anything else stays on the command-buffer pass 0, exactly as before.
    private bool TryMask(Renderer r)
    {
        int sub = SubMeshes(r);
        r.GetSharedMaterials(slots);
        int n = slots.Count;
        if (sub == 0 || n == 0) return false;
        if (slots[n - 1] == stencilMat) return true;
        if (sub == n && n > 1 && slots[n - 1] != null && slots[n - 1].shader == maskShader) slots[n - 1] = stencilMat;
        else if (sub == 1 && n == 1) slots.Add(stencilMat);
        else return false;
        r.sharedMaterials = slots.ToArray();
        return true;
    }

    private void Unmask(Renderer r)
    {
        if (r == null) return;
        r.GetSharedMaterials(slots);
        int n = slots.Count;
        if (n == 0 || slots[n - 1] != stencilMat) return;
        if (n > 1 && SubMeshes(r) == n) slots[n - 1] = inertMat;
        else slots.RemoveAt(n - 1);
        r.sharedMaterials = slots.ToArray();
    }

    private void Strip(Entry e) { foreach (var r in e.masked) Unmask(r); e.masked.Clear(); }

    private void StripAll()
    {
        foreach (var e in entries.Values) Strip(e);
        entries.Clear();
    }

    private void Refresh(Unit u, Entry e)
    {
        e.nextRefresh = Time.unscaledTime + 2f;
        e.main = MainRenderers(u.gameObject);
        e.unmaskable.Clear();
        found.Clear();
        u.GetComponentsInChildren(found);
        var previous = new HashSet<Renderer>(e.masked);
        e.masked.Clear();
        foreach (var r in found)
        {
            if (!IsUnitMesh(r)) continue;
            if (!LegacyPass0 && stencilMat != null && DrawnByCamera(r) && TryMask(r)) { e.masked.Add(r); previous.Remove(r); }
            else { Unmask(r); e.unmaskable.Add(r); }
        }
        foreach (var r in previous) Unmask(r);
        e.first = new int[e.main.Length];
        e.count = new int[e.main.Length];
        for (int i = 0; i < e.main.Length; i++)
        {
            var r = e.main[i];
            r.GetSharedMaterials(slots);
            int n = slots.Count, sub = SubMeshes(r);
            // Pass 1 draws the union submesh when there is one, else every real submesh; never the appended mask slot.
            if (n > 1 && IsMask(slots[n - 1]) && sub == n) { e.first[i] = n - 1; e.count[i] = n; }
            else { e.first[i] = 0; e.count[i] = n > 0 && IsMask(slots[n - 1]) ? n - 1 : n; }
        }
    }

    // The camera skips these; the command buffer draws them regardless, so they keep the command-buffer pass 0.
    private bool DrawnByCamera(Renderer r) => r.shadowCastingMode != ShadowCastingMode.ShadowsOnly && !r.forceRenderingOff
        && (cam.cullingMask & (1 << r.gameObject.layer)) != 0;

    private bool Visible(Renderer r) => r != null && r.enabled && r.gameObject.activeInHierarchy && GeometryUtility.TestPlanesAABB(planes, r.bounds);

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
            var stencilShader = Shader.Find("Hidden/UnitSilhouetteMask");
            mat ??= new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            selectedMat ??= new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            if (stencilMat == null && stencilShader != null && stencilShader.isSupported)
                stencilMat = new Material(stencilShader) { hideFlags = HideFlags.HideAndDontSave, name = "UnitSilhouetteMask" };
            if (inertMat == null) inertMat = Resources.Load<Material>("Units/M_UnitSilhouetteInert");
            if (inertMat == null) { if (stencilMat != null) Destroy(stencilMat); stencilMat = null; } // cannot restore union slots
            mat.SetFloat("_Bias", CoverBias);
            selectedMat.SetFloat("_Bias", CoverBias);
            cb ??= new CommandBuffer { name = "UnitSilhouette" };
            cam = main;
            cam.AddCommandBuffer(CameraEvent.AfterForwardAlpha, cb);
        }

        cb.Clear();
        var sel = SelectionManager.Instance;
        if (sel == null || FogOfWarManager.RegisteredUnits == null) return;
        if (legacyApplied != LegacyPass0) { StripAll(); legacyApplied = LegacyPass0; }

        mat.SetColor("_Color", CoverColor(sel.playerTeam, false));
        selectedMat.SetColor("_Color", CoverColor(sel.playerTeam, true));
        selected.Clear();
        var units = sel.SelectedUnits;
        for (int i = 0; i < units.Count; i++) selected.Add(units[i]);
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        int frame = Time.frameCount;
        float now = Time.unscaledTime;
        foreach (var u in FogOfWarManager.RegisteredUnits)
        {
            if (u == null || u.IsDead || u.IsGarrisoned) continue;
            if (!entries.TryGetValue(u, out var e)) { entries[u] = e = new Entry(); Refresh(u, e); }
            else if (now >= e.nextRefresh || Dirty.Contains(u)) Refresh(u, e);
            e.frame = frame;
            // Pass 0 for every unit, own or not, trim parts included: a body is only "covered" by scenery, never by
            // another unit or by its own shield, cape or weapon.
            foreach (var r in e.unmaskable)
            {
                if (!Visible(r)) continue;
                r.GetSharedMaterials(slots);
                int n = slots.Count;
                for (int s = n > 1 && slots[n - 1] != null && slots[n - 1].shader == maskShader ? n - 1 : 0; s < n; s++) cb.DrawRenderer(r, mat, s, 0);
            }
            if (u.teamId != sel.playerTeam) continue;
            bool isSelected = selected.Contains(u);
            for (int i = 0; i < e.main.Length; i++)
                if (Visible(e.main[i])) drawn.Add((e.main[i], e.first[i], e.count[i], isSelected));
        }
        Dirty.Clear();
        // A unit that died, garrisoned or left the registry no longer marks itself visible.
        foreach (var kv in entries) if (kv.Value.frame != frame) gone.Add(kv.Key);
        foreach (var u in gone) { Strip(entries[u]); entries.Remove(u); }
        gone.Clear();
        // Draw selected units first: their stencil wins where covered bodies overlap.
        for (int emphasis = 1; emphasis >= 0; emphasis--)
            foreach (var (r, first, count, isSelected) in drawn)
                if (isSelected == (emphasis == 1))
                    for (int s = first; s < count; s++) cb.DrawRenderer(r, isSelected ? selectedMat : mat, s, 1);
        drawn.Clear();
    }
}
