using PrimeTween;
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

    [Header("Rotation")]
    public float rotateSpeed = 90f; // Q/E, degrees per second around the ground point at screen centre; Home resets

    [Header("Zoom")]
    public float zoomStep = 4f; // metres along the view ray per wheel notch
    private const float ZoomSmoothing = 14f;
    private float zoomRemaining;
    private Vector3 zoomDir;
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
            Camera.onPreCull += FitShadowDistance; // not Update: must hold while the controller is disabled (benchmark)
        }

        if (GridManager.Instance != null && GridManager.Instance.Context != null)
        {
            UpdateBoundsFromContext(GridManager.Instance.Context);
        }
    }

    private void OnDestroy() => Camera.onPreCull -= FitShadowDistance;

    private int shadowTier = -1;
    private float tierShadowDistance;

    // OPT-01: the tier's shadow distance is a ceiling; the far ground under the top screen corners is all that can receive
    // a visible shadow, so cascades past it only waste resolution and caster draws.
    private void FitShadowDistance(Camera c)
    {
        if (c != cam) return;
        int tier = QualitySettings.GetQualityLevel();
        if (tier != shadowTier) { shadowTier = tier; tierShadowDistance = QualitySettings.shadowDistance; }
        float reach = 0f;
        for (int x = 0; x <= 1; x++)
        {
            if (!groundPlane.Raycast(cam.ViewportPointToRay(new Vector3(x, 1f, 0f)), out float d)) { reach = tierShadowDistance; break; }
            reach = Mathf.Max(reach, d * 1.1f);
        }
        float target = Mathf.Min(tierShadowDistance, reach);
        if (Mathf.Abs(QualitySettings.shadowDistance - target) > 0.5f) QualitySettings.shadowDistance = target;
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

        // Keep the frustum's far corners (at max zoom) inside the mountain ring's outer edge. Conservative: far-edge
        // lateral extent is taken at the ground distance of the top ray, not along the slanted ray.
        if (cam == null) cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;
        if (cam != null)
        {
            const float pitch = 50f;
            float vHalf = cam.fieldOfView * 0.5f;
            float far = maxHeight / Mathf.Tan(Mathf.Max(pitch - vHalf, 1f) * Mathf.Deg2Rad);
            float lateral = far * Mathf.Tan(vHalf * Mathf.Deg2Rad) * cam.aspect;
            float ringW = MapVisualBuilder.RingWidthFor(context.Width, context.Height);
            maxBounds.x = Mathf.Min(maxBounds.x, halfW + Mathf.Max(ringW - lateral, 0f));
            minBounds.x = Mathf.Max(minBounds.x, -maxBounds.x);
            maxBounds.y = Mathf.Min(maxBounds.y, halfH + ringW - far);
            var cull = new float[32]; // 0 = use far clip
            cull[WorldDecorator.DetailLayer] = maxHeight * 3f; // flowers/mushrooms/pebbles vanish past the visible ground at max zoom-out
            cam.layerCullDistances = cull;
        }

        // Fog only dissolves the ring: ~0.1/maxHeight keeps >= 90% visibility out to ~3x camera height.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.1f / maxHeight;
        Debug.Log($"[RTSCameraController] Map {context.Width}x{context.Height}: maxHeight={maxHeight:F1}f, moveSpeed={moveSpeed:F1}f");
    }

    // Aggregated shake: impacts add to one trauma value that decays, so a barrage never stacks offsets or restarts jumps.
    private const float ShakeMaxOffset = 0.6f, ShakeRange = 60f;
    private float trauma;
    private Vector3 shakeApplied;
    private Tween traumaTween, focusTween;

    public void Shake(Vector3 worldPos, float strength)
    {
        if (GameSettings.ReducedMotion) return;
        float d = Vector3.Distance(new Vector3(worldPos.x, 0f, worldPos.z), new Vector3(transform.position.x, 0f, transform.position.z));
        float add = strength * Mathf.Clamp01(1f - d / ShakeRange);
        if (add <= 0.01f) return;
        trauma = Mathf.Min(1f, trauma + add);
        traumaTween.Stop();
        traumaTween = Tween.Custom(this, new TweenSettings<float>(trauma, 0f, PrimeTweenDefaults.World(PrimeTweenDefaults.Camera + 0.3f, Ease.Linear)),
            (c, v) => c.trauma = v);
    }

    private void LateUpdate()
    {
        if (GameSettings.ReducedMotion) { traumaTween.Stop(); trauma = 0f; }
        if (trauma <= 0f) return;
        shakeApplied = Random.insideUnitSphere * (trauma * trauma * ShakeMaxOffset);
        transform.position += shakeApplied;
    }

    public void FocusOnPosition(Vector3 targetWorldPos, bool smooth = false)
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;

        float gy = MapVisualBuilder.GetTerrainHeightAtWorld(targetWorldPos);
        float yaw = transform.eulerAngles.y;
        Vector3 targetPos = new Vector3(targetWorldPos.x, gy + 20f, targetWorldPos.z) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, -17f);

        targetPos.x = Mathf.Clamp(targetPos.x, minBounds.x, maxBounds.x);
        targetPos.z = Mathf.Clamp(targetPos.z, minBounds.y, maxBounds.y);
        targetPos.y = Mathf.Clamp(targetPos.y, minHeight, maxHeight);

        transform.rotation = Quaternion.Euler(50f, yaw, 0f);
        focusTween.Stop();
        zoomRemaining = 0f;
        if (!smooth || GameSettings.ReducedMotion) { transform.position = targetPos; return; }
        Vector3 from = transform.position;
        focusTween = Tween.Custom(this, new TweenSettings<float>(0f, 1f, PrimeTweenDefaults.World(PrimeTweenDefaults.Camera, Ease.InOutQuad)),
            (c, k) => c.transform.position = Vector3.Lerp(from, targetPos, k));
    }

    private bool UserMoving() =>
        IsDraggingMap || (Mouse.current != null && Mathf.Abs(Mouse.current.scroll.ReadValue().y) > 0.01f)
        || (Keyboard.current != null && !SelectionManager.IsTypingInField &&
            (Keyboard.current.wKey.isPressed || Keyboard.current.aKey.isPressed || Keyboard.current.sKey.isPressed || Keyboard.current.dKey.isPressed
             || Keyboard.current.qKey.isPressed || Keyboard.current.eKey.isPressed));

    private void Update()
    {
        // Undo last frame's shake before input reads the position, so shake never accumulates into the camera.
        transform.position -= shakeApplied;
        shakeApplied = Vector3.zero;
        if (focusTween.isAlive && UserMoving()) focusTween.Stop();
        if (EscMenuUI.IsOpen) return;
        HandleDragPanning();
        HandleRotation();
        HandleKeyboardMovement();
        HandleZoom();
    }

    private void HandleDragPanning()
    {
        if (Mouse.current == null || cam == null) return;

        bool rightPressedThisFrame = Mouse.current.rightButton.wasPressedThisFrame;
        bool middlePressedThisFrame = Mouse.current.middleButton.wasPressedThisFrame;

        // Right-drag pans unless a selected group is shaping its front (NAV-03b); middle-drag always pans.
        bool canRightDrag = !rightPressedThisFrame || !SelectionManager.RightDragShapesFront;

        // 1. Mouse down: initiate potential drag if not over UI
        if ((rightPressedThisFrame && canRightDrag) || middlePressedThisFrame)
        {
            if (DebugCheatManager.BlocksPointer || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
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

    private void HandleRotation()
    {
        var kb = Keyboard.current;
        if (kb == null || cam == null || SelectionManager.IsTypingInField) return;
        float delta = 0f;
        if (kb.qKey.isPressed) delta -= rotateSpeed * Time.unscaledDeltaTime;
        if (kb.eKey.isPressed) delta += rotateSpeed * Time.unscaledDeltaTime;
        if (kb.homeKey.wasPressedThisFrame) delta = -Mathf.DeltaAngle(0f, transform.eulerAngles.y);
        if (Mathf.Abs(delta) < 0.001f) return;

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!groundPlane.Raycast(ray, out float enter)) return;
        transform.RotateAround(ray.GetPoint(enter), Vector3.up, delta);
        Vector3 pos = transform.position;
        pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
        pos.z = Mathf.Clamp(pos.z, minBounds.y, maxBounds.y);
        transform.position = pos;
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
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) move.x -= 1f;
        }

        // Optional mouse edge scroll (if explicitly re-enabled)
        if (GameSettings.EdgeScroll && Application.isFocused && Mouse.current != null && !IsDraggingMap)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            if (mousePos.y >= Screen.height - edgeScrollMargin) move.z += 1f;
            if (mousePos.y <= edgeScrollMargin) move.z -= 1f;
            if (mousePos.x >= Screen.width - edgeScrollMargin) move.x += 1f;
            if (mousePos.x <= edgeScrollMargin) move.x -= 1f;
        }

        if (move.sqrMagnitude > 0.01f)
        {
            move = Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * move.normalized;
            pos += move * moveSpeed * GameSettings.CameraSpeed * Time.deltaTime;
            pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
            pos.z = Mathf.Clamp(pos.z, minBounds.y, maxBounds.y);
            transform.position = pos;
        }
    }

    private void HandleZoom()
    {
        if (Mouse.current == null) return;
        if (DebugCheatManager.BlocksPointer || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())) return;

        // Windows reports 120 per wheel notch, other platforms ~1: one notch = one zoom step either way.
        float scrollY = Mouse.current.scroll.ReadValue().y;
        if (Mathf.Abs(scrollY) > 0.01f && cam != null)
        {
            float notches = Mathf.Abs(scrollY) >= 10f ? scrollY / 120f : Mathf.Sign(scrollY) * Mathf.Min(Mathf.Abs(scrollY), 1f);
            // Zoom along the cursor ray so the ground point under the cursor stays put.
            zoomDir = cam.ScreenPointToRay(Mouse.current.position.ReadValue()).direction;
            zoomRemaining += notches * zoomStep;
        }

        if (Mathf.Abs(zoomRemaining) < 0.01f) { zoomRemaining = 0f; return; }

        float move = zoomRemaining * (1f - Mathf.Exp(-ZoomSmoothing * Time.unscaledDeltaTime));
        zoomRemaining -= move;
        Vector3 newPos = transform.position + zoomDir * move;

        // Clamp height strictly between minHeight and maxHeight
        if (newPos.y < minHeight || newPos.y > maxHeight)
        {
            float clamped = Mathf.Clamp(newPos.y, minHeight, maxHeight);
            newPos = transform.position + zoomDir * ((clamped - transform.position.y) / zoomDir.y);
            zoomRemaining = 0f;
        }

        newPos.x = Mathf.Clamp(newPos.x, minBounds.x, maxBounds.x);
        newPos.z = Mathf.Clamp(newPos.z, minBounds.y, maxBounds.y);
        transform.position = newPos;
    }
}
