using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public enum FormationType
{
    Line,
    Box,
    None,
    Battle, // appended: the field serialises as an int
    Flank
}

public class SelectionManager : MonoBehaviour
{
    private static SelectionManager instance;
    public static SelectionManager Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<SelectionManager>();
            return instance;
        }
        private set => instance = value;
    }

    public LayerMask clickableLayers = ~0;
    public string playerTeam = "Player1";

    [Header("Formations (Master Spec Section 22)")]
    public FormationType currentFormation = FormationType.Line;

    private List<Unit> selectedUnits = new List<Unit>();
    public IReadOnlyList<Unit> SelectedUnits => selectedUnits;
    /// <summary>Bumped on every selection change; group → group reuses the same list, so identity alone misses it.</summary>
    public int SelectionVersion { get; private set; }

    public Building SelectedBuilding { get; private set; }
    public ResourceNode SelectedResourceNode { get; private set; }
    public Unit SelectedEnemyUnit { get; private set; }
    public ArithmeticObelisk SelectedObelisk { get; private set; }

    private Vector2 dragStartPos;
    private bool isDragging;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    private void Start()
    {
        if (RTSNetworkManager.Instance != null)
        {
            playerTeam = RTSNetworkManager.Instance.localPlayerId;
        }
    }

    /// <summary>Plan 8.10: a focused text field owns the keyboard; world hotkeys and camera keys stay off.</summary>
    public static bool IsTypingInField
    {
        get
        {
            if (CommandBindingsPanel.IsOpen || NotificationCenter.IsOpen) return true;
            var go = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            return go != null && go.TryGetComponent(out TMPro.TMP_InputField field) && field.isFocused;
        }
    }

    private void Update()
    {
        if (selectedUnits.RemoveAll(u => u == null || u.IsDead) > 0) SelectionVersion++;
        if (SelectedEnemyUnit != null && IsHiddenEnemy(SelectedEnemyUnit)) SelectedEnemyUnit = null;
        if (SelectedBuilding != null && IsHiddenEnemy(SelectedBuilding)) SelectedBuilding = null;
        if (EscMenuUI.IsOpen) return;
        if (!IsTypingInField)
        {
            HandleControlGroups();
            HandleSelectArmy();
            if (HandleAttackMove()) return;
        }
        HandleSelectionInput();
        HandleCommandInput();
    }

    private bool attackMoveArmed;
    public static bool AttackMoveArmed => instance != null && instance.attackMoveArmed;
    private float aKeyDownTime = -1f;
    // A is also WASD camera-left: only a short tap arms attack-move, holding A just pans.
    private const float AttackMoveTapSeconds = 0.25f;

    /// <summary>Plan 8.6: tapping A arms attack-move for own units, the next left click issues it; right click or Esc cancels.</summary>
    private bool HandleAttackMove()
    {
        var kb = Keyboard.current;
        if (!attackMoveArmed)
        {
            if (kb == null) return false;
            if (kb.aKey.wasPressedThisFrame) aKeyDownTime = Time.unscaledTime;
            if (!kb.aKey.wasReleasedThisFrame) return false;
            bool tap = aKeyDownTime >= 0f && Time.unscaledTime - aKeyDownTime <= AttackMoveTapSeconds;
            aKeyDownTime = -1f;
            if (!tap || kb.ctrlKey.isPressed || selectedUnits.Count == 0) return false;
            if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing) return false;
            if (AoEHUDManager.OperationTargeting) return false;
            attackMoveArmed = true;
            isDragging = false;
            return true;
        }

        if (selectedUnits.Count == 0 || Mouse.current == null || (kb != null && kb.escapeKey.wasPressedThisFrame)
            || Mouse.current.rightButton.wasReleasedThisFrame)
        {
            attackMoveArmed = false;
            return true;
        }
        if (!Mouse.current.leftButton.wasReleasedThisFrame) return true;
        if (DebugCheatManager.BlocksPointer || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())) return true;

        attackMoveArmed = false;
        Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
        if (PickGround(ray, out RaycastHit hit, 1000f))
        {
            OrderQueue.Cancel(selectedUnits);
            if (kb != null && kb.shiftKey.isPressed) StartPatrol(hit.point);
            else IssueFormationMove(hit.point, true);
        }
        return true;
    }

    public static string FormationLabel(FormationType f) => f switch
    {
        FormationType.Line => "Line (single rank)",
        FormationType.Box => "Box (square)",
        FormationType.Battle => "Battle (cavalry, spears, ranged, siege)",
        FormationType.Flank => "Flank (spear centre, cavalry wings)",
        _ => f.ToString()
    };

    /// <summary>HUD button / hotkey: remembers the formation and re-forms the selection where it stands.</summary>
    public void SetFormation(FormationType formation)
    {
        currentFormation = formation;
        if (AoEHUDManager.Instance != null)
        {
            AoEHUDManager.Instance.ShowStatusMessage(UiText.Format("feedback.formation", UiText.Translate(FormationLabel(formation))));
            if (AoEHUDManager.Instance.combatStatsText != null)
                AoEHUDManager.Instance.combatStatsText.text = UiText.Format("group.formation", selectedUnits.Count, UiText.Translate(formation.ToString()));
        }
        RealignSelectedUnitsInFormation();
    }

    /// <summary>
    /// Commands all currently selected units to reposition into the current formation
    /// around their current group center, even when standing still.
    /// </summary>
    public void RealignSelectedUnitsInFormation()
    {
        if (selectedUnits == null || selectedUnits.Count <= 1 || currentFormation == FormationType.None)
            return;

        var live = selectedUnits.FindAll(u => u != null && !u.IsDead);
        if (live.Count <= 1) return;
        Vector3 groupCenter = MedianOf(live.ConvertAll(u => u.transform.position));

        // Facing direction: use camera forward projected on XZ plane or forward
        Vector3 facingDir = Vector3.forward;
        if (Camera.main != null)
        {
            facingDir = Camera.main.transform.forward;
            facingDir.y = 0;
            if (facingDir.sqrMagnitude > 0.001f) facingDir.Normalize();
            else facingDir = Vector3.forward;
        }

        if (NetworkedActionRequest.Instance != null)
            NetworkedActionRequest.Instance.RequestGroupMoveAuthoritative(playerTeam, selectedUnits, groupCenter, currentFormation, false, facingDir);

        if (WorldClickFeedback.Instance != null)
        {
            WorldClickFeedback.Instance.PlayMovePing(groupCenter);
        }
    }

    private void HandleSelectionInput()
    {
        if (Mouse.current == null) return;
        if ((BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing) || AoEHUDManager.OperationTargeting)
        {
            isDragging = false;
            return;
        }

        // Prevent world raycasts and drag box when clicking over UI
        if (DebugCheatManager.BlocksPointer || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
        {
            if (Mouse.current.leftButton.wasReleasedThisFrame)
            {
                isDragging = false;
            }
            return;
        }

        Vector2 mousePos = Mouse.current.position.ReadValue();

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            dragStartPos = mousePos;
            isDragging = true;
        }

        if (Mouse.current.leftButton.wasReleasedThisFrame)
        {
            if (isDragging && !RTSCameraController.IsDraggingMap)
            {
                bool additive = Keyboard.current != null && Keyboard.current.shiftKey.isPressed && selectedUnits.Count > 0;
                var previous = additive ? new List<Unit>(selectedUnits) : null;
                bool isClick = Vector2.Distance(dragStartPos, mousePos) <= 20f;
                if (isClick) SelectUnderCursor();
                else SelectInDragBox();

                if (additive) MergeAdditive(previous, isClick);
                else if (isClick) HandleDoubleClick();
            }
            isDragging = false;
        }
    }

    private const float DoubleTapSeconds = 0.4f;
    private Unit lastClickedUnit;
    private float lastClickTime;

    /// <summary>Shift: keep the previous units; a click on one already in the selection removes it. Shift on a building/enemy replaces.</summary>
    private void MergeAdditive(List<Unit> previous, bool toggle)
    {
        if (SelectedBuilding != null || SelectedResourceNode != null || SelectedEnemyUnit != null || SelectedObelisk != null) return;
        var added = new List<Unit>(selectedUnits);
        selectedUnits.Clear();
        selectedUnits.AddRange(previous);
        foreach (var u in added)
        {
            if (toggle && selectedUnits.Remove(u)) continue;
            if (!selectedUnits.Contains(u)) selectedUnits.Add(u);
        }
    }

    private void HandleDoubleClick()
    {
        Unit clicked = selectedUnits.Count == 1 ? selectedUnits[0] : null;
        bool isDouble = clicked != null && clicked == lastClickedUnit && Time.unscaledTime - lastClickTime < DoubleTapSeconds;
        lastClickedUnit = isDouble ? null : clicked;
        lastClickTime = Time.unscaledTime;
        if (!isDouble) return;

        var screen = new Rect(0, 0, Screen.width, Screen.height);
        foreach (var u in FindObjectsByType<Unit>())
        {
            if (u == null || u == clicked || u.IsDead || u.teamId != playerTeam || u.unitType != clicked.unitType) continue;
            Vector3 sp = Camera.main.WorldToScreenPoint(u.transform.position);
            if (sp.z > 0 && screen.Contains(sp)) selectedUnits.Add(u);
        }
        SelectionVersion++;
    }

    /// <summary>Ctrl+A (rebindable letter) selects every living soldier of the player (workers stay out of the group).</summary>
    private void HandleSelectArmy()
    {
        var kb = Keyboard.current;
        if (kb == null || !kb.ctrlKey.isPressed || !kb[GameSettings.ArmyKey].wasPressedThisFrame) return;
        var army = new List<Unit>();
        foreach (var u in FindObjectsByType<Unit>())
            if (u != null && !u.IsDead && u.teamId == playerTeam && !(u is WorkerUnit)) army.Add(u);
        if (army.Count > 0) SelectUnits(army);
    }

    private readonly List<Unit>[] controlGroups = new List<Unit>[10];
    private int lastGroupKey = -1;
    private float lastGroupTime;

    /// <summary>Ctrl+1..9 stores the selected units; 1..9 recalls the group's alive units; a second press focuses the camera.</summary>
    private void HandleControlGroups()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        for (int i = 1; i <= 9; i++)
        {
            if (!kb[Key.Digit1 + (i - 1)].wasPressedThisFrame) continue;

            if (kb.ctrlKey.isPressed)
            {
                controlGroups[i] = new List<Unit>(selectedUnits);
                if (AoEHUDManager.Instance != null) AoEHUDManager.Instance.ShowStatusMessage($"Group {i}: {selectedUnits.Count} units");
                return;
            }

            var group = controlGroups[i];
            if (group == null) return;
            group.RemoveAll(u => u == null || u.IsDead);
            if (group.Count == 0) return;

            DeselectAll();
            selectedUnits.AddRange(group);

            bool doubleTap = lastGroupKey == i && Time.unscaledTime - lastGroupTime < DoubleTapSeconds;
            lastGroupKey = i;
            lastGroupTime = Time.unscaledTime;
            if (doubleTap && RTSCameraController.Instance != null)
            {
                Vector3 center = Vector3.zero;
                foreach (var u in group) center += u.transform.position;
                RTSCameraController.Instance.FocusOnPosition(center / group.Count, true);
            }
            return;
        }
    }

    public void SelectUnits(IEnumerable<Unit> units)
    {
        DeselectAll();
        foreach (var u in units) if (u != null && u.teamId == playerTeam && !u.IsDead) selectedUnits.Add(u);
        if (selectedUnits.Count > 0 && WorldClickFeedback.Instance != null) { WorldClickFeedback.Instance.PlaySelectSound(); WorldClickFeedback.Instance.PlaySelectVoice(); }
    }

    public void SelectEntity(GameObject go)
    {
        DeselectAll();
        if (go == null) return;
        Unit u = go.GetComponentInParent<Unit>();
        if (u != null)
        {
            if (u.teamId == playerTeam)
            {
                selectedUnits.Add(u);
            }
            else
            {
                SelectedEnemyUnit = u;
            }
            if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
            if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectVoice();
            return;
        }

        Building b = go.GetComponentInParent<Building>();
        if (b != null)
        {
            SelectedBuilding = b;
            if (WorldClickFeedback.Instance != null) { WorldClickFeedback.Instance.PlaySelectSound(); WorldClickFeedback.Instance.PlayBuildingSelect(b); }
            return;
        }

        ResourceNode r = go.GetComponentInParent<ResourceNode>();
        if (r != null)
        {
            SelectedResourceNode = r;
            if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
            return;
        }

        ArithmeticObelisk o = go.GetComponentInParent<ArithmeticObelisk>();
        if (o != null)
        {
            SelectedObelisk = o;
            if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
            return;
        }
    }

    // Fog hides renderers but keeps colliders, so undrawn enemies are dropped before the nearest candidate is chosen.
    private static RaycastHit[] PickHits = new RaycastHit[16];
    private static readonly Comparer<RaycastHit> ByDistance = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));
    private static readonly Dictionary<Mesh, (Vector3[] v, int[] t)> PickMeshes = new Dictionary<Mesh, (Vector3[], int[])>();

    /// <summary>
    /// The one click pick (ray, or the forgiving spherecast with <paramref name="radius"/>). A building's body is a
    /// footprint box as tall as its model: it counts only where the ray crosses a drawn model triangle, ranked by that
    /// triangle's distance, and only on the lower half of the model's on-screen height (midline included). The upper
    /// half means "the ground there": the hit becomes the terrain/bridge-deck point under the cursor, never the next
    /// building or unit behind. With <paramref name="viewerTeam"/>, enemies that team cannot see or remember are skipped.
    /// </summary>
    public static bool PickRaycast(Ray ray, out RaycastHit hit, float maxDistance, int mask = Physics.DefaultRaycastLayers,
        string viewerTeam = null, float radius = 0f) => Pick(ray, out hit, maxDistance, mask, viewerTeam, radius, out _);

    /// <param name="roofToGround">The pick landed on a building's upper half and was turned into ground.</param>
    private static bool Pick(Ray ray, out RaycastHit hit, float maxDistance, int mask, string viewerTeam, float radius, out bool roofToGround)
    {
        roofToGround = false;
        int n = Query(ray, radius, maxDistance, mask);
        hit = default;
        Building best = null;
        float bestT = float.MaxValue;
        for (int i = 0; i < n && PickHits[i].distance < bestT; i++)
        {
            var h = PickHits[i];
            if (viewerTeam != null && IsUndrawnEnemy(h.collider, viewerTeam)) continue;
            float t = h.distance;
            if (h.collider.TryGetComponent(out Building b) && (!ModelDistance(b, ray, ref t) || t > maxDistance)) continue;
            if (t >= bestT) continue;
            hit = h;
            best = b;
            bestT = t;
        }
        if (bestT == float.MaxValue) return false;
        if (best != null)
        {
            if (roofToGround = UpperHalf(best, ray.GetPoint(bestT))) return PickGround(ray, out hit, maxDistance);
            hit.point = ray.GetPoint(bestT);
        }
        else if (!IsEntity(hit.collider)) hit.point = OnDeck(ray, hit.point);
        return true;
    }

    /// <summary>The terrain or bridge-deck point under the cursor, ignoring every unit, building and resource.</summary>
    public static bool PickGround(Ray ray, out RaycastHit hit, float maxDistance)
    {
        int n = Query(ray, 0f, maxDistance, Physics.DefaultRaycastLayers);
        for (int i = 0; i < n; i++)
        {
            if (IsEntity(PickHits[i].collider)) continue;
            hit = PickHits[i];
            hit.point = OnDeck(ray, hit.point);
            return true;
        }
        hit = default;
        return false;
    }

    // Grows the buffer instead of trusting a truncated candidate set; steady state allocates nothing.
    private static int Query(Ray ray, float radius, float maxDistance, int mask)
    {
        int n;
        while ((n = radius > 0f
                   ? Physics.SphereCastNonAlloc(ray, radius, PickHits, maxDistance, mask, QueryTriggerInteraction.Ignore)
                   : Physics.RaycastNonAlloc(ray, PickHits, maxDistance, mask, QueryTriggerInteraction.Ignore)) == PickHits.Length)
            PickHits = new RaycastHit[PickHits.Length * 2];
        System.Array.Sort(PickHits, 0, n, ByDistance);
        return n;
    }

    private static bool IsEntity(Collider c) => c.GetComponentInParent<Unit>() != null || c.GetComponentInParent<Building>() != null
        || c.GetComponentInParent<ResourceNode>() != null || c.GetComponentInParent<ArithmeticObelisk>() != null;

    // Bridge models keep no collider, so the ray reaches the river bed; walk back up it to the first point on a deck.
    // ponytail: 0.2 m march over the last 8 m of rise, per click only; a deck collider if bridges get stacked.
    private static Vector3 OnDeck(Ray ray, Vector3 ground)
    {
        if (BridgeCrossing.ActiveBridges.Count == 0 || ray.direction.y > -0.05f) return ground;
        float end = Vector3.Distance(ray.origin, ground), start = Mathf.Max(0f, end - 8f / -ray.direction.y);
        for (float t = start; t < end; t += 0.2f)
        {
            Vector3 p = ray.GetPoint(t);
            if (BridgeCrossing.TryGetBridgeSurfaceY(p, out float y) && p.y <= y) return new Vector3(p.x, y, p.z);
        }
        return ground;
    }

    /// <summary>
    /// True when <paramref name="point"/> (on the cursor ray) sits above the midline of the building's projected
    /// structural height. The body box carries the model's measured height (WorldDecorator.FitToFootprint, before
    /// flags, smoke or decor), so effects and hit tweens never move the line; it is not clipped to the viewport.
    /// </summary>
    private static bool UpperHalf(Building b, Vector3 point)
    {
        var cam = Camera.main;
        if (cam == null || !b.TryGetComponent(out BoxCollider box)) return false;
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            var corner = box.center + Vector3.Scale(box.size * 0.5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            float y = cam.WorldToScreenPoint(box.transform.TransformPoint(corner)).y;
            lo = Mathf.Min(lo, y);
            hi = Mathf.Max(hi, y);
        }
        return cam.WorldToScreenPoint(point).y > (lo + hi) * 0.5f;
    }

    // Nearest drawn-model triangle along the ray. An out-of-sight enemy keeps its last-seen stage (BuildingStageView),
    // so its live mesh is the remembered shape; a building destroyed unseen leaves only a collider-less ghost.
    private static bool ModelDistance(Building b, Ray ray, ref float distance)
    {
        var visual = b.transform.Find("VisualRoot");
        if (visual == null) return true;
        bool tested = false;
        float nearest = float.MaxValue;
        foreach (var mf in visual.GetComponentsInChildren<MeshFilter>())
        {
            Mesh mesh = mf.sharedMesh;
            if (mesh == null || mf.name.StartsWith("Decal_")) continue;
            if (!PickMeshes.TryGetValue(mesh, out var data))
            {
                if (!mesh.isReadable) return true; // no triangle access: keep the box
                PickMeshes[mesh] = data = (mesh.vertices, mesh.triangles);
            }
            tested = true;
            var m = mf.transform.worldToLocalMatrix;
            Vector3 o = m.MultiplyPoint3x4(ray.origin), d = m.MultiplyVector(ray.direction); // affine: t stays world distance
            for (int t = 0; t + 2 < data.t.Length; t += 3)
                if (RayTriangle(o, d, data.v[data.t[t]], data.v[data.t[t + 1]], data.v[data.t[t + 2]], out float hitT) && hitT < nearest)
                    nearest = hitT;
        }
        if (!tested) return true;
        if (nearest == float.MaxValue) return false;
        distance = nearest;
        return true;
    }

    // Möller–Trumbore, both faces.
    private static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
    {
        t = 0f;
        Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
        float det = Vector3.Dot(e1, p);
        if (Mathf.Abs(det) < 1e-8f) return false;
        float inv = 1f / det;
        Vector3 s = o - a;
        float u = Vector3.Dot(s, p) * inv;
        if (u < 0f || u > 1f) return false;
        Vector3 q = Vector3.Cross(s, e1);
        float v = Vector3.Dot(d, q) * inv;
        t = Vector3.Dot(e2, q) * inv;
        return v >= 0f && u + v <= 1f && t > 0f;
    }

    /// <summary>An enemy <paramref name="team"/> neither sees nor remembers: fog draws nothing there.</summary>
    private static bool IsUndrawnEnemy(Component c, string team)
    {
        var building = c.GetComponentInParent<Building>();
        string owner = c.GetComponentInParent<Unit>()?.teamId ?? building?.teamId;
        if (owner == null || owner == team) return false;
        if (building != null ? VisibilityService.IsBuildingVisible(team, building) : VisibilityService.IsEnemyVisible(team, c.transform.position)) return false;
        return building == null || FogOfWarManager.Instance == null
            || !FogOfWarManager.Instance.LastSeenBuildings(team).ContainsKey(building.buildingId);
    }

    /// <param name="rememberedTargetable">Right-click orders may target an enemy building the player has already seen
    /// (last-seen memory under explored fog); selection may not, or the info panel would show its live state.</param>
    private bool IsHiddenEnemy(Component c, bool rememberedTargetable = false)
    {
        if (rememberedTargetable) return IsUndrawnEnemy(c, playerTeam);
        var building = c.GetComponentInParent<Building>();
        string team = c.GetComponentInParent<Unit>()?.teamId ?? building?.teamId;
        return team != null && team != playerTeam
            && !(building != null ? VisibilityService.IsBuildingVisible(playerTeam, building) : VisibilityService.IsEnemyVisible(playerTeam, c.transform.position));
    }

    private void SelectUnderCursor()
    {
        DeselectAll();
        if (Mouse.current == null) return;

        Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
        float far = Camera.main.farClipPlane;
        // Forgiving 0.65 m spherecast only when the ray itself picked no entity; it obeys the same half-building rule.
        if (!(PickRaycast(ray, out RaycastHit hit, far, clickableLayers, playerTeam) && IsEntity(hit.collider))
            && !(PickRaycast(ray, out hit, far, clickableLayers, playerTeam, 0.65f) && IsEntity(hit.collider))) return;
        if (IsHiddenEnemy(hit.collider)) return;

        Unit unit = hit.collider.GetComponentInParent<Unit>();
        if (unit != null)
        {
            if (unit.teamId == playerTeam) selectedUnits.Add(unit);
            else SelectedEnemyUnit = unit;
        }
        else if (hit.collider.GetComponentInParent<Building>() is Building building) SelectedBuilding = building;
        else if (hit.collider.GetComponentInParent<ResourceNode>() is ResourceNode resNode) SelectedResourceNode = resNode;
        else SelectedObelisk = hit.collider.GetComponentInParent<ArithmeticObelisk>();
        if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
        if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectVoice();
        if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayBuildingSelect(SelectedBuilding);
    }

    private void SelectInDragBox()
    {
        if (Mouse.current == null) return;

        DeselectAll();
        Unit[] allUnits = FindObjectsByType<Unit>();
        Vector2 mousePos = Mouse.current.position.ReadValue();
        Rect screenRect = GetScreenRect(dragStartPos, mousePos);

        foreach (var u in allUnits)
        {
            if (u != null && u.teamId == playerTeam && !u.IsDead)
            {
                Vector3 screenPos = Camera.main.WorldToScreenPoint(u.transform.position);
                if (screenPos.z > 0 && screenRect.Contains(new Vector2(screenPos.x, screenPos.y)))
                {
                    selectedUnits.Add(u);
                }
            }
        }
        if (selectedUnits.Count > 0 && WorldClickFeedback.Instance != null)
        {
            WorldClickFeedback.Instance.PlaySelectSound();
            WorldClickFeedback.Instance.PlaySelectVoice();
        }
        Debug.Log($"[SelectionManager] Selected {selectedUnits.Count} units via drag box.");
    }

    private Vector2 rightClickStartPos;

    // NAV-03b: right-drag with a group selected draws the front line instead of panning the camera.
    private bool frontDrag;
    private Vector3 frontFrom, frontTo, frontAnchor, frontFacing;
    private int frontFiles;
    private List<(Unit unit, Vector3 pos)> frontPreview;

    public static bool RightDragShapesFront => instance != null && instance.CanShapeFront();

    // Owner decision 2026-10-29: right-drag no longer draws a front line; it only pans the camera.
    private bool CanShapeFront() => false;

    /// <summary>A right-drag ground line is the front: anchor at its middle, one file per 1.6 m, facing away from the group.</summary>
    public static int FrontFromDrag(Vector3 from, Vector3 to, Vector3 groupCentre, int members, out Vector3 anchor, out Vector3 facing)
    {
        Vector3 line = to - from;
        line.y = 0f;
        anchor = (from + to) * 0.5f;
        facing = Vector3.Cross(line, Vector3.up).normalized;
        if (Vector3.Dot(facing, anchor - groupCentre) < 0f) facing = -facing;
        return Mathf.Clamp(Mathf.RoundToInt(line.magnitude / FormationSpacing) + 1, 1, Mathf.Max(1, members));
    }

    /// <summary>True when the release issued the dragged front; short right clicks fall through to the usual order.</summary>
    private bool HandleFrontDrag()
    {
        var mouse = Mouse.current;
        if (mouse.rightButton.wasPressedThisFrame)
        {
            frontPreview = null;
            frontDrag = false;
            if (CanShapeFront() && PickGround(Camera.main.ScreenPointToRay(mouse.position.ReadValue()), out RaycastHit hit, 1000f))
            {
                frontDrag = true;
                frontFrom = frontTo = hit.point;
            }
            return false;
        }
        if (!frontDrag) return false;
        bool released = mouse.rightButton.wasReleasedThisFrame;
        if ((!released && !mouse.rightButton.isPressed) || selectedUnits.Count < 2 || (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame))
        {
            frontDrag = false;
            frontPreview = null;
            return false;
        }
        Vector2 at = mouse.position.ReadValue();
        if (Vector2.Distance(rightClickStartPos, at) <= 16f) frontPreview = null;
        else if (PickGround(Camera.main.ScreenPointToRay(at), out RaycastHit hit, 1000f) && (frontPreview == null || (hit.point - frontTo).sqrMagnitude > 0.04f))
        {
            frontTo = hit.point;
            Vector3 centre = Vector3.zero;
            foreach (var u in selectedUnits) centre += u.transform.position;
            frontFiles = FrontFromDrag(frontFrom, frontTo, centre / selectedUnits.Count, selectedUnits.Count, out frontAnchor, out frontFacing);
            frontPreview = PlanGroupMove(selectedUnits, currentFormation, frontAnchor, frontFacing, out _, frontFiles);
        }
        if (!released) return false;
        frontDrag = false;
        if (frontPreview == null) return false;
        frontPreview = null;
        if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayMovePing(frontAnchor);
        if (NetworkedActionRequest.Instance != null)
            NetworkedActionRequest.Instance.RequestGroupMoveAuthoritative(playerTeam, selectedUnits, frontAnchor, currentFormation, false, frontFacing, frontFiles);
        return true;
    }

    private void HandleCommandInput()
    {
        if (Mouse.current == null) return;
        if (HandleFrontDrag()) return;
        if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing) return;
        if (AoEHUDManager.OperationTargeting) return;

        if (DebugCheatManager.BlocksPointer || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
        {
            return;
        }

        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            rightClickStartPos = Mouse.current.position.ReadValue();
        }

        var rallyBuilding = SelectedBuilding;
        if (Mouse.current.rightButton.wasReleasedThisFrame && selectedUnits.Count == 0 && rallyBuilding != null
            && rallyBuilding.teamId == playerTeam && !rallyBuilding.IsUnderConstruction && rallyBuilding.ProducedUnit != null)
        {
            if (RTSCameraController.IsDraggingMap) return;
            Vector2 mousePos = Mouse.current.position.ReadValue();
            if (Vector2.Distance(rightClickStartPos, mousePos) > 16f) return;

            Ray ray = Camera.main.ScreenPointToRay(mousePos);
            if (!PickGround(ray, out RaycastHit rallyHit, 1000f)) return;
            Vector3 point = rallyHit.point;

            if (NetworkedActionRequest.Instance != null) NetworkedActionRequest.Instance.RequestSetRallyAuthoritative(playerTeam, rallyBuilding.buildingId, point);
            else { rallyBuilding.RallyPoint = point; rallyBuilding.HasRallyPoint = true; }
            if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayMovePing(point);
            return;
        }

        if (Mouse.current.rightButton.wasReleasedThisFrame && selectedUnits.Count > 0)
        {
            if (RTSCameraController.IsDraggingMap) return;

            Vector2 mousePos = Mouse.current.position.ReadValue();
            if (Vector2.Distance(rightClickStartPos, mousePos) > 16f) return;

            Ray ray = Camera.main.ScreenPointToRay(mousePos);
            bool hasHit = Pick(ray, out RaycastHit hit, 1000f, Physics.DefaultRaycastLayers, playerTeam, 0f, out bool roofToGround);
            if (!PickGround(ray, out RaycastHit groundHit, 1000f)) return;
            Vector3 groundHitPos = groundHit.point;
            bool queueing = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
            if (!queueing) OrderQueue.Cancel(selectedUnits);

            if (hasHit && !IsHiddenEnemy(hit.collider, rememberedTargetable: true))
            {
                // Check if clicked enemy unit
                Unit enemyUnit = hit.collider.GetComponentInParent<Unit>();
                if (enemyUnit != null && enemyUnit.teamId != playerTeam)
                {
                    if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayAttackPing(enemyUnit.transform.position);
                    foreach (var u in selectedUnits)
                    {
                        if (u != null)
                        {
                            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                string myId = !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name;
                                string enemyId = !string.IsNullOrEmpty(enemyUnit.unitId) ? enemyUnit.unitId : enemyUnit.name;
                                NetworkedActionRequest.Instance.RequestAttackUnitAuthoritative(playerTeam, myId, enemyId);
                            }
                            u.Attack(enemyUnit);
                        }
                    }
                    return;
                }

                // Check if clicked resource node
                ResourceNode resNode = hit.collider.GetComponentInParent<ResourceNode>();
                if (resNode != null && resNode.UsableBy(playerTeam))   // an enemy farm falls through to the building attack below
                {
                    if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayGatherPing(resNode.transform.position);
                    foreach (var u in selectedUnits)
                    {
                        if (u is WorkerUnit worker)
                        {
                            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                string myId = !string.IsNullOrEmpty(worker.unitId) ? worker.unitId : worker.name;
                                NetworkedActionRequest.Instance.RequestGatherAuthoritative(playerTeam, myId, resNode.name);
                            }
                            worker.CommandGather(resNode);
                        }
                    }
                    return;
                }

                // Check if clicked Arithmetic Obelisk
                ArithmeticObelisk obelisk = hit.collider.GetComponentInParent<ArithmeticObelisk>();
                if (obelisk != null)
                {
                    if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayObeliskPing(obelisk.transform.position);
                    foreach (var u in selectedUnits)
                    {
                        if (u is WorkerUnit worker)
                        {
                            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                string myId = !string.IsNullOrEmpty(worker.unitId) ? worker.unitId : worker.name;
                                NetworkedActionRequest.Instance.RequestHarvestObeliskAuthoritative(playerTeam, myId, obelisk.name);
                            }
                            worker.CommandHarvestObelisk(obelisk);
                        }
                        else if (u != null)
                        {
                            Vector3 boundaryPoint = hit.collider.ClosestPoint(u.transform.position);
                            Vector3 stopPos = Vector3.MoveTowards(boundaryPoint, u.transform.position, 0.8f);
                            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                string myId = !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name;
                                NetworkedActionRequest.Instance.RequestMoveAuthoritative(playerTeam, myId, stopPos);
                            }
                            u.MoveTo(stopPos);
                        }
                    }
                    return;
                }

                // Check if clicked building (Friendly or Hostile)
                Building targetBuilding = hit.collider.GetComponentInParent<Building>();
                if (targetBuilding != null)
                {
                    if (targetBuilding.teamId != playerTeam)
                    {
                        if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayAttackPing(targetBuilding.transform.position);
                        // Hostile building → attack it
                        foreach (var u in selectedUnits)
                        {
                            if (u != null && !u.IsDead)
                            {
                                if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                                {
                                    string myId = !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name;
                                    NetworkedActionRequest.Instance.RequestAttackBuildingAuthoritative(playerTeam, myId, targetBuilding.buildingId);
                                }
                                u.AttackBuilding(targetBuilding);
                            }
                        }
                    }
                    else
                    {
                        if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayMovePing(targetBuilding.transform.position);
                        // Friendly building
                        foreach (var u in selectedUnits)
                        {
                            if (targetBuilding.IsUnderConstruction && u is WorkerUnit helper)
                            {
                                if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                                {
                                    string myId = !string.IsNullOrEmpty(helper.unitId) ? helper.unitId : helper.name;
                                    NetworkedActionRequest.Instance.RequestHelpBuildAuthoritative(playerTeam, myId, targetBuilding.buildingId);
                                }
                                else
                                {
                                    helper.CommandHelpBuild(targetBuilding);
                                }
                            }
                            else if (targetBuilding is TownCenter && u is WorkerUnit worker && worker.carriedAmount > 0)
                            {
                                if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                                {
                                    string myId = !string.IsNullOrEmpty(worker.unitId) ? worker.unitId : worker.name;
                                    NetworkedActionRequest.Instance.RequestDropOffAuthoritative(playerTeam, myId);
                                }
                                worker.CommandDropOff();
                            }
                            else if (targetBuilding is GarrisonBuilding shelter && u != null && u.unitType != UnitType.Siege
                                && Keyboard.current != null && Keyboard.current.ctrlKey.isPressed) // plain right-click just walks up; Ctrl shelters
                            {
                                if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                                    NetworkedActionRequest.Instance.RequestGarrisonAuthoritative(playerTeam, !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name, shelter.buildingId);
                                else
                                    shelter.CommandGarrison(u);
                            }
                            else
                            {
                                if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                                {
                                    string idToSend = !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name;
                                    NetworkedActionRequest.Instance.RequestMoveAuthoritative(playerTeam, idToSend, groundHitPos);
                                }

                                if (u is WorkerUnit w)
                                {
                                    w.PlayerMoveCommand(groundHitPos);
                                }
                                else if (u != null)
                                {
                                    u.MoveTo(groundHitPos);
                                }
                            }
                        }
                    }
                    return;
                }
            }

            Vector3 clickCenter = groundHitPos;

            // Proximity snap check: If user clicked ground very close to a ResourceNode or Obelisk (within 1.8m).
            // A click on a building's upper half is an explicit ground order and never snaps.
            Collider[] nearbyObjs = roofToGround ? System.Array.Empty<Collider>() : Physics.OverlapSphere(clickCenter, 1.8f);
            foreach (var c in nearbyObjs)
            {
                ResourceNode nearbyRes = c.GetComponentInParent<ResourceNode>();
                if (nearbyRes != null && !nearbyRes.IsDepleted)
                {
                    if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayGatherPing(nearbyRes.transform.position);
                    foreach (var u in selectedUnits)
                    {
                        if (u is WorkerUnit worker)
                        {
                            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                string myId = !string.IsNullOrEmpty(worker.unitId) ? worker.unitId : worker.name;
                                NetworkedActionRequest.Instance.RequestGatherAuthoritative(playerTeam, myId, nearbyRes.name);
                            }
                            worker.CommandGather(nearbyRes);
                        }
                    }
                    return;
                }

                ArithmeticObelisk nearbyObelisk = c.GetComponentInParent<ArithmeticObelisk>();
                if (nearbyObelisk != null)
                {
                    if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayObeliskPing(nearbyObelisk.transform.position);
                    foreach (var u in selectedUnits)
                    {
                        if (u is WorkerUnit worker)
                        {
                            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
                            {
                                string myId = !string.IsNullOrEmpty(worker.unitId) ? worker.unitId : worker.name;
                                NetworkedActionRequest.Instance.RequestHarvestObeliskAuthoritative(playerTeam, myId, nearbyObelisk.name);
                            }
                            worker.CommandHarvestObelisk(nearbyObelisk);
                        }
                    }
                    return;
                }
            }

            // Otherwise move to ground position in formation (Section 22); Shift chains it after the current leg.
            if (queueing)
            {
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayMovePing(groundHitPos);
                OrderQueue.Enqueue(selectedUnits, groundHitPos);
            }
            else IssueFormationMove(groundHitPos, false);
        }
    }

    private void StartPatrol(Vector3 to)
    {
        Vector3 from = Vector3.zero;
        int n = 0;
        foreach (var u in selectedUnits) if (u != null && !u.IsDead) { from += u.transform.position; n++; }
        if (n == 0) return;
        if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayMovePing(to);
        OrderQueue.Patrol(selectedUnits, from / n, to);
    }

    /// <summary>One leg of a queued order for <paramref name="units"/> (not necessarily the selection).</summary>
    public void IssueMoveFor(List<Unit> units, Vector3 targetPos, bool attackMove)
    {
        if (NetworkedActionRequest.Instance != null)
            NetworkedActionRequest.Instance.RequestGroupMoveAuthoritative(playerTeam, units, targetPos, currentFormation, attackMove);
    }

    /// <summary>Formation move (Section 22); attackMove engages enemies met on the way (plan 8.6, workers just move).</summary>
    private void IssueFormationMove(Vector3 targetPos, bool attackMove)
    {
        if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayMovePing(targetPos);
        if (NetworkedActionRequest.Instance != null)
            NetworkedActionRequest.Instance.RequestGroupMoveAuthoritative(playerTeam, selectedUnits, targetPos, currentFormation, attackMove);
    }

    /// <summary>
    /// NAV-01: the one group-move planner for manual, bot and AI orders. Formation slots, each claimed on a distinct
    /// walkable tile in the anchor's region, and the group's slowest speed (none for a lone unit). Facing defaults to
    /// the group centre → anchor direction.
    /// </summary>
    public static List<(Unit unit, Vector3 pos)> PlanGroupMove(List<Unit> units, FormationType formation, Vector3 anchor, Vector3 facing, out float? groupSpeed,
        int files = 0)
    {
        var live = units.FindAll(u => u != null && !u.IsDead);
        groupSpeed = null;
        foreach (var u in live)
            if (live.Count > 1) groupSpeed = Mathf.Min(groupSpeed ?? float.MaxValue, u.moveSpeed);
        // Box when None so several units never share one coordinate.
        if (live.Count > 1 && formation == FormationType.None) formation = FormationType.Box;
        if (live.Count > 0 && facing.sqrMagnitude <= 0.001f) facing = anchor - MedianOf(live.ConvertAll(u => u.transform.position));
        facing.y = 0;

        var claimedTiles = new HashSet<Vector2Int>();
        var claimedAt = new List<Vector3>(units.Count);
        int region = WalkableRegionAt(anchor);
        var plan = PlanFormation(live, formation, anchor, facing, files);
        for (int i = 0; i < plan.Count; i++) plan[i] = (plan[i].unit, ClaimUniqueWalkableTile(plan[i].pos, claimedTiles, region, claimedAt));
        return plan;
    }

    /// <summary>
    /// If the calculated formation target position falls on an unwalkable building or obstacle,
    /// adjust it to the nearest walkable tile so units do not get blocked by or walk into buildings.
    /// </summary>
    public static Vector3 AdjustTargetForObstacles(Vector3 desiredPos, int requiredRegion = -1)
    {
        if (GridManager.Instance == null || Pathfinding.Instance == null) return desiredPos;
        Node node = GridManager.Instance.NodeFromWorldPoint(desiredPos);
        if (node != null && (!node.isWalkable || (requiredRegion >= 0 && node.region != requiredRegion)))
        {
            Node walkable = Pathfinding.Instance.FindClosestWalkableNode(node, requiredRegion);
            if (walkable != null)
            {
                return new Vector3(walkable.worldPosition.x, desiredPos.y, walkable.worldPosition.z);
            }
        }
        return desiredPos;
    }

    /// <summary>
    /// M4: adjusts desiredPos onto a walkable tile (as AdjustTargetForObstacles does), then, if that
    /// tile is already claimed by an earlier unit in this same command, spirals outward for the
    /// nearest free walkable tile instead. Without this, two units whose formation slots rounded to
    /// the same grid cell would fight over it and one would stop early as "occupied".
    /// </summary>
    /// <summary>Connected-component region of the walkable tile at (or nearest to) a clicked point, so a
    /// formation near the river keeps every slot on the clicked bank instead of splitting across it.</summary>
    public static int WalkableRegionAt(Vector3 worldPos)
    {
        if (GridManager.Instance == null || Pathfinding.Instance == null) return -1;
        Node node = GridManager.Instance.NodeFromWorldPoint(worldPos);
        if (node != null && !node.isWalkable) node = Pathfinding.Instance.FindClosestWalkableNode(node);
        return node != null ? node.region : -1;
    }

    // NAV-05: two units cannot stand closer than their separation, so a slot pushed off an obstacle onto a tile next
    // to another slot (1 m apart) was one that member could never reach: it shoved, gave up and stood out of place.
    private const float MinSlotGap = 1.25f;

    private static bool Spaced(Vector3 p, List<Vector3> claimedAt)
    {
        if (claimedAt == null) return true;
        foreach (var c in claimedAt)
            if (new Vector2(p.x - c.x, p.z - c.z).sqrMagnitude < MinSlotGap * MinSlotGap) return false;
        return true;
    }

    private static Vector3 ClaimUniqueWalkableTile(Vector3 desiredPos, HashSet<Vector2Int> claimedTiles, int requiredRegion = -1, List<Vector3> claimedAt = null)
    {
        Vector3 adjusted = AdjustTargetForObstacles(desiredPos, requiredRegion);
        if (GridManager.Instance == null) return adjusted;

        int gx = GridManager.Instance.gridSizeX, gy = GridManager.Instance.gridSizeY;
        float cellSize = GridManager.Instance.nodeRadius * 2f;
        Vector2Int tile = CoordinateUtility.WorldToGrid(adjusted, gx, gy, cellSize);

        Node direct = GridManager.Instance.GetNode(tile.x, tile.y);
        // The exact slot, not its tile centre: snapping 1.6 m slots to a 1 m grid bent Line and Box
        // formations into uneven, stair-stepped rows whenever the move was not axis-aligned.
        if (direct != null && direct.isWalkable && (requiredRegion < 0 || direct.region == requiredRegion) && Spaced(adjusted, claimedAt) && claimedTiles.Add(tile))
        {
            claimedAt?.Add(adjusted);
            return adjusted;
        }

        for (int r = 1; r <= 24; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue; // ring perimeter only
                    Vector2Int candidate = new Vector2Int(tile.x + dx, tile.y + dy);
                    Node n = GridManager.Instance.GetNode(candidate.x, candidate.y);
                    if (n == null || !n.isWalkable || (requiredRegion >= 0 && n.region != requiredRegion)) continue;
                    if (!claimedTiles.Contains(candidate) && Spaced(n.worldPosition, claimedAt) && claimedTiles.Add(candidate))
                    {
                        claimedAt?.Add(n.worldPosition);
                        return n.worldPosition;
                    }
                }
            }
        }

        return adjusted; // extremely crowded — fall back to the shared spot rather than block the command
    }

    public const float FormationSpacing = 1.6f;

    /// <summary>
    /// World slot of every live unit for a group move to anchor facing moveDir (Section 22). Battle and Flank rank
    /// units by role (units.json counters): cavalry and spears take the contact ranks, ranged units stand right
    /// behind them inside their 4-6 m reach, slow siege and workers at the rear. The whole layout slides inside the
    /// map, then each role's units take its slots by the least total walk (GROUP-MOVE: Hungarian), so no two paths
    /// cross and a group sent back the way it came keeps its left-right order.
    /// </summary>
    /// <param name="files">NAV-03b front width from a right-drag; 0 keeps each layout's own width.</param>
    public static List<(Unit unit, Vector3 pos)> PlanFormation(List<Unit> units, FormationType formation, Vector3 anchor, Vector3 moveDir, int files = 0)
    {
        int Files(int def) => files > 0 ? Mathf.Min(files, MaxFilesOnMap()) : def;
        var live = units.FindAll(u => u != null && !u.IsDead);
        Vector3 fwd = moveDir.sqrMagnitude > 0.001f ? moveDir.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        var groups = new List<(List<Unit> units, List<Vector2> cells)>(); // cell x: files right of centre, y: ranks back

        if (live.Count <= 1 || formation == FormationType.None)
            foreach (var u in live) groups.Add((new List<Unit> { u }, new List<Vector2> { Vector2.zero }));
        else if (formation == FormationType.Line)
            groups.Add((live, Block(live.Count, Files(Mathf.Min(live.Count, MaxFilesOnMap(), Mathf.Max(6, Mathf.CeilToInt(Mathf.Sqrt(live.Count) * 2.5f)))), 0f, 0, out _))); // wide but shallow: a 40-unit file would be 64 m long
        else if (formation == FormationType.Box)
            groups.Add((live, Block(live.Count, Files(Mathf.CeilToInt(Mathf.Sqrt(live.Count))), 0f, 0, out _)));
        else
        {
            var cav = live.FindAll(u => u.unitType == UnitType.Cavalry);
            var spear = live.FindAll(u => u.unitType == UnitType.Spearman);
            var ranged = live.FindAll(u => u.unitType == UnitType.Archer || u.unitType == UnitType.NumericAdept);
            var siege = live.FindAll(u => u.unitType == UnitType.Siege);
            var rest = live.FindAll(u => !cav.Contains(u) && !spear.Contains(u) && !ranged.Contains(u) && !siege.Contains(u));
            int rank = 0;
            if (formation == FormationType.Battle)
            {
                // Cavalry charges first, spears hold the line behind it, ranged fire over both.
                int cols = Files(Mathf.Max(4, Mathf.CeilToInt(Mathf.Sqrt(2f * live.Count))));
                foreach (var g in new[] { cav, spear, ranged, siege, rest })
                {
                    groups.Add((g, Block(g.Count, cols, 0f, rank, out int ranks)));
                    rank += ranks;
                }
            }
            else
            {
                // Hammer and anvil: spears pin the centre, cavalry wings hit the flanks and guard the archers' sides.
                int centre = live.Count - cav.Count;
                int cols = Files(Mathf.Max(2, Mathf.CeilToInt(Mathf.Sqrt(2f * centre))));
                foreach (var g in new[] { spear, ranged, siege, rest })
                {
                    groups.Add((g, Block(g.Count, cols, 0f, rank, out int ranks)));
                    rank += ranks;
                }
                int half = cav.Count / 2;
                int wingCols = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(cav.Count - half)));
                int centreFiles = Mathf.Min(cols, Mathf.Max(spear.Count, ranged.Count, siege.Count, rest.Count));
                float wingX = (centreFiles - 1) * 0.5f + 1.5f + (wingCols - 1) * 0.5f;
                var wings = Block(half, wingCols, -wingX, 0, out _);
                wings.AddRange(Block(cav.Count - half, wingCols, wingX, 0, out _));
                groups.Add((cav, wings));
            }
        }

        float depth = 0f;
        foreach (var g in groups) foreach (var c in g.cells) depth = Mathf.Max(depth, c.y);
        var world = new List<List<Vector3>>(groups.Count);
        var all = new List<Vector3>(live.Count);
        foreach (var g in groups)
        {
            var w = g.cells.ConvertAll(c => anchor + (right * c.x - fwd * (c.y - depth * 0.5f)) * FormationSpacing);
            world.Add(w);
            all.AddRange(w);
        }
        Vector3 shift = ShiftInsideMap(all);
        var result = new List<(Unit unit, Vector3 pos)>(live.Count);
        for (int k = 0; k < groups.Count; k++)
        {
            var g = groups[k].units;
            var w = world[k];
            for (int i = 0; i < w.Count; i++) w[i] += shift;
            int[] slotOf = AssignSlots(g, w);
            for (int i = 0; i < g.Count; i++) result.Add((g[i], w[slotOf[i]]));
        }
        return result;
    }

    /// <summary>count cells in ranks of up to cols files centred on file x0, from rank0 backwards.</summary>
    private static List<Vector2> Block(int count, int cols, float x0, int rank0, out int ranks)
    {
        var cells = new List<Vector2>(count);
        ranks = 0;
        if (count == 0) return cells;
        cols = Mathf.Clamp(cols, 1, count);
        ranks = Mathf.CeilToInt(count / (float)cols);
        for (int r = 0; r < ranks; r++)
        {
            int n = Mathf.Min(cols, count - r * cols);
            for (int c = 0; c < n; c++) cells.Add(new Vector2(x0 + c - (n - 1) * 0.5f, rank0 + r));
        }
        return cells;
    }

    /// <summary>Per-axis median: a unit left far off does not drag a group's centre or facing as the mean does.</summary>
    public static Vector3 MedianOf(List<Vector3> points)
    {
        var r = Vector3.zero;
        if (points.Count == 0) return r;
        for (int axis = 0; axis < 3; axis++)
        {
            var v = points.ConvertAll(p => p[axis]);
            v.Sort();
            int mid = v.Count / 2;
            r[axis] = v.Count % 2 == 1 ? v[mid] : (v[mid - 1] + v[mid]) * 0.5f;
        }
        return r;
    }

    /// <summary>GROUP-MOVE: slot index of each unit for the least total straight-line walk (Hungarian, O(n³)). A
    /// minimum-length matching never has two crossing walks (uncrossing a pair always shortens it). Measured in the
    /// group's own frame (centroid onto centroid): the march carries every member with its anchor, so these are the
    /// walks members make relative to each other, and a block that only moves keeps every unit's place at zero cost
    /// (in absolute terms units in a file along the walk would tie in any order).</summary>
    public static int[] AssignSlots(List<Unit> units, List<Vector3> slots)
    {
        int n = units.Count;
        // Median on both sides: a block that only moves still shifts exactly, a lone straggler does not tilt the frame.
        Vector3 shift = MedianOf(slots) - MedianOf(units.ConvertAll(u => u.transform.position));
        var cost = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            Vector3 p = units[i].transform.position + shift;
            for (int j = 0; j < n; j++) cost[i, j] = new Vector2(p.x - slots[j].x, p.z - slots[j].z).magnitude;
        }
        // Potentials form (e-maxx), 1-based: row 0 / column 0 are the virtual start.
        var u = new double[n + 1];
        var v = new double[n + 1];
        var minv = new double[n + 1];
        var p2 = new int[n + 1];
        var way = new int[n + 1];
        var used = new bool[n + 1];
        for (int i = 1; i <= n; i++)
        {
            p2[0] = i;
            int j0 = 0;
            for (int j = 0; j <= n; j++) { minv[j] = double.MaxValue; used[j] = false; }
            do
            {
                used[j0] = true;
                int i0 = p2[j0], j1 = 0;
                double delta = double.MaxValue;
                for (int j = 1; j <= n; j++)
                {
                    if (used[j]) continue;
                    double cur = cost[i0 - 1, j - 1] - u[i0] - v[j];
                    if (cur < minv[j]) { minv[j] = cur; way[j] = j0; }
                    if (minv[j] < delta) { delta = minv[j]; j1 = j; }
                }
                for (int j = 0; j <= n; j++)
                {
                    if (used[j]) { u[p2[j]] += delta; v[j] -= delta; }
                    else minv[j] -= delta;
                }
                j0 = j1;
            } while (p2[j0] != 0);
            do { int j1 = way[j0]; p2[j0] = p2[j1]; j0 = j1; } while (j0 != 0);
        }
        var slotOf = new int[n];
        for (int j = 1; j <= n; j++) slotOf[p2[j] - 1] = j - 1;
        return slotOf;
    }

    // One tile of margin from the edge, where off-map slots used to pile up and break the formation.
    private static float HalfExtent(int tiles, float cell) => tiles * cell * 0.5f - cell;

    private static int MaxFilesOnMap()
    {
        var gm = GridManager.Instance;
        if (gm == null) return int.MaxValue;
        float cell = gm.nodeRadius * 2f;
        return 1 + Mathf.FloorToInt(2f * HalfExtent(Mathf.Min(gm.gridSizeX, gm.gridSizeY), cell) / FormationSpacing);
    }

    /// <summary>The shift that slides the whole layout inward as one piece: clamping slot by slot stacked the overflow on the edge row.</summary>
    private static Vector3 ShiftInsideMap(List<Vector3> slots)
    {
        var gm = GridManager.Instance;
        if (gm == null || slots.Count == 0) return Vector3.zero;
        float cell = gm.nodeRadius * 2f;
        float hx = HalfExtent(gm.gridSizeX, cell), hz = HalfExtent(gm.gridSizeY, cell);
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var p in slots)
        {
            minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
            minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
        }
        return new Vector3(ShiftInto(minX, maxX, hx), 0f, ShiftInto(minZ, maxZ, hz));
    }

    private static float ShiftInto(float min, float max, float half) =>
        max - min > 2f * half ? -(min + max) * 0.5f : min < -half ? -half - min : max > half ? half - max : 0f;

    public void DeselectAll()
    {
        SelectionVersion++;
        selectedUnits.Clear();
        SelectedBuilding = null;
        SelectedResourceNode = null;
        SelectedEnemyUnit = null;
        SelectedObelisk = null;
    }

    private Rect GetScreenRect(Vector2 screenPos1, Vector2 screenPos2)
    {
        Vector2 min = Vector2.Min(screenPos1, screenPos2);
        Vector2 max = Vector2.Max(screenPos1, screenPos2);
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private Rect GetGuiRect(Vector2 screenPos1, Vector2 screenPos2)
    {
        // Convert screen coordinates (bottom-left 0,0) to GUI coordinates (top-left 0,0)
        Vector2 p1 = new Vector2(screenPos1.x, Screen.height - screenPos1.y);
        Vector2 p2 = new Vector2(screenPos2.x, Screen.height - screenPos2.y);
        Vector2 min = Vector2.Min(p1, p2);
        Vector2 max = Vector2.Max(p1, p2);
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private Texture2D whiteTexture;

    private void EnsureWhiteTexture()
    {
        if (whiteTexture != null) return;
        whiteTexture = new Texture2D(1, 1);
        whiteTexture.SetPixel(0, 0, Color.white);
        whiteTexture.Apply();
    }

    private void DrawGuiDot(Camera cam, Vector3 world, float size)
    {
        Vector3 sp = cam.WorldToScreenPoint(world);
        if (sp.z > 0f) GUI.DrawTexture(new Rect(sp.x - size * 0.5f, Screen.height - sp.y - size * 0.5f, size, size), whiteTexture);
    }

    private void OnGUI()
    {
        if (frontPreview != null && Camera.main != null)
        {
            EnsureWhiteTexture();
            Color prev = GUI.color;
            GUI.color = UiTheme.GoldText;
            float front = 0f;
            foreach (var s in frontPreview)
            {
                DrawGuiDot(Camera.main, s.pos, 9f);
                front = Mathf.Max(front, Vector3.Dot(s.pos - frontAnchor, frontFacing));
            }
            for (float d = 0.8f; d <= 3.2f; d += 0.8f) DrawGuiDot(Camera.main, frontAnchor + frontFacing * (front + d), 6f);
            GUI.color = prev;
        }
        if (isDragging && Mouse.current != null)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            if (Vector2.Distance(dragStartPos, mousePos) > 10f)
            {
                EnsureWhiteTexture();

                Rect guiRect = GetGuiRect(dragStartPos, mousePos);

                // Semi-transparent box background (Age of Empires emerald green)
                Color prevColor = GUI.color;
                GUI.color = new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.18f);
                GUI.DrawTexture(guiRect, whiteTexture);

                // Crisp border lines
                GUI.color = UiTheme.GoldText;
                // Top
                GUI.DrawTexture(new Rect(guiRect.xMin, guiRect.yMin, guiRect.width, 2f), whiteTexture);
                // Bottom
                GUI.DrawTexture(new Rect(guiRect.xMin, guiRect.yMax - 2f, guiRect.width, 2f), whiteTexture);
                // Left
                GUI.DrawTexture(new Rect(guiRect.xMin, guiRect.yMin, 2f, guiRect.height), whiteTexture);
                // Right
                GUI.DrawTexture(new Rect(guiRect.xMax - 2f, guiRect.yMin, 2f, guiRect.height), whiteTexture);

                GUI.color = prevColor;
            }
        }
    }
}
