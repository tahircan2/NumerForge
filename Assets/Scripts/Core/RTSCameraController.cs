using UnityEngine;
using UnityEngine.InputSystem;

public class RTSCameraController : MonoBehaviour
{
    [Header("Movement")]
    public float moveSpeed = 20f;
    public float edgeScrollMargin = 10f;
    public bool enableEdgeScroll = true;

    [Header("Zoom")]
    public float zoomSpeed = 10f;
    public float minZoom = 5f;
    public float maxZoom = 45f;

    [Header("Bounds Clamp")]
    public Vector2 minBounds = new Vector2(-25f, -25f);
    public Vector2 maxBounds = new Vector2(25f, 25f);

    private Camera cam;

    private void Start()
    {
        cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;
        if (cam != null) cam.farClipPlane = 1000f;
    }

    private void Update()
    {
        HandleMovement();
        HandleZoom();
    }

    private void HandleMovement()
    {
        Vector3 pos = transform.position;
        Vector3 move = Vector3.zero;

        // Keyboard input
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) move.z += 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) move.z -= 1f;
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) move.x += 1f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) move.x -= 1f;
        }

        // Mouse edge scroll
        if (enableEdgeScroll && Mouse.current != null)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            if (mousePos.y >= Screen.height - edgeScrollMargin) move.z += 1f;
            if (mousePos.y <= edgeScrollMargin) move.z -= 1f;
            if (mousePos.x >= Screen.width - edgeScrollMargin) move.x += 1f;
            if (mousePos.x <= edgeScrollMargin) move.x -= 1f;
        }

        pos += move.normalized * moveSpeed * Time.deltaTime;
        pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
        pos.z = Mathf.Clamp(pos.z, minBounds.y, maxBounds.y);

        transform.position = pos;
    }

    private void HandleZoom()
    {
        if (Mouse.current == null) return;

        float scrollY = Mouse.current.scroll.ReadValue().y;
        if (Mathf.Abs(scrollY) > 0.01f)
        {
            float scroll = scrollY * 0.01f;
            if (cam != null && cam.orthographic)
            {
                cam.orthographicSize = Mathf.Clamp(cam.orthographicSize - scroll * zoomSpeed, minZoom, maxZoom);
            }
            else
            {
                Vector3 pos = transform.position;
                pos.y = Mathf.Clamp(pos.y - scroll * zoomSpeed * 2f, minZoom, maxZoom);
                transform.position = pos;
            }
        }
    }
}
