using UnityEngine;

namespace RTS.Core
{
    public class RTSCameraController : MonoBehaviour
    {
        [Header("Movement")]
        public float moveSpeed = 20f;
        public float edgeScrollMargin = 10f;
        public bool enableEdgeScroll = true;

        [Header("Zoom")]
        public float zoomSpeed = 10f;
        public float minZoom = 5f;
        public float maxZoom = 25f;

        [Header("Bounds Clamp")]
        public Vector2 minBounds = new Vector2(-15f, -15f);
        public Vector2 maxBounds = new Vector2(15f, 15f);

        private Camera cam;

        private void Start()
        {
            cam = GetComponent<Camera>();
            if (cam == null) cam = Camera.main;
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
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move.z += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move.z -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move.x += 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move.x -= 1f;

            // Mouse edge scroll
            if (enableEdgeScroll)
            {
                if (Input.mousePosition.y >= Screen.height - edgeScrollMargin) move.z += 1f;
                if (Input.mousePosition.y <= edgeScrollMargin) move.z -= 1f;
                if (Input.mousePosition.x >= Screen.width - edgeScrollMargin) move.x += 1f;
                if (Input.mousePosition.x <= edgeScrollMargin) move.x -= 1f;
            }

            pos += move.normalized * moveSpeed * Time.deltaTime;
            pos.x = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
            pos.z = Mathf.Clamp(pos.z, minBounds.y, maxBounds.y);

            transform.position = pos;
        }

        private void HandleZoom()
        {
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.01f)
            {
                if (cam.orthographic)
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
}
