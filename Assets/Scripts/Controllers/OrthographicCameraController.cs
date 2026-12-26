using UnityEngine;

/// The view of the station. It looks at one spot on the floor, from one side of eight, from near or far.
public class OrthographicCameraController : MonoBehaviour
{
    public static OrthographicCameraController Instance;

    private Camera cam;

    [Header("Movement")]
    public float moveSpeed = 20f;

    [Header("Rotation")]
    public float rotationTime = 0.15f;

    [Header("Zoom Settings")]
    public float zoomSpeed = 2f;
    public float minZoom = 5f;
    public float maxZoom = 50f;

    private const float FloorHeight = 1f;
    private const float Distance = 50f;
    private const float RoomAroundStation = 16f;

    private Vector3 pivot;
    private float pitch, yaw, yawFrom, yawTo, turning = 1f, zoom;
    private Bounds station;
    private bool hasStation;

    private Vector2 rightDragStart, rightDragLast;
    private bool isTrackingRightDrag, isRightDragPanning;

    /// What the view is looking at, from where, and how close: kept in the save.
    public Vector4 View
    {
        get => new Vector4(pivot.x, pivot.z, yawTo, zoom);
        set
        {
            pivot = new Vector3(value.x, FloorHeight, value.y);
            yaw = yawFrom = yawTo = value.z;
            turning = 1f;
            zoom = Mathf.Clamp(value.w, minZoom, maxZoom);
            Place();
        }
    }

    private void Awake()
    {
        Instance = this;
        cam = GetComponent<Camera>();
        pitch = transform.eulerAngles.x;
        yaw = yawFrom = yawTo = transform.eulerAngles.y;
        zoom = cam.orthographicSize;
        new Plane(Vector3.up, new Vector3(0f, FloorHeight, 0f)).Raycast(new Ray(transform.position, transform.forward), out float d);
        pivot = transform.position + transform.forward * d;
    }

    private void OnEnable() => ExpansionManager.OnExpansionBuilt += MeasureStation;
    private void OnDisable() => ExpansionManager.OnExpansionBuilt -= MeasureStation;
    private void Start() => MeasureStation();

    /// The view can't be lost in the dark: it stays on the floor there is, or just off its edge.
    private void MeasureStation()
    {
        hasStation = false;
        foreach (GameObject floor in GameObject.FindGameObjectsWithTag("BuildableFlooring"))
        {
            if (!floor.TryGetComponent(out Renderer r)) continue;
            if (hasStation) station.Encapsulate(r.bounds); else station = r.bounds;
            hasStation = true;
        }
    }

    private void Update()
    {
        if (!UIController.IsCameraInputBlockedByMenu)
        {
            HandleKeys();
            if (!Web.Touch) { HandleMousePan(); HandleZoom(); }
        }
        else
        {
            isTrackingRightDrag = isRightDragPanning = false;
        }

        if (turning < 1f)
        {
            turning = Mathf.Min(1f, turning + Time.unscaledDeltaTime / Mathf.Max(0.01f, rotationTime));
            yaw = Mathf.Lerp(yawFrom, yawTo, turning * turning * (3f - 2f * turning));
        }
    }

    private void LateUpdate() => Place();

    private void Place()
    {
        if (hasStation)
        {
            pivot.x = Mathf.Clamp(pivot.x, station.min.x - RoomAroundStation, station.max.x + RoomAroundStation);
            pivot.z = Mathf.Clamp(pivot.z, station.min.z - RoomAroundStation, station.max.z + RoomAroundStation);
        }

        // Upright, a phone would show a thin slice of the station, so it stands further back.
        float upright = Mathf.Max(1f, 0.9f * Screen.height / Mathf.Max(1, Screen.width));
        float half = zoom * upright * Mathf.Lerp(1f, 1.45f, Web.Opening);
        cam.orthographicSize = half;

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        transform.SetPositionAndRotation(pivot - rotation * Vector3.forward * Mathf.Max(Distance, half + 16f), rotation);
    }

    public void Turn(float angle)
    {
        yawFrom = yaw;
        yawTo += angle;
        turning = 0f;
    }

    /// Moves the view so that what was under one spot on the screen is now under another.
    public void Slide(Vector2 from, Vector2 to)
    {
        pivot += Ground(from) - Ground(to);
        Place();
    }

    /// Brings the view closer or further about one spot on the screen.
    public void Pinch(float by, Vector2 about)
    {
        Vector3 before = Ground(about);
        zoom = Mathf.Clamp(zoom * by, minZoom, maxZoom);
        Place();
        pivot += before - Ground(about);
        Place();
    }

    public Vector3 Ground(Vector2 screenPosition)
    {
        PointerDragUtility.TryGetGroundPlanePoint(cam, screenPosition, out Vector3 point, FloorHeight);
        return point;
    }

    private void HandleKeys()
    {
        float xInput = 0f;
        float zInput = 0f;

        if (Input.GetKey(KeyCode.W)) zInput = 1f;
        if (Input.GetKey(KeyCode.S)) zInput = -1f;
        if (Input.GetKey(KeyCode.A)) xInput = -1f;
        if (Input.GetKey(KeyCode.D)) xInput = 1f;

        if (xInput != 0f || zInput != 0f)
        {
            pivot += Quaternion.Euler(0f, yaw, 0f) * new Vector3(xInput, 0f, zInput).normalized * (moveSpeed * Time.deltaTime);
        }

        if (turning >= 1f && !isRightDragPanning)
        {
            if (Input.GetKeyDown(KeyCode.Q)) Turn(45f);
            else if (Input.GetKeyDown(KeyCode.E)) Turn(-45f);
        }
    }

    private void HandleMousePan()
    {
        Vector2 at = Input.mousePosition;

        if (Input.GetMouseButtonDown(1))
        {
            isTrackingRightDrag = !PointerUiUtility.IsPointerOverBlockingUi();
            isRightDragPanning = false;
            rightDragStart = rightDragLast = at;
        }

        if (!Input.GetMouseButton(1))
        {
            isTrackingRightDrag = isRightDragPanning = false;
            return;
        }

        if (!isTrackingRightDrag || !isRightDragPanning && !PointerDragUtility.HasExceededDragThreshold(rightDragStart, at))
        {
            return;
        }

        isRightDragPanning = true;
        Slide(rightDragLast, at);
        rightDragLast = at;
    }

    private void HandleZoom()
    {
        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) <= 0.01f || PointerUiUtility.IsPointerOverScrollableUi())
        {
            return;
        }

        zoom = Mathf.Clamp(zoom + (scroll > 0 ? -zoomSpeed : zoomSpeed), minZoom, maxZoom);
    }
}
