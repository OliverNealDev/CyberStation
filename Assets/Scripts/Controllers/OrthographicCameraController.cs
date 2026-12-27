using System.Collections;
using UnityEngine;

public class OrthographicCameraController : MonoBehaviour
{
    private Camera cam;

    [Header("Movement")]
    public float moveSpeed = 20f;
    
    [Header("Rotation")]
    public float rotationTime = 0.15f;
    private bool isRotating = false;
    private Coroutine rotationCoroutine;

    [Header("Zoom Settings")]
    public float zoomSpeed = 2f;
    public float minZoom = 5f; 
    public float maxZoom = 50f;

    private Vector2 rightDragStartScreenPosition;
    private Vector2 lastRightDragScreenPosition;
    private float rightDragPlaneHeight;
    private bool isTrackingRightDrag;
    private bool isRightDragPanning;
    private float zoom;

    private void Start()
    {
        cam = GetComponent<Camera>();
        if (cam == null)
        {
            cam = Camera.main; 
        }

        zoom = cam.orthographicSize;
    }

    // The page's picture shows the station from further off, and the camera comes in from there as play starts.
    private void LateUpdate()
    {
        cam.orthographicSize = zoom * Mathf.Lerp(1f, 1.45f, Web.Opening);
    }

    private void Update()
    {
        if (UIController.IsCameraInputBlockedByMenu)
        {
            EndRightDragTracking();
            CancelRotation();
            return;
        }

        HandleMovement();
        HandleMousePan();
        HandleZoom();

        if (!isRotating && !isRightDragPanning)
        {
            HandleRotation();
        }
    }

    private void HandleMovement()
    {
        float xInput = 0f;
        float zInput = 0f;

        if (Input.GetKey(KeyCode.W)) zInput = 1f;
        if (Input.GetKey(KeyCode.S)) zInput = -1f;
        if (Input.GetKey(KeyCode.A)) xInput = -1f;
        if (Input.GetKey(KeyCode.D)) xInput = 1f;

        Vector3 forward = transform.forward;
        forward.y = 0;
        forward.Normalize();

        Vector3 right = transform.right;
        right.y = 0;
        right.Normalize();

        Vector3 moveDir = (forward * zInput + right * xInput).normalized;
        transform.position += moveDir * moveSpeed * Time.deltaTime;
    }

    private void HandleRotation()
    {
        if (Input.GetKeyDown(KeyCode.Q))
        {
            StartRotation(45f);
        }
        else if (Input.GetKeyDown(KeyCode.E))
        {
            StartRotation(-45f);
        }
    }

    private void StartRotation(float angle)
    {
        CancelRotation();
        rotationCoroutine = StartCoroutine(RotateAroundCenter(angle));
    }

    private IEnumerator RotateAroundCenter(float angle)
    {
        isRotating = true;

        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
        Ray ray = new Ray(transform.position, transform.forward);
        
        Vector3 pivotPoint;
        if (groundPlane.Raycast(ray, out float distance))
        {
            pivotPoint = ray.GetPoint(distance);
        }
        else
        {
            pivotPoint = transform.position + transform.forward * 10f; 
        }

        Quaternion startRot = transform.rotation;
        Vector3 startPos = transform.position;
        
        Quaternion endRot = Quaternion.Euler(0, angle, 0) * startRot;
        Vector3 offset = startPos - pivotPoint;
        Vector3 endPos = pivotPoint + (Quaternion.Euler(0, angle, 0) * offset);

        float elapsed = 0f;
        while (elapsed < rotationTime)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / rotationTime);
            
            t = t * t * (3f - 2f * t);

            transform.position = Vector3.Lerp(startPos, endPos, t);
            transform.rotation = Quaternion.Lerp(startRot, endRot, t);
            
            yield return null;
        }

        transform.position = endPos;
        transform.rotation = endRot;

        rotationCoroutine = null;
        isRotating = false;
    }

    private void CancelRotation()
    {
        if (rotationCoroutine != null)
        {
            StopCoroutine(rotationCoroutine);
            rotationCoroutine = null;
        }

        isRotating = false;
    }

    private void HandleMousePan()
    {
        if (Input.GetMouseButtonDown(1))
        {
            BeginRightDragTracking();
        }

        if (Input.GetMouseButtonUp(1))
        {
            EndRightDragTracking();
            return;
        }

        if (!isTrackingRightDrag)
        {
            return;
        }

        Vector2 currentMousePosition = (Vector2)Input.mousePosition;
        if (!isRightDragPanning &&
            !PointerDragUtility.HasExceededDragThreshold(rightDragStartScreenPosition, currentMousePosition))
        {
            return;
        }

        Camera activeCamera = cam != null ? cam : Camera.main;
        if (activeCamera == null ||
            !PointerDragUtility.TryGetGroundPlanePoint(activeCamera, lastRightDragScreenPosition, out Vector3 previousWorldPosition, rightDragPlaneHeight) ||
            !PointerDragUtility.TryGetGroundPlanePoint(activeCamera, currentMousePosition, out Vector3 currentWorldPosition, rightDragPlaneHeight))
        {
            return;
        }

        isRightDragPanning = true;
        Vector3 panOffset = previousWorldPosition - currentWorldPosition;
        transform.position += panOffset;
        lastRightDragScreenPosition = currentMousePosition;
    }

    private void BeginRightDragTracking()
    {
        if (PointerUiUtility.IsPointerOverBlockingUi())
        {
            EndRightDragTracking();
            return;
        }

        Camera activeCamera = cam != null ? cam : Camera.main;
        if (!PointerDragUtility.TryGetGroundPlanePoint(activeCamera, (Vector2)Input.mousePosition, out Vector3 startWorldPosition))
        {
            EndRightDragTracking();
            return;
        }

        isTrackingRightDrag = true;
        isRightDragPanning = false;
        rightDragStartScreenPosition = (Vector2)Input.mousePosition;
        lastRightDragScreenPosition = rightDragStartScreenPosition;
        rightDragPlaneHeight = startWorldPosition.y;
    }

    private void EndRightDragTracking()
    {
        isTrackingRightDrag = false;
        isRightDragPanning = false;
    }

    private void HandleZoom()
    {
        if (PointerUiUtility.IsPointerOverScrollableUi())
        {
            return;
        }

        float scroll = Input.mouseScrollDelta.y;

        if (Mathf.Abs(scroll) > 0.01f)
        {
            if (cam.orthographic)
            {
                float zoomAmount = scroll > 0 ? -zoomSpeed : zoomSpeed;
                zoom = Mathf.Clamp(zoom + zoomAmount, minZoom, maxZoom);
            }
            else
            {
                Vector3 moveDir = transform.forward * (scroll > 0 ? 1 : -1);
                Vector3 targetPos = transform.position + (moveDir * zoomSpeed);

                if (targetPos.y >= minZoom && targetPos.y <= maxZoom)
                {
                    transform.position = targetPos;
                }
            }
        }
    }
}
