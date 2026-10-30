using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Game-feel layer for the pointer: the cursor says what a right-click would do (attack / gather / build / move) and is
/// never the Windows arrow while the game runs. Presentation only; the orders themselves stay in <see cref="SelectionManager"/>.
/// Cursors are drawn once at startup (no art files), the pick runs ten times a second.
/// </summary>
public sealed class ContextCursor : MonoBehaviour
{
    private enum Kind { Normal, Move, Attack, Gather, Build, Target }

    private static ContextCursor instance;
    internal static Vector2? PointerOverride; // edit-time checks drive the pick without a real mouse
    private readonly Texture2D[] textures = new Texture2D[6];
    private readonly Vector2[] hotspots = new Vector2[6];
    private Kind shown = (Kind)(-1);
    private float nextPick;
    private const int Size = 32;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null || Application.isBatchMode) return;
        instance = new GameObject("ContextCursor").AddComponent<ContextCursor>();
        DontDestroyOnLoad(instance.gameObject);
    }

    private void Awake()
    {
        Build(Kind.Normal, DrawNormal, new Vector2(4, 4));
        Build(Kind.Move, DrawMove, new Vector2(4, 4));
        Build(Kind.Attack, DrawAttack, new Vector2(16, 16));
        Build(Kind.Gather, DrawGather, new Vector2(5, 5));
        Build(Kind.Build, DrawBuild, new Vector2(5, 5));
        Build(Kind.Target, DrawTarget, new Vector2(16, 16));
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        foreach (var t in textures) if (t != null) Destroy(t);
    }

    private void Update()
    {
        var sel = SelectionManager.Instance;
        var cam = Camera.main;
        if (sel == null || cam == null || (Mouse.current == null && !PointerOverride.HasValue)) { Apply(Kind.Normal); return; }
        if (Time.unscaledTime < nextPick) return;
        nextPick = Time.unscaledTime + 0.1f;

        if (EscMenuUI.IsOpen || (!PointerOverride.HasValue && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())) { Apply(Kind.Normal); return; }
        if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing) { Apply(Kind.Normal); return; }
        if (SelectionManager.AttackMoveArmed || AoEHUDManager.OperationTargeting) { Apply(Kind.Target); return; }

        string team = sel.playerTeam;
        var units = sel.SelectedUnits;
        bool hasUnits = units.Count > 0;
        bool hasWorker = false;
        foreach (var u in units) if (u is WorkerUnit) { hasWorker = true; break; }
        bool hasSoldier = hasUnits && !(units.Count == 1 && hasWorker);

        Kind kind = Kind.Normal;
        var ray = cam.ScreenPointToRay(PointerOverride ?? Mouse.current.position.ReadValue());
        if (Physics.Raycast(ray, out RaycastHit hit, 400f, ~0, QueryTriggerInteraction.Ignore))
        {
            var unit = hit.collider.GetComponentInParent<Unit>();
            var building = unit == null ? hit.collider.GetComponentInParent<Building>() : null;
            var node = unit == null && building == null ? hit.collider.GetComponentInParent<ResourceNode>() : null;
            if (unit != null && !unit.IsDead)
            {
                bool enemy = unit.teamId != team;
                if (enemy && Seen(team, unit.transform.position) && hasSoldier) kind = Kind.Attack;
            }
            else if (building != null && !building.IsDestroyed)
            {
                bool enemy = building.teamId != team;
                if (enemy && Seen(team, building.transform.position) && hasSoldier) kind = Kind.Attack;
                else if (!enemy && building.IsUnderConstruction && hasWorker) kind = Kind.Build;
            }
            else if (node != null && !node.IsDepleted && node.UsableBy(team))
            {
                if (hasWorker) kind = Kind.Gather;
            }
            else if (hasUnits) kind = Kind.Move;
        }
        Apply(kind);
    }

    private static bool Seen(string team, Vector3 pos) =>
        FogOfWarManager.Instance == null || FogOfWarManager.Instance.GetTileStateAtWorldPos(team, pos) == FogState.Visible;

    private void Apply(Kind kind)
    {
        if (kind == shown) return;
        shown = kind;
        Cursor.SetCursor(textures[(int)kind], hotspots[(int)kind], CursorMode.Auto);
    }

    // ---- procedural cursor art ----------------------------------------------------------------------------------

    private delegate float Shape(Vector2 p); // signed distance in pixels, < 0 inside

    private void Build(Kind kind, System.Func<Shape[]> shapes, Vector2 hotspot)
    {
        var px = new Color[Size * Size];
        var parts = shapes();
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var p = new Vector2(x + 0.5f, Size - 1 - y + 0.5f); // image y is flipped for cursors
                float d = float.MaxValue;
                foreach (var s in parts) d = Mathf.Min(d, s(p));
                float fill = Mathf.Clamp01(0.5f - d);
                float edge = Mathf.Clamp01(0.5f - (d - 1.6f));
                if (edge <= 0f) continue;
                Color c = Color.Lerp(new Color(0.06f, 0.05f, 0.05f, edge * 0.95f), new Color(0.98f, 0.95f, 0.88f, 1f), fill);
                px[y * Size + x] = c;
            }
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        tex.SetPixels(px);
        tex.Apply();
        textures[(int)kind] = tex;
        hotspots[(int)kind] = hotspot;
    }

    private static float Seg(Vector2 p, Vector2 a, Vector2 b, float r)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t) - r;
    }

    private static Shape[] DrawNormal() => new Shape[] // plain pointer arrow
    {
        p => Seg(p, new Vector2(4, 28), new Vector2(4, 6), 1.6f),
        p => Seg(p, new Vector2(4, 28), new Vector2(15, 17), 1.6f),
        p => Seg(p, new Vector2(4, 6), new Vector2(15, 17), 1.6f),
    };

    private static Shape[] DrawMove() => new Shape[]
    {
        p => Seg(p, new Vector2(4, 28), new Vector2(4, 6), 1.6f),
        p => Seg(p, new Vector2(4, 28), new Vector2(15, 17), 1.6f),
        p => Seg(p, new Vector2(4, 6), new Vector2(15, 17), 1.6f),
        p => Seg(p, new Vector2(18, 10), new Vector2(26, 16), 1.5f),
        p => Seg(p, new Vector2(18, 22), new Vector2(26, 16), 1.5f),
    };

    private static Shape[] DrawAttack() => new Shape[] // crossed swords
    {
        p => Seg(p, new Vector2(6, 6), new Vector2(26, 26), 1.7f),
        p => Seg(p, new Vector2(26, 6), new Vector2(6, 26), 1.7f),
        p => Seg(p, new Vector2(9, 14), new Vector2(14, 9), 1.4f),
        p => Seg(p, new Vector2(23, 14), new Vector2(18, 9), 1.4f),
    };

    private static Shape[] DrawGather() => new Shape[] // pick
    {
        p => Seg(p, new Vector2(6, 26), new Vector2(22, 10), 1.6f),
        p => Seg(p, new Vector2(14, 8), new Vector2(26, 8), 1.5f),
        p => Seg(p, new Vector2(14, 8), new Vector2(18, 4), 1.2f),
        p => Seg(p, new Vector2(26, 8), new Vector2(26, 20), 1.5f),
    };

    private static Shape[] DrawBuild() => new Shape[] // hammer
    {
        p => Seg(p, new Vector2(6, 26), new Vector2(20, 12), 1.6f),
        p => Seg(p, new Vector2(15, 7), new Vector2(26, 18), 3.4f),
    };

    private static Shape[] DrawTarget() => new Shape[] // crosshair
    {
        p => Mathf.Abs(Vector2.Distance(p, new Vector2(16, 16)) - 9f) - 1.3f,
        p => Seg(p, new Vector2(16, 2), new Vector2(16, 10), 1.4f),
        p => Seg(p, new Vector2(16, 22), new Vector2(16, 30), 1.4f),
        p => Seg(p, new Vector2(2, 16), new Vector2(10, 16), 1.4f),
        p => Seg(p, new Vector2(22, 16), new Vector2(30, 16), 1.4f),
    };
}
