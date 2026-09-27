using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class RTSCameraController : MonoBehaviour
{
    private static RTSCameraController instance;
    public static RTSCameraController Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<RTSCameraController>();
            return instance;
        }
        private set => instance = value;
    }

    public static bool IsDraggingMap { get; private set; }

    [Header("Movement")]
    public float moveSpeed = 20f;
    public float edgeScrollMargin = 10f;
    public bool enableEdgeScroll = false; // Disabled by default per user request

    [Header("Zoom")]
    public float zoomSpeed = 45f;
    public float minHeight = 8f;
    public float maxHeight = 26f;

    [Header("Bounds Clamp")]
    public Vector2 minBounds = new Vector2(-22f, -28f);
    public Vector2 maxBounds = new Vector2(22f, 18f);

    private Camera cam;
    private Plane groundPlane = new Plane(Vector3.up, Vector3.zero);

    private bool isTrackingDrag;
    private Vector2 dragStartScreenPos;
    private Vector3 dragStartGroundPos;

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
        cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;
        if (cam != null)
        {
            cam.farClipPlane = 1000f;
            cam.nearClipPlane = 0.3f;
        }

        if (GridManager.Instance != null && GridManager.Instance.Context != null)
        {
            UpdateBoundsFromContext(GridManager.Instance.Context);
        }
    }

    public void UpdateBoundsFromContext(MapRuntimeContext context)
    {
        if (context == null) return;
        float halfW = context.Width * context.CellSize * 0.5f;
        float halfH = context.Height * context.CellSize * 0.5f;
        // Allow panning across the full playable map with offset for isometric tilt
        minBounds = new Vector2(-halfW - 5f, -halfH - 15f);
        maxBounds = new Vector2(halfW + 5f, halfH + 5f);

        // P2-4: Dynamically scale zoom ceiling and pan speed to map size
        // Small (112): maxHeight=26, speed=20 | Large (256+): maxHeight=45, speed=35
        float mapDiagonal = Mathf.Sqrt(context.Width * context.Width + context.Height * context.Height);
        float t = Mathf.InverseLerp(112f, 288f, mapDiagonal);
        maxHeight = Mathf.Lerp(26f, 45f, t);
        moveSpeed = Mathf.Lerp(20f, 35f, t);
        Debug.Log($"[RTSCameraController] Map {context.Width}x{context.Height}: maxHeight={maxHeight:F1}f, moveSpeed={moveSpeed:F1}f");
    }

    public void FocusOnPosition(Vector3 targetWorldPos)
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;

        float gy = MapVisualBuilder.GetTerrainHeightAtWorld(targetWorldPos);
        Vector3 targetPos = new Vector3(targetWorldPos.x, gy + 20f, targetWorldPos.z - 17f);

        targetPos.x = Mathf.Clamp(targetPos.x, minBounds.x, maxBounds.x);
        targetPos.z = Mathf.Clamp(targetPos.z, minBounds.y, maxBounds.y);
        targetPos.y = Mathf.Clamp(targetPos.y, minHeight, maxHeight);

        transform.position = targetPos;
        transform.rotation = Quaternion.Euler(50f, 0f, 0f);
    }

    private void Update()
    {
        if (EscMenuUI.IsOpen) return;
        HandleDragPanning();
        HandleKeyboardMovement();
        HandleZoom();
    }

    private void HandleDragPanning()
    {
        if (Mouse.current == null || cam == null) return;

        bool rightPressedThisFrame = Mouse.current.rightButton.wasPressedThisFrame;
        bool middlePressedThisFrame = Mouse.current.middleButton.wasPressedThisFrame;

        // Right-drag panning is allowed anytime (click moves units, drag pans the map)
        bool canRightDrag = true;

        // 1. Mouse down: initiate potential drag if not over UI
        if ((rightPressedThisFrame && canRightDrag) || middlePressedThisFrame)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                isTrackingDrag = false;
                IsDraggingMap = false;
                return;
            }

            dragStartScreenPos = Mouse.current.position.ReadValue();
            Ray ray = cam.ScreenPointToRay(dragStartScreenPos);
            if (groundPlane.Raycast(ray, out float enter))
            {
                dragStartGroundPos = ray.GetPoint(enter);
                isTrackingDrag = true;
                IsDraggingMap = false;
            }
        }

        // 2. Mouse held: drag camera across ground
        bool isHeld = (Mouse.current.rightButton.isPressed && canRightDrag) || Mouse.current.middleButton.isPressed;
        if (isTrackingDrag && isHeld)
        {
            Vector2 currentScreenPos = Mouse.current.position.ReadValue();
            float dist = Vector2.Distance(dragStartScreenPos, currentScreenPos);

            if (dist > 8f)
            {
                IsDraggingMap = true;
                Ray ray = cam.ScreenPointToRay(currentScreenPos);
                if (groundPlane.Raycast(ray, out float enter))
                {
                    Vector3 currentGround = ray.GetPoint(enter);
                    Vector3 worldDelta = dragStartGroundPos - currentGround;

                    Vector3 pos = transform.position + worldDelta;
                    pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
                    pos.z = Mathf.Clamp(pos.z, minBounds.y, maxBounds.y);
                    pos.y = Mathf.Clamp(pos.y, minHeight, maxHeight);
                    transform.position = pos;

                    // Re-anchor to keep 1:1 ground lock under cursor
                    Ray reRay = cam.ScreenPointToRay(currentScreenPos);
                    if (groundPlane.Raycast(reRay, out float reEnter))
                    {
                        dragStartGroundPos = reRay.GetPoint(reEnter);
                    }
                }
            }
        }

        // 3. Mouse released: end drag
        bool rightReleased = Mouse.current.rightButton.wasReleasedThisFrame;
        bool middleReleased = Mouse.current.middleButton.wasReleasedThisFrame;
        if (rightReleased || middleReleased)
        {
            isTrackingDrag = false;
            // Delay clearing IsDraggingMap slightly or clear after update
            IsDraggingMap = false;
        }
    }

    private void HandleKeyboardMovement()
    {
        Vector3 pos = transform.position;
        Vector3 move = Vector3.zero;

        // Keyboard input
        if (Keyboard.current != null && !SelectionManager.IsTypingInField)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) move.z += 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) move.z -= 1f;
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) move.x += 1f;
            if ((Keyboard.current.aKey.isPressed && !SelectionManager.AttackMoveArmed) || Keyboard.current.leftArrowKey.isPressed) move.x -= 1f;
        }

        // Optional mouse edge scroll (if explicitly re-enabled)
        if (enableEdgeScroll && Mouse.current != null && !IsDraggingMap)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            if (mousePos.y >= Screen.height - edgeScrollMargin) move.z += 1f;
            if (mousePos.y <= edgeScrollMargin) move.z -= 1f;
            if (mousePos.x >= Screen.width - edgeScrollMargin) move.x += 1f;
            if (mousePos.x <= edgeScrollMargin) move.x -= 1f;
        }

        if (move.sqrMagnitude > 0.01f)
        {
            pos += move.normalized * moveSpeed * Time.deltaTime;
            pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
            pos.z = Mathf.Clamp(pos.z, minBounds.y, maxBounds.y);
            transform.position = pos;
        }
    }

    private void HandleZoom()
    {
        if (Mouse.current == null) return;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        float scrollY = Mouse.current.scroll.ReadValue().y;
        if (Mathf.Abs(scrollY) > 0.01f)
        {
            float scroll = scrollY * 0.01f;
            Vector3 forward = transform.forward;

            Vector3 newPos = transform.position + forward * (scroll * zoomSpeed);

            // Clamp height strictly between minHeight and maxHeight
            if (newPos.y < minHeight)
            {
                float factor = (minHeight - transform.position.y) / forward.y;
                newPos = transform.position + forward * factor;
            }
            else if (newPos.y > maxHeight)
            {
                float factor = (maxHeight - transform.position.y) / forward.y;
                newPos = transform.position + forward * factor;
            }

            newPos.x = Mathf.Clamp(newPos.x, minBounds.x, maxBounds.x);
            newPos.z = Mathf.Clamp(newPos.z, minBounds.y, maxBounds.y);
            transform.position = newPos;
        }
    }
}
