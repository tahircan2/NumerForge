using System.Collections.Generic;
using UnityEngine;
using RTS.Units;
using RTS.Resources;

namespace RTS.Core
{
    public class SelectionManager : MonoBehaviour
    {
        public static SelectionManager Instance { get; private set; }

        public LayerMask clickableLayers;
        public string playerTeam = "Player1";

        private List<Unit> selectedUnits = new List<Unit>();
        public IReadOnlyList<Unit> SelectedUnits => selectedUnits;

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
        }

        private void Update()
        {
            HandleSelectionInput();
            HandleCommandInput();
        }

        private void HandleSelectionInput()
        {
            if (Input.GetMouseButtonDown(0))
            {
                dragStartPos = Input.mousePosition;
                isDragging = true;
                SelectUnderCursor();
            }

            if (Input.GetMouseButtonUp(0))
            {
                if (isDragging && Vector3.Distance(dragStartPos, Input.mousePosition) > 10f)
                {
                    SelectInDragBox();
                }
                isDragging = false;
            }
        }

        private void SelectUnderCursor()
        {
            DeselectAll();
            Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out RaycastHit hit, 100f, clickableLayers))
            {
                Unit unit = hit.collider.GetComponentInParent<Unit>();
                if (unit != null && unit.teamId == playerTeam)
                {
                    selectedUnits.Add(unit);
                    Debug.Log($"[SelectionManager] Selected single unit: {unit.unitType}");
                }
            }
        }

        private void SelectInDragBox()
        {
            DeselectAll();
            Unit[] allUnits = FindObjectsOfType<Unit>();
            Rect dragRect = GetScreenRect(dragStartPos, Input.mousePosition);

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

        private void HandleCommandInput()
        {
            if (Input.GetMouseButtonDown(1) && selectedUnits.Count > 0)
            {
                Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out RaycastHit hit, 100f))
                {
                    // Check if clicked enemy unit
                    Unit enemyUnit = hit.collider.GetComponentInParent<Unit>();
                    if (enemyUnit != null && enemyUnit.teamId != playerTeam)
                    {
                        foreach (var u in selectedUnits)
                        {
                            u.Attack(enemyUnit);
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

                    // Otherwise move to ground position
                    Vector3 targetPos = hit.point;
                    foreach (var u in selectedUnits)
                    {
                        u.MoveTo(targetPos);
                    }
                }
            }
        }

        public void DeselectAll()
        {
            selectedUnits.Clear();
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
}
