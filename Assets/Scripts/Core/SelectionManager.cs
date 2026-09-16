using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class SelectionManager : MonoBehaviour
{
    public static SelectionManager Instance { get; private set; }

    public LayerMask clickableLayers = ~0;
    public string playerTeam = "Player1";

    private List<Unit> selectedUnits = new List<Unit>();
    public IReadOnlyList<Unit> SelectedUnits => selectedUnits;

    public Building SelectedBuilding { get; private set; }
    public ResourceNode SelectedResourceNode { get; private set; }
    public Unit SelectedEnemyUnit { get; private set; }
    public ArithmeticObelisk SelectedObelisk { get; private set; }

    private Vector3 dragStartPos;
    private bool isDragging;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (clickableLayers == 0) clickableLayers = ~0;
    }

    private void Update()
    {
        HandleSelectionInput();
        HandleCommandInput();
    }

    private void HandleSelectionInput()
    {
        if (Mouse.current == null) return;

        // Prevent world raycasts and drag box when clicking over UI
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return;
        }

        Vector2 mousePos = Mouse.current.position.ReadValue();

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            dragStartPos = mousePos;
            isDragging = true;
            SelectUnderCursor();
        }

        if (Mouse.current.leftButton.wasReleasedThisFrame)
        {
            if (isDragging && !RTSCameraController.IsDraggingMap && Vector3.Distance(dragStartPos, mousePos) > 10f)
            {
                SelectInDragBox();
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
        Rect dragRect = GetScreenRect(dragStartPos, mousePos);

        foreach (var u in allUnits)
        {
            if (u.teamId == playerTeam && !u.IsDead)
            {
                Vector3 screenPos = Camera.main.WorldToScreenPoint(u.transform.position);
                if (dragRect.Contains(screenPos))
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

                // Check if clicked friendly building (e.g. TownCenter / Barracks)
                Building friendlyBuilding = hit.collider.GetComponentInParent<Building>();
                if (friendlyBuilding != null)
                {
                    foreach (var u in selectedUnits)
                    {
                        if (u != null)
                        {
                            Vector3 boundaryPoint = hit.collider.ClosestPoint(u.transform.position);
                            Vector3 stopPos = Vector3.MoveTowards(boundaryPoint, u.transform.position, 0.8f);
                            u.MoveTo(stopPos);
                        }
                    }
                    return;
                }

                // Otherwise move to ground position
                Vector3 targetPos = hit.point;
                foreach (var u in selectedUnits)
                {
                    if (u != null) u.MoveTo(targetPos);
                }
            }
        }
    }

    public void DeselectAll()
    {
        selectedUnits.Clear();
        SelectedBuilding = null;
        SelectedResourceNode = null;
        SelectedEnemyUnit = null;
        SelectedObelisk = null;
    }

    private Rect GetScreenRect(Vector3 screenPos1, Vector3 screenPos2)
    {
        screenPos1.y = Screen.height - screenPos1.y;
        screenPos2.y = Screen.height - screenPos2.y;

        Vector3 topLeft = Vector3.Min(screenPos1, screenPos2);
        Vector3 bottomRight = Vector3.Max(screenPos1, screenPos2);

        return Rect.MinMaxRect(topLeft.x, topLeft.y, bottomRight.x, bottomRight.y);
    }
}
