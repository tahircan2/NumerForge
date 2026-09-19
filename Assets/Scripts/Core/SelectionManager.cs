using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public enum FormationType
{
    Line,
    Box,
    None
}

public class SelectionManager : MonoBehaviour
{
    public static SelectionManager Instance { get; private set; }

    public LayerMask clickableLayers = ~0;
    public string playerTeam = "Player1";

    [Header("Formations (Master Spec Section 22)")]
    public FormationType currentFormation = FormationType.Line;

    private List<Unit> selectedUnits = new List<Unit>();
    public IReadOnlyList<Unit> SelectedUnits => selectedUnits;

    public Building SelectedBuilding { get; private set; }
    public ResourceNode SelectedResourceNode { get; private set; }
    public Unit SelectedEnemyUnit { get; private set; }
    public ArithmeticObelisk SelectedObelisk { get; private set; }

    private Vector2 dragStartPos;
    private bool isDragging;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        if (RTSNetworkManager.Instance != null)
        {
            playerTeam = RTSNetworkManager.Instance.localPlayerId;
        }
    }

    private void Update()
    {
        HandleDebugHotkeys();
        HandleSelectionInput();
        HandleCommandInput();
    }

    private void HandleDebugHotkeys()
    {
        if (Keyboard.current != null && Keyboard.current.f2Key.wasPressedThisFrame)
        {
            playerTeam = (playerTeam == "Player1") ? "Player2" : "Player1";
            DeselectAll();
            if (FogOfWarManager.Instance != null)
            {
                FogOfWarManager.Instance.localPlayerTeam = playerTeam;
            }
            if (PlayerEconomy.Instance != null)
            {
                PlayerEconomy.Instance.NotifyResourcesChanged();
            }
            Debug.Log($"[Network Perspective] 🔄 Switched active perspective to: {playerTeam}");
        }
    }

    private void HandleSelectionInput()
    {
        if (Mouse.current == null) return;
        if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing)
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
                if (Vector2.Distance(dragStartPos, mousePos) > 20f)
                {
                    SelectInDragBox();
                }
                else
                {
                    SelectUnderCursor();
                }
            }
            isDragging = false;
        }
    }

    private void SelectUnderCursor()
    {
        DeselectAll();
        if (Mouse.current == null) return;

        Vector2 mousePos = Mouse.current.position.ReadValue();
        Ray ray = Camera.main.ScreenPointToRay(mousePos);
        if (Physics.Raycast(ray, out RaycastHit hit, 100f, clickableLayers))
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
                return;
            }

            // 2. Check Building
            Building building = hit.collider.GetComponentInParent<Building>();
            if (building != null)
            {
                SelectedBuilding = building;
                Debug.Log($"[SelectionManager] Selected building: {building.buildingType} ({building.teamId})");
                return;
            }

            // 3. Check Resource Node
            ResourceNode resNode = hit.collider.GetComponentInParent<ResourceNode>();
            if (resNode != null)
            {
                SelectedResourceNode = resNode;
                Debug.Log($"[SelectionManager] Selected resource node: {resNode.resourceType}");
                return;
            }

            // 4. Check Arithmetic Obelisk
            ArithmeticObelisk obelisk = hit.collider.GetComponentInParent<ArithmeticObelisk>();
            if (obelisk != null)
            {
                SelectedObelisk = obelisk;
                Debug.Log($"[SelectionManager] Selected arithmetic obelisk: {obelisk.obeliskName}");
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
        Debug.Log($"[SelectionManager] Selected {selectedUnits.Count} units via drag box.");
    }

    private Vector2 rightClickStartPos;

    private void HandleCommandInput()
    {
        if (Mouse.current == null) return;
        if (BuildingPlacementManager.Instance != null && BuildingPlacementManager.Instance.IsPlacing) return;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return;
        }

        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            rightClickStartPos = Mouse.current.position.ReadValue();
        }

        if (Mouse.current.rightButton.wasReleasedThisFrame && selectedUnits.Count > 0)
        {
            if (RTSCameraController.IsDraggingMap) return;

            Vector2 mousePos = Mouse.current.position.ReadValue();
            if (Vector2.Distance(rightClickStartPos, mousePos) > 8f) return;

            Ray ray = Camera.main.ScreenPointToRay(mousePos);
            if (Physics.Raycast(ray, out RaycastHit hit, 100f))
            {
                // Check if clicked enemy unit
                Unit enemyUnit = hit.collider.GetComponentInParent<Unit>();
                if (enemyUnit != null && enemyUnit.teamId != playerTeam)
                {
                    foreach (var u in selectedUnits)
                    {
                        if (u != null) u.Attack(enemyUnit);
                    }
                    return;
                }

                // Check if clicked resource node
                ResourceNode resNode = hit.collider.GetComponentInParent<ResourceNode>();
                if (resNode != null)
                {
                    foreach (var u in selectedUnits)
                    {
                        if (u is WorkerUnit worker)
                        {
                            worker.CommandGather(resNode);
                        }
                    }
                    return;
                }

                // Check if clicked Arithmetic Obelisk
                ArithmeticObelisk obelisk = hit.collider.GetComponentInParent<ArithmeticObelisk>();
                if (obelisk != null)
                {
                    foreach (var u in selectedUnits)
                    {
                        if (u is WorkerUnit worker)
                        {
                            worker.CommandHarvestObelisk(obelisk);
                        }
                        else if (u != null)
                        {
                            Vector3 boundaryPoint = hit.collider.ClosestPoint(u.transform.position);
                            Vector3 stopPos = Vector3.MoveTowards(boundaryPoint, u.transform.position, 0.8f);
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
                        // Hostile building → attack it
                        foreach (var u in selectedUnits)
                        {
                            if (u != null && !u.IsDead)
                                u.AttackBuilding(targetBuilding);
                        }
                    }
                    else
                    {
                        // Friendly building
                        foreach (var u in selectedUnits)
                        {
                            if (targetBuilding is TownCenter && u is WorkerUnit worker && worker.carriedAmount > 0)
                            {
                                worker.CommandDropOff();
                            }
                            else if (u is WorkerUnit w)
                            {
                                w.PlayerMoveCommand(hit.point);
                            }
                            else if (u != null)
                            {
                                u.MoveTo(hit.point);
                            }
                        }
                    }
                    return;
                }

                // Proximity snap check: If user clicked ground very close to a ResourceNode or Obelisk (within 1.8m)
                Collider[] nearbyObjs = Physics.OverlapSphere(hit.point, 1.8f);
                foreach (var c in nearbyObjs)
                {
                    ResourceNode nearbyRes = c.GetComponentInParent<ResourceNode>();
                    if (nearbyRes != null && !nearbyRes.IsDepleted)
                    {
                        foreach (var u in selectedUnits)
                        {
                            if (u is WorkerUnit worker)
                            {
                                worker.CommandGather(nearbyRes);
                            }
                        }
                        return;
                    }

                    ArithmeticObelisk nearbyObelisk = c.GetComponentInParent<ArithmeticObelisk>();
                    if (nearbyObelisk != null)
                    {
                        foreach (var u in selectedUnits)
                        {
                            if (u is WorkerUnit worker)
                            {
                                worker.CommandHarvestObelisk(nearbyObelisk);
                            }
                        }
                        return;
                    }
                }

                // Otherwise move to ground position in formation (Section 22)
                Vector3 targetPos = hit.point;
                Vector3 groupCenter = Vector3.zero;
                int activeCount = 0;
                foreach (var u in selectedUnits)
                {
                    if (u != null && !u.IsDead)
                    {
                        groupCenter += u.transform.position;
                        activeCount++;
                    }
                }
                if (activeCount > 0) groupCenter /= activeCount;
                Vector3 moveDir = (targetPos - groupCenter);
                moveDir.y = 0;
                if (moveDir.sqrMagnitude > 0.001f) moveDir.Normalize();
                else moveDir = Vector3.forward;

                for (int i = 0; i < selectedUnits.Count; i++)
                {
                    var u = selectedUnits[i];
                    if (u == null || u.IsDead) continue;

                    Vector3 formationOffset = GetFormationOffset(i, selectedUnits.Count, currentFormation, moveDir);
                    Vector3 unitTargetPos = targetPos + formationOffset;

                    if (u is WorkerUnit worker)
                    {
                        worker.PlayerMoveCommand(unitTargetPos);
                    }
                    else
                    {
                        u.MoveTo(unitTargetPos);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Master Spec Section 22: Formation Offset Calculations (LineFormation & BoxFormation)
    /// </summary>
    public static Vector3 GetFormationOffset(int index, int totalCount, FormationType formation, Vector3 moveDirection)
    {
        if (totalCount <= 1 || formation == FormationType.None)
            return Vector3.zero;

        float spacing = 1.6f; // 1.6m interval per unit
        Vector3 fwd = moveDirection != Vector3.zero ? moveDirection.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

        if (formation == FormationType.Line)
        {
            float offset = (index - (totalCount - 1) * 0.5f) * spacing;
            return right * offset;
        }
        else if (formation == FormationType.Box)
        {
            int cols = Mathf.CeilToInt(Mathf.Sqrt(totalCount));
            int c = index % cols;
            int r = index / cols;

            float xOff = (c - (cols - 1) * 0.5f) * spacing;
            float zOff = -(r * spacing);
            return right * xOff + fwd * zOff;
        }

        return Vector3.zero;
    }

    public void DeselectAll()
    {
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
                GUI.color = new Color(0.2f, 0.85f, 0.35f, 0.18f);
                GUI.DrawTexture(guiRect, whiteTexture);

                // Crisp border lines
                GUI.color = new Color(0.35f, 1.0f, 0.45f, 0.95f);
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
