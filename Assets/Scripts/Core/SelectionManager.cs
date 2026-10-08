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
            if (CommandBindingsPanel.IsOpen) return true;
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
            HandleFormationHotkeys();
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
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return true;

        attackMoveArmed = false;
        Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
        if (PickRaycast(ray, out RaycastHit hit, 1000f)) IssueFormationMove(hit.point, true);
        else if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter)) IssueFormationMove(ray.GetPoint(enter), true);
        return true;
    }

    private void HandleFormationHotkeys()
    {
        var kb = Keyboard.current;
        if (kb == null || selectedUnits.Count <= 1) return;
        if (kb.lKey.wasPressedThisFrame) SetFormation(FormationType.Line);
        else if (kb.bKey.wasPressedThisFrame) SetFormation(FormationType.Box);
        else if (kb.kKey.wasPressedThisFrame) SetFormation(FormationType.Battle);
        else if (kb.fKey.wasPressedThisFrame) SetFormation(FormationType.Flank);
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

        Vector3 groupCenter = Vector3.zero;
        int activeCount = 0;
        float groupSpeed = float.MaxValue;

        foreach (var u in selectedUnits)
        {
            if (u != null && !u.IsDead)
            {
                groupCenter += u.transform.position;
                activeCount++;
                if (u.moveSpeed < groupSpeed) groupSpeed = u.moveSpeed;
            }
        }

        if (activeCount <= 1) return;
        groupCenter /= activeCount;

        // Facing direction: use camera forward projected on XZ plane or forward
        Vector3 facingDir = Vector3.forward;
        if (Camera.main != null)
        {
            facingDir = Camera.main.transform.forward;
            facingDir.y = 0;
            if (facingDir.sqrMagnitude > 0.001f) facingDir.Normalize();
            else facingDir = Vector3.forward;
        }

        // M4: one claimed-tile set per command so two units in the same formation never get
        // assigned the exact same destination tile (which caused shoving and an early "occupied" stop).
        var claimedTiles = new HashSet<Vector2Int>();
        int region = WalkableRegionAt(groupCenter);
        foreach (var (u, slot) in PlanFormation(selectedUnits, currentFormation, groupCenter, facingDir))
        {
            u.formationMoveSpeed = groupSpeed;
            Vector3 unitTargetPos = ClaimUniqueWalkableTile(slot, claimedTiles, region);

            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                NetworkedActionRequest.Instance.RequestMoveAuthoritative(playerTeam, u.unitId, unitTargetPos, formationSpeed: u.formationMoveSpeed);
            }
            else if (u is WorkerUnit worker)
            {
                worker.PlayerMoveCommand(unitTargetPos);
            }
            else
            {
                u.MoveTo(unitTargetPos);
            }
        }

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
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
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
        if (selectedUnits.Count > 0 && WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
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
            return;
        }

        Building b = go.GetComponentInParent<Building>();
        if (b != null)
        {
            SelectedBuilding = b;
            if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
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

    // Fog hides renderers but keeps colliders, so every raycast must reject enemies the local team cannot see.
    private static readonly RaycastHit[] PickHits = new RaycastHit[16];
    private static readonly Dictionary<Mesh, (Vector3[] v, int[] t)> PickMeshes = new Dictionary<Mesh, (Vector3[], int[])>();

    /// <summary>
    /// Physics.Raycast for player clicks. A building's body is a footprint box as tall as its model, so the box's empty
    /// corners (beside towers, above roofs) would swallow a click aimed at the ground behind it; a box hit only counts
    /// when the ray also crosses a triangle of the drawn model.
    /// </summary>
    public static bool PickRaycast(Ray ray, out RaycastHit hit, float maxDistance, int mask = Physics.DefaultRaycastLayers)
    {
        int n = Physics.RaycastNonAlloc(ray, PickHits, maxDistance, mask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(PickHits, 0, n, Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));
        for (int i = 0; i < n; i++)
        {
            if (PickHits[i].collider.TryGetComponent(out Building b) && !RayHitsModel(b, ray)) continue;
            hit = PickHits[i];
            return true;
        }
        hit = default;
        return false;
    }

    private static bool RayHitsModel(Building b, Ray ray)
    {
        var visual = b.transform.Find("VisualRoot");
        if (visual == null) return true;
        bool tested = false;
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
            Vector3 o = m.MultiplyPoint3x4(ray.origin), d = m.MultiplyVector(ray.direction);
            for (int t = 0; t + 2 < data.t.Length; t += 3)
                if (RayTriangle(o, d, data.v[data.t[t]], data.v[data.t[t + 1]], data.v[data.t[t + 2]])) return true;
        }
        return !tested;
    }

    // Möller–Trumbore, both faces.
    private static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
        float det = Vector3.Dot(e1, p);
        if (Mathf.Abs(det) < 1e-8f) return false;
        float inv = 1f / det;
        Vector3 s = o - a;
        float u = Vector3.Dot(s, p) * inv;
        if (u < 0f || u > 1f) return false;
        Vector3 q = Vector3.Cross(s, e1);
        float v = Vector3.Dot(d, q) * inv;
        return v >= 0f && u + v <= 1f && Vector3.Dot(e2, q) * inv > 0f;
    }

    /// <param name="rememberedTargetable">Right-click orders may target an enemy building the player has already seen
    /// (last-seen memory under explored fog); selection may not, or the info panel would show its live state.</param>
    private bool IsHiddenEnemy(Component c, bool rememberedTargetable = false)
    {
        var building = c.GetComponentInParent<Building>();
        string team = c.GetComponentInParent<Unit>()?.teamId ?? building?.teamId;
        if (team == null || team == playerTeam || VisibilityService.IsEnemyVisible(playerTeam, c.transform.position)) return false;
        return !rememberedTargetable || building == null || FogOfWarManager.Instance == null
            || !FogOfWarManager.Instance.LastSeenBuildings(playerTeam).ContainsKey(building.buildingId);
    }

    private void SelectUnderCursor()
    {
        DeselectAll();
        if (Mouse.current == null) return;

        Vector2 mousePos = Mouse.current.position.ReadValue();
        Ray ray = Camera.main.ScreenPointToRay(mousePos);
        if (PickRaycast(ray, out RaycastHit hit, Camera.main.farClipPlane, clickableLayers) && !IsHiddenEnemy(hit.collider))
        {
            // 1. Check Unit
            Unit unit = hit.collider.GetComponentInParent<Unit>();
            if (unit != null)
            {
                if (unit.teamId == playerTeam)
                {
                    selectedUnits.Add(unit);
                    Debug.Log($"[SelectionManager] Selected single unit: {unit.unitType}");
                }
                else
                {
                    SelectedEnemyUnit = unit;
                    Debug.Log($"[SelectionManager] Selected enemy unit: {unit.unitType} ({unit.teamId})");
                }
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
                return;
            }

            // 2. Check Building
            Building building = hit.collider.GetComponentInParent<Building>();
            if (building != null)
            {
                SelectedBuilding = building;
                Debug.Log($"[SelectionManager] Selected building: {building.buildingType} ({building.teamId})");
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
                return;
            }

            // 3. Check Resource Node
            ResourceNode resNode = hit.collider.GetComponentInParent<ResourceNode>();
            if (resNode != null)
            {
                SelectedResourceNode = resNode;
                Debug.Log($"[SelectionManager] Selected resource node: {resNode.resourceType}");
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
                return;
            }

            // 4. Check Arithmetic Obelisk
            ArithmeticObelisk obelisk = hit.collider.GetComponentInParent<ArithmeticObelisk>();
            if (obelisk != null)
            {
                SelectedObelisk = obelisk;
                Debug.Log($"[SelectionManager] Selected arithmetic obelisk: {obelisk.obeliskName}");
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
                return;
            }
        }

        // 5. Forgiving spherecast fallback (0.65m radius) for effortless clicking on resources, units, or buildings (Issue 5)
        if (Physics.SphereCast(ray, 0.65f, out RaycastHit sphereHit, Camera.main.farClipPlane, clickableLayers) && !IsHiddenEnemy(sphereHit.collider))
        {
            ResourceNode sRes = sphereHit.collider.GetComponentInParent<ResourceNode>();
            if (sRes != null)
            {
                SelectedResourceNode = sRes;
                Debug.Log($"[SelectionManager] Selected resource node: {sRes.resourceType}");
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
                return;
            }

            Unit sUnit = sphereHit.collider.GetComponentInParent<Unit>();
            if (sUnit != null)
            {
                if (sUnit.teamId == playerTeam) selectedUnits.Add(sUnit);
                else SelectedEnemyUnit = sUnit;
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
                return;
            }

            Building sBld = sphereHit.collider.GetComponentInParent<Building>();
            if (sBld != null && RayHitsModel(sBld, ray))
            {
                SelectedBuilding = sBld;
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
                return;
            }

            ArithmeticObelisk sOb = sphereHit.collider.GetComponentInParent<ArithmeticObelisk>();
            if (sOb != null)
            {
                SelectedObelisk = sOb;
                if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlaySelectSound();
                return;
            }
        }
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
        }
        Debug.Log($"[SelectionManager] Selected {selectedUnits.Count} units via drag box.");
    }

    private Vector2 rightClickStartPos;

    private void HandleCommandInput()
    {
        if (Mouse.current == null) return;
        if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing) return;
        if (AoEHUDManager.OperationTargeting) return;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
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
            Vector3 point;
            if (PickRaycast(ray, out RaycastHit rallyHit, 1000f)) point = rallyHit.point;
            else if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float rallyEnter)) point = ray.GetPoint(rallyEnter);
            else return;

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
            bool hasHit = PickRaycast(ray, out RaycastHit hit, 1000f);

            Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
            bool hitPlane = groundPlane.Raycast(ray, out float enter);
            Vector3 groundHitPos = hitPlane ? ray.GetPoint(enter) : (hasHit ? hit.point : Vector3.zero);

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
                if (resNode != null)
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
                            else if (targetBuilding is TownCenter shelter && u != null && u.unitType != UnitType.Siege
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
                                    NetworkedActionRequest.Instance.RequestMoveAuthoritative(playerTeam, idToSend, hit.point);
                                }

                                if (u is WorkerUnit w)
                                {
                                    w.PlayerMoveCommand(hit.point);
                                }
                                else if (u != null)
                                {
                                    u.MoveTo(hit.point);
                                }
                            }
                        }
                    }
                    return;
                }
            }

            Vector3 clickCenter = hasHit ? hit.point : groundHitPos;

            // Proximity snap check: If user clicked ground very close to a ResourceNode or Obelisk (within 1.8m)
            Collider[] nearbyObjs = Physics.OverlapSphere(clickCenter, 1.8f);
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

            // Otherwise move to ground position in formation (Section 22)
            IssueFormationMove(hasHit ? hit.point : groundHitPos, false);
        }
    }

    /// <summary>Formation move (Section 22); attackMove engages enemies met on the way (plan 8.6, workers just move).</summary>
    private void IssueFormationMove(Vector3 targetPos, bool attackMove)
    {
        if (WorldClickFeedback.Instance != null) WorldClickFeedback.Instance.PlayMovePing(targetPos);
        Vector3 groupCenter = Vector3.zero;
        int activeCount = 0;
        float groupSpeed = float.MaxValue;
        foreach (var u in selectedUnits)
        {
            if (u != null && !u.IsDead)
            {
                groupCenter += u.transform.position;
                activeCount++;
                if (u.moveSpeed < groupSpeed) groupSpeed = u.moveSpeed;
            }
        }
        if (activeCount > 0) groupCenter /= activeCount;
        Vector3 moveDir = (targetPos - groupCenter);
        moveDir.y = 0;
        if (moveDir.sqrMagnitude > 0.001f) moveDir.Normalize();
        else moveDir = Vector3.forward;

        // M4: one claimed-tile set per command (see RealignSelectedUnitsInFormation for why).
        var claimedTiles = new HashSet<Vector2Int>();
        int region = WalkableRegionAt(targetPos);
        FormationType activeFormation = (selectedUnits.Count > 1 && currentFormation == FormationType.None)
            ? FormationType.Box // Default to Box if None, ensuring multiple units never share the exact same coordinate
            : currentFormation;
        foreach (var (u, slot) in PlanFormation(selectedUnits, activeFormation, targetPos, moveDir))
        {
            u.formationMoveSpeed = activeCount > 1 && activeFormation != FormationType.None ? groupSpeed : null;
            Vector3 unitTargetPos = ClaimUniqueWalkableTile(slot, claimedTiles, region);

            if (NetworkedActionRequest.Instance != null && RTSNetworkManager.Instance != null && !RTSNetworkManager.Instance.IsHostAuthority)
            {
                string idToSend = !string.IsNullOrEmpty(u.unitId) ? u.unitId : u.name;
                NetworkedActionRequest.Instance.RequestMoveAuthoritative(playerTeam, idToSend, unitTargetPos, attackMove, u.formationMoveSpeed);
            }
            else if (u is WorkerUnit worker)
            {
                worker.PlayerMoveCommand(unitTargetPos);
            }
            else if (attackMove)
            {
                u.AttackMove(unitTargetPos);
            }
            else
            {
                u.MoveTo(unitTargetPos);
            }
        }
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

    private static Vector3 ClaimUniqueWalkableTile(Vector3 desiredPos, HashSet<Vector2Int> claimedTiles, int requiredRegion = -1)
    {
        Vector3 adjusted = AdjustTargetForObstacles(desiredPos, requiredRegion);
        if (GridManager.Instance == null) return adjusted;

        int gx = GridManager.Instance.gridSizeX, gy = GridManager.Instance.gridSizeY;
        float cellSize = GridManager.Instance.nodeRadius * 2f;
        Vector2Int tile = CoordinateUtility.WorldToGrid(adjusted, gx, gy, cellSize);

        Node direct = GridManager.Instance.GetNode(tile.x, tile.y);
        // The exact slot, not its tile centre: snapping 1.6 m slots to a 1 m grid bent Line and Box
        // formations into uneven, stair-stepped rows whenever the move was not axis-aligned.
        if (direct != null && direct.isWalkable && (requiredRegion < 0 || direct.region == requiredRegion) && claimedTiles.Add(tile))
        {
            return adjusted;
        }

        for (int r = 1; r <= 6; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue; // ring perimeter only
                    Vector2Int candidate = new Vector2Int(tile.x + dx, tile.y + dy);
                    Node n = GridManager.Instance.GetNode(candidate.x, candidate.y);
                    if (n == null || !n.isWalkable || (requiredRegion >= 0 && n.region != requiredRegion)) continue;
                    if (claimedTiles.Add(candidate)) return n.worldPosition;
                }
            }
        }

        return adjusted; // extremely crowded — fall back to the shared spot rather than block the command
    }

    private const float FormationSpacing = 1.6f;

    /// <summary>
    /// World slot of every live unit for a group move to anchor facing moveDir (Section 22). Battle and Flank rank
    /// units by role (units.json counters): cavalry and spears take the contact ranks, ranged units stand right
    /// behind them inside their 4-6 m reach, slow siege and workers at the rear. Slots go to the unit already on
    /// that side of the group so paths do not cross, then the whole layout slides inside the map.
    /// </summary>
    public static List<(Unit unit, Vector3 pos)> PlanFormation(List<Unit> units, FormationType formation, Vector3 anchor, Vector3 moveDir)
    {
        var live = units.FindAll(u => u != null && !u.IsDead);
        Vector3 fwd = moveDir.sqrMagnitude > 0.001f ? moveDir.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        var slots = new List<(Unit unit, Vector2 slot)>(live.Count); // x: files right of centre, y: ranks back

        if (live.Count <= 1 || formation == FormationType.None)
            foreach (var u in live) slots.Add((u, Vector2.zero));
        else if (formation == FormationType.Line)
            AddBlock(slots, live, Mathf.Min(live.Count, MaxFilesOnMap()), 0f, 0, fwd, right);
        else if (formation == FormationType.Box)
            AddBlock(slots, live, Mathf.CeilToInt(Mathf.Sqrt(live.Count)), 0f, 0, fwd, right);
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
                int cols = Mathf.Max(4, Mathf.CeilToInt(Mathf.Sqrt(2f * live.Count)));
                foreach (var g in new[] { cav, spear, ranged, siege, rest }) rank += AddBlock(slots, g, cols, 0f, rank, fwd, right);
            }
            else
            {
                // Hammer and anvil: spears pin the centre, cavalry wings hit the flanks and guard the archers' sides.
                int centre = live.Count - cav.Count;
                int cols = Mathf.Max(2, Mathf.CeilToInt(Mathf.Sqrt(2f * centre)));
                foreach (var g in new[] { spear, ranged, siege, rest }) rank += AddBlock(slots, g, cols, 0f, rank, fwd, right);
                cav.Sort((a, b) => Vector3.Dot(a.transform.position, right).CompareTo(Vector3.Dot(b.transform.position, right)));
                int half = cav.Count / 2;
                int wingCols = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(cav.Count - half)));
                int centreFiles = Mathf.Min(cols, Mathf.Max(spear.Count, ranged.Count, siege.Count, rest.Count));
                float wingX = (centreFiles - 1) * 0.5f + 1.5f + (wingCols - 1) * 0.5f;
                AddBlock(slots, cav.GetRange(0, half), wingCols, -wingX, 0, fwd, right);
                AddBlock(slots, cav.GetRange(half, cav.Count - half), wingCols, wingX, 0, fwd, right);
            }
        }

        float depth = 0f;
        foreach (var s in slots) depth = Mathf.Max(depth, s.slot.y);
        var result = new List<(Unit unit, Vector3 pos)>(slots.Count);
        foreach (var s in slots)
            result.Add((s.unit, anchor + (right * s.slot.x - fwd * (s.slot.y - depth * 0.5f)) * FormationSpacing));
        ShiftInsideMap(result);
        return result;
    }

    /// <summary>Lays group in ranks of up to cols files centred on file x0, from rank0 backwards; returns ranks used.</summary>
    private static int AddBlock(List<(Unit unit, Vector2 slot)> slots, List<Unit> group, int cols, float x0, int rank0, Vector3 fwd, Vector3 right)
    {
        if (group.Count == 0) return 0;
        cols = Mathf.Clamp(cols, 1, group.Count);
        var byRight = Comparer<Unit>.Create((a, b) =>
            Vector3.Dot(a.transform.position, right).CompareTo(Vector3.Dot(b.transform.position, right)));
        group.Sort((a, b) => Vector3.Dot(b.transform.position, fwd).CompareTo(Vector3.Dot(a.transform.position, fwd)));
        int ranks = Mathf.CeilToInt(group.Count / (float)cols);
        for (int r = 0; r < ranks; r++)
        {
            int n = Mathf.Min(cols, group.Count - r * cols);
            group.Sort(r * cols, n, byRight);
            for (int c = 0; c < n; c++) slots.Add((group[r * cols + c], new Vector2(x0 + c - (n - 1) * 0.5f, rank0 + r)));
        }
        return ranks;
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

    /// <summary>Slides the whole layout inward as one piece: clamping slot by slot stacked the overflow on the edge row.</summary>
    private static void ShiftInsideMap(List<(Unit unit, Vector3 pos)> slots)
    {
        var gm = GridManager.Instance;
        if (gm == null || slots.Count == 0) return;
        float cell = gm.nodeRadius * 2f;
        float hx = HalfExtent(gm.gridSizeX, cell), hz = HalfExtent(gm.gridSizeY, cell);
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var s in slots)
        {
            minX = Mathf.Min(minX, s.pos.x); maxX = Mathf.Max(maxX, s.pos.x);
            minZ = Mathf.Min(minZ, s.pos.z); maxZ = Mathf.Max(maxZ, s.pos.z);
        }
        var shift = new Vector3(ShiftInto(minX, maxX, hx), 0f, ShiftInto(minZ, maxZ, hz));
        for (int i = 0; i < slots.Count; i++) slots[i] = (slots[i].unit, slots[i].pos + shift);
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

    private void OnGUI()
    {
        if (isDragging && Mouse.current != null)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            if (Vector2.Distance(dragStartPos, mousePos) > 10f)
            {
                if (whiteTexture == null)
                {
                    whiteTexture = new Texture2D(1, 1);
                    whiteTexture.SetPixel(0, 0, Color.white);
                    whiteTexture.Apply();
                }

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
