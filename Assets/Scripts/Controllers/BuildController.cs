using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class BuildController : MonoBehaviour
{
    public static BuildController Instance;
    public static event Action OnBuildablesChanged;

    private const int MaterializerCostMultiplier = 10;

    public Material gridMaterial;
    public Material plainMaterial;
    public Material demolishHighlightMaterial; 

    public LayerMask buildFloorLayerMask; 
    public LayerMask demolishLayerMask;

    public float highlightPadding = 0.1f;

    private static readonly Color DecorationOverlayMinColor = new Color32(32, 32, 32, 255);
    private static readonly Color DecorationOverlayMaxColor = Color.green;

    [SerializeField] private bool _isBuildingMode = false;
    public bool isBuildingMode
    {
        get { return _isBuildingMode; }
        set
        {
            if (_isBuildingMode == value)
            {
                return;
            }

            _isBuildingMode = value;
            if (_isBuildingMode && HasBuildSelection && _isDemolishMode)
            {
                _isDemolishMode = false;
                ClearDemolishTarget();
            }

            if (!_isBuildingMode)
            {
                RemovePreviewObject();
            }

            RefreshModeState();
        }
    }

    [SerializeField] private bool _isDemolishMode = false;
    public bool isDemolishMode
    {
        get { return _isDemolishMode; }
        set
        {
            if (value && HasActiveBuildPreview)
            {
                return;
            }

            if (_isDemolishMode == value)
            {
                return;
            }

            _isDemolishMode = value;
            if (!_isDemolishMode)
            {
                ClearDemolishTarget();
            }

            RefreshModeState();
        }
    }

    public bool IsDecorationOverlayEnabled => showDecorationOverlay;
    public bool IsAnyBuildModeActive => isBuildContextActive || isBuildingMode || isDemolishMode || showDecorationOverlay;
    public bool HasActiveBuildPreview => isBuildingMode && HasBuildSelection;

    public GameObject selectedPreviewObject;
    public bool HasBuildSelection => objectBuildable != null && selectedPreviewObject != null;
    
    private GameObject previewObjectInstance;
    private ObjectBuildable objectBuildable; 
    private PlacedBuildable currentDemolishTarget;
    private GameObject demolishHighlightBox;

    private int objectRotation = 0; 
    private int placedMaterializerCount;
    private float defaultHighlightHeight = 5f;
    private Vector2Int currentPreviewGridPos;
    private Vector2Int currentPreviewSize = Vector2Int.one;
    private bool hasPreviewPlacement;
    private bool currentPreviewPlacementValid;
    private bool showDecorationOverlay;
    private bool isBuildContextActive;
    private GameObject decorationOverlay;
    private Mesh decorationMesh;
    private Vector3 spot;
    private Vector2Int step = Vector2Int.right;
    private Vector2Int? placedBefore;
    private Vector2 rightClickPressPosition;
    private bool isTrackingRightClickRotate;
    private bool didRightClickDrag;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        CreateDemolishHighlightBox();
        RefreshPlacedMaterializerCount();
        RefreshModeState();
    }

    void Update()
    {
        if (isBuildingMode)
        {
            HandleBuildPreview();
            if (!Web.Touch)
            {
                HandleBuildRotationInput();
            }
        }
        else
        {
            ResetRightClickRotateState();
        }

        if (!isDemolishMode)
        {
            ClearDemolishTarget();
        }
        else if (!Web.Touch)
        {
            UpdateDemolishTarget();
        }

        ShowBlockedSpot();

        // Fingers have buttons for this: nothing is placed or taken down by touching it.
        if (Web.Touch || !Hand.Down || IsPointerOverUI())
        {
            return;
        }

        if (isDemolishMode && currentDemolishTarget != null)
        {
            DemolishCurrentTarget();
            return;
        }

        if (isBuildingMode)
        {
            TryPlaceCurrentPreview();
        }
    }

    private void HandleBuildRotationInput()
    {
        if (Input.GetKeyDown(KeyCode.R))
        {
            RotatePreviewClockwise();
        }

        if (Input.GetMouseButtonDown(1))
        {
            isTrackingRightClickRotate = !IsPointerOverUI();
            didRightClickDrag = false;
            rightClickPressPosition = Hand.At;
        }

        if (isTrackingRightClickRotate &&
            !didRightClickDrag &&
            Input.GetMouseButton(1) &&
            PointerDragUtility.HasExceededDragThreshold(rightClickPressPosition, Hand.At))
        {
            didRightClickDrag = true;
        }

        if (!Input.GetMouseButtonUp(1))
        {
            return;
        }

        bool shouldRotate = isTrackingRightClickRotate &&
                            !didRightClickDrag &&
                            !IsPointerOverUI();

        ResetRightClickRotateState();

        if (shouldRotate)
        {
            RotatePreviewClockwise();
        }
    }

    private void HandleBuildPreview()
    {
        EnsurePreviewObject();

        if (previewObjectInstance == null)
        {
            ClearPreviewPlacement();
            return;
        }

        if (!TryGetBuildPreviewPlacement(out BuildPreviewPlacement placement))
        {
            ClearPreviewPlacement();
            return;
        }

        currentPreviewGridPos = placement.gridPos;
        currentPreviewSize = placement.size;
        hasPreviewPlacement = true;
        currentPreviewPlacementValid = placement.isValid;

        ApplyPreviewTransform(placement.gridPos, placement.size, placement.surfaceY);
    }

    private bool TryGetBuildSurfaceHit(out RaycastHit hitInfo)
    {
        hitInfo = default;

        if (Web.Touch)
        {
            return Physics.Raycast(new Vector3(spot.x, 50f, spot.z), Vector3.down, out hitInfo, 100f, buildFloorLayerMask, QueryTriggerInteraction.Ignore) &&
                   IsBuildSurface(hitInfo);
        }

        if (Camera.main == null || IsPointerOverUI())
        {
            return false;
        }

        Ray ray = Camera.main.ScreenPointToRay(Hand.At);
        return Physics.Raycast(ray, out hitInfo, Mathf.Infinity, buildFloorLayerMask, QueryTriggerInteraction.Ignore) &&
               IsBuildSurface(hitInfo);
    }

    private bool TryPlaceCurrentPreview()
    {
        if (objectBuildable == null)
        {
            return false;
        }

        if (previewObjectInstance == null ||
            !previewObjectInstance.activeSelf ||
            !hasPreviewPlacement ||
            !currentPreviewPlacementValid)
        {
            SoundEffectController.Play(SoundEffectId.BuildInvalid);
            return false;
        }

        int buildCost = GetBuildCost(objectBuildable);
        if (EconomyManager.Instance == null || EconomyManager.Instance.money < buildCost)
        {
            SoundEffectController.Play(SoundEffectId.BuildInvalid);
            return false;
        }

        EconomyManager.Instance.SpendMoney(buildCost);
        
        GameObject placedObject = Instantiate(selectedPreviewObject, previewObjectInstance.transform.position, previewObjectInstance.transform.rotation);
        PreviewableObject previewableObject = placedObject.GetComponent<PreviewableObject>();
        if (previewableObject != null)
        {
            previewableObject.ExitPreviewMode(buildCost);
        }
        
        PlacedBuildable pb = placedObject.AddComponent<PlacedBuildable>();
        pb.Initialize(objectBuildable, currentPreviewGridPos, currentPreviewSize, buildCost);

        GridManager.Instance.OccupyArea(currentPreviewGridPos.x, currentPreviewGridPos.y, currentPreviewSize.x, currentPreviewSize.y);
        SoundEffectController.Play(SoundEffectId.BuildPlaced);

        if (IsMaterializerBuildable(objectBuildable))
        {
            placedMaterializerCount++;
            NotifyBuildablesChanged();
        }

        if (ProgressionManager.Instance != null)
        {
            ProgressionManager.Instance.RecordBuildPlaced();
        }

        UpdateDecorationOverlayVisibility();
        Together.Changed();
        SaveManager.Changed();
        return true;
    }

    private void UpdateDemolishTarget()
    {
        if (Camera.main == null || IsPointerOverUI())
        {
            ClearDemolishTarget();
            return;
        }

        Ray ray = Camera.main.ScreenPointToRay(Hand.At);
        if (Physics.Raycast(ray, out RaycastHit hitInfo, Mathf.Infinity, demolishLayerMask))
        {
            PlacedBuildable hitTarget = hitInfo.collider.GetComponentInParent<PlacedBuildable>();

            if (hitTarget != null)
            {
                if (currentDemolishTarget != hitTarget)
                {
                    currentDemolishTarget = hitTarget;
                    UpdateDemolishHighlight();
                }
                return;
            }
        }

        ClearDemolishTarget();
    }

    private void ClearDemolishTarget()
    {
        if (currentDemolishTarget != null)
        {
            currentDemolishTarget = null;
        }

        if (demolishHighlightBox != null)
        {
            demolishHighlightBox.SetActive(false);
        }
    }

    private void CreateDemolishHighlightBox()
    {
        demolishHighlightBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(demolishHighlightBox.GetComponent<Collider>());
        demolishHighlightBox.GetComponent<Renderer>().material = demolishHighlightMaterial;
        demolishHighlightBox.SetActive(false);
    }

    private void DemolishCurrentTarget()
    {
        if (currentDemolishTarget == null)
        {
            return;
        }

        bool removedMaterializer = IsPlacedMaterializer(currentDemolishTarget);
        EconomyManager.Instance.AddMoney(currentDemolishTarget.cost, false);
        GridManager.Instance.VacateArea(currentDemolishTarget.gridPos.x, currentDemolishTarget.gridPos.y, currentDemolishTarget.size.x, currentDemolishTarget.size.y);
        Destroy(currentDemolishTarget.gameObject);
        SoundEffectController.Play(SoundEffectId.Demolish);

        if (removedMaterializer)
        {
            placedMaterializerCount = Mathf.Max(0, placedMaterializerCount - 1);
            NotifyBuildablesChanged();
        }

        currentDemolishTarget = null;
        demolishHighlightBox.SetActive(false);
        UpdateDecorationOverlayVisibility();
        Together.Changed();
        SaveManager.Changed();
    }

    private void UpdateDemolishHighlight()
    {
        if (currentDemolishTarget == null) return;

        demolishHighlightBox.SetActive(true);
        PutHighlight(currentDemolishTarget.size, currentDemolishTarget.transform.position);
    }

    private void PutHighlight(Vector2Int size, Vector3 targetPos)
    {
        float cellSize = GridManager.Instance.cellSize;
        
        float width = (size.x * cellSize) + highlightPadding;
        float depth = (size.y * cellSize) + highlightPadding;
        float height = defaultHighlightHeight + highlightPadding;

        demolishHighlightBox.transform.localScale = new Vector3(width, height, depth);
        
        demolishHighlightBox.transform.position = new Vector3(targetPos.x, targetPos.y + (height / 2f) - (highlightPadding / 2f), targetPos.z);
        
        demolishHighlightBox.transform.rotation = Quaternion.identity;
    }

    private bool TryGetTileSurfaceHit(Vector2Int gridPos, float approximateWorldY, out RaycastHit hitInfo)
    {
        Vector3 tileCenter = GridManager.Instance.GetWorldPositionCenter(gridPos.x, gridPos.y, approximateWorldY);
        Ray ray = new Ray(tileCenter + Vector3.up * 5f, Vector3.down);
        return Physics.Raycast(ray, out hitInfo, 10f, buildFloorLayerMask, QueryTriggerInteraction.Ignore) &&
               IsBuildSurface(hitInfo);
    }

    private bool IsBuildSurface(RaycastHit hitInfo)
    {
        return hitInfo.collider != null &&
               hitInfo.collider.CompareTag("BuildableFlooring");
    }

    private Vector2Int GetRotatedSize()
    {
        if (objectBuildable == null) return Vector2Int.one;
        
        if (objectRotation == 90 || objectRotation == 270)
        {
            return new Vector2Int(objectBuildable.size.y, objectBuildable.size.x);
        }
        return objectBuildable.size;
    }

    public void RefreshFloor() => UpdateFlooringMaterials(IsAnyBuildModeActive);

    private void UpdateFlooringMaterials(bool buildModeActive)
    {
        GameObject[] floorTiles = GameObject.FindGameObjectsWithTag("BuildableFlooring");
        Material targetMaterial = buildModeActive ? gridMaterial : plainMaterial;

        foreach (GameObject tile in floorTiles)
        {
            Renderer tileRenderer = tile.GetComponent<Renderer>();
            if (tileRenderer != null)
            {
                tileRenderer.sharedMaterial = targetMaterial;
            }
        }
    }
    
    public void RemovePreviewObject()
    {
        if (previewObjectInstance != null)
        {
            Destroy(previewObjectInstance);
            previewObjectInstance = null;
        }

        ClearPreviewPlacement();
        ResetRightClickRotateState();
    }

    public void ExitBuildModes()
    {
        SetBuildContextActive(false);
        HideDecorationOverlay();
        isBuildingMode = false;
        isDemolishMode = false;
    }

    public void ResumeBuildMode()
    {
        SetBuildContextActive(true);
        isBuildingMode = HasBuildSelection;
    }

    public void ToggleDecorationOverlay()
    {
        showDecorationOverlay = !showDecorationOverlay;
        RefreshModeState();
    }

    public void ChangePreviewObject(ObjectBuildable objectBuildable)
    {
        if (objectBuildable == null || objectBuildable.prefab == null)
        {
            return;
        }

        bool wasBuildingMode = isBuildingMode;
        
        if (previewObjectInstance != null)
        {
            Destroy(previewObjectInstance);
            previewObjectInstance = null;
        }

        selectedPreviewObject = objectBuildable.prefab;
        this.objectBuildable = objectBuildable;
        ClearPreviewPlacement();
        SetBuildContextActive(true);
        isDemolishMode = false;
        isBuildingMode = true;

        if (wasBuildingMode)
        {
            UpdateDecorationOverlayVisibility();
        }
    }

    public void RefreshLoadedBuildables()
    {
        RefreshPlacedMaterializerCount();
        NotifyBuildablesChanged();
        Together.Changed();
        RefreshModeState();
    }

    private void ClearPreviewPlacement()
    {
        hasPreviewPlacement = false;
        currentPreviewPlacementValid = false;

        if (previewObjectInstance != null && previewObjectInstance.activeSelf)
        {
            previewObjectInstance.SetActive(false);
        }
    }

    private bool IsPointerOverUI()
    {
        return PointerUiUtility.IsPointerOverBlockingUi();
    }

    private void EnsurePreviewObject()
    {
        if (previewObjectInstance != null || selectedPreviewObject == null)
        {
            return;
        }

        previewObjectInstance = Instantiate(selectedPreviewObject);

        PreviewableObject previewableObject = previewObjectInstance.GetComponent<PreviewableObject>();
        if (previewableObject != null)
        {
            previewableObject.EnterPreviewMode();
        }

        previewObjectInstance.SetActive(false);
    }

    private bool TryGetBuildPreviewPlacement(out BuildPreviewPlacement placement)
    {
        placement = default;

        if (!TryGetBuildSurfaceHit(out RaycastHit cursorHit))
        {
            return false;
        }

        Vector2Int size = GetRotatedSize();
        // A finger moves the middle of it. A mouse holds it by the corner.
        float cell = GridManager.Instance.cellSize * 0.5f;
        Vector3 corner = Web.Touch ? new Vector3((size.x - 1) * cell, 0f, (size.y - 1) * cell) : Vector3.zero;
        Vector2Int gridPos = GridManager.Instance.GetGridPosition(cursorHit.point - corner);

        if (!GridManager.Instance.IsAreaWithinBounds(gridPos.x, gridPos.y, size.x, size.y))
        {
            return false;
        }

        if (!TryGetFootprintSurfaceY(gridPos, size, cursorHit.point.y, out float surfaceY))
        {
            return false;
        }

        placement = new BuildPreviewPlacement
        {
            gridPos = gridPos,
            size = size,
            surfaceY = surfaceY,
            isValid = GridManager.Instance.IsAreaFree(gridPos.x, gridPos.y, size.x, size.y)
        };

        return true;
    }

    private void ApplyPreviewTransform(Vector2Int gridPos, Vector2Int size, float worldY)
    {
        if (previewObjectInstance == null)
        {
            return;
        }

        Vector3 previewPosition = GridManager.Instance.GetWorldPositionForArea(
            gridPos.x,
            gridPos.y,
            size.x,
            size.y,
            worldY);

        previewObjectInstance.transform.SetPositionAndRotation(
            previewPosition,
            Quaternion.Euler(0, objectRotation, 0));

        if (!previewObjectInstance.activeSelf)
        {
            previewObjectInstance.SetActive(true);
        }
    }

    private bool TryGetFootprintSurfaceY(Vector2Int startGridPos, Vector2Int size, float approximateWorldY, out float surfaceY)
    {
        surfaceY = 0f;

        for (int x = 0; x < size.x; x++)
        {
            for (int z = 0; z < size.y; z++)
            {
                if (!TryGetTileSurfaceHit(new Vector2Int(startGridPos.x + x, startGridPos.y + z), approximateWorldY, out RaycastHit tileHit))
                {
                    return false;
                }

                if (x == 0 && z == 0)
                {
                    surfaceY = tileHit.point.y;
                }
            }
        }

        return true;
    }

    private void RotatePreviewClockwise()
    {
        objectRotation += 90;
        if (objectRotation >= 360)
        {
            objectRotation = 0;
        }

        HandleBuildPreview();
    }

    private void ResetRightClickRotateState()
    {
        isTrackingRightClickRotate = false;
        didRightClickDrag = false;
    }

    /// One mesh with a square for every free tile, where there used to be an object for each.
    private void UpdateDecorationOverlayVisibility()
    {
        if (!ShouldShowDecorationOverlay())
        {
            if (decorationOverlay != null) decorationOverlay.SetActive(false);
            return;
        }

        if (decorationOverlay == null)
        {
            decorationMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            decorationOverlay = new GameObject("DecorationOverlay", typeof(MeshFilter), typeof(MeshRenderer));
            decorationOverlay.GetComponent<MeshFilter>().sharedMesh = decorationMesh;
            decorationOverlay.GetComponent<MeshRenderer>().material = new Material(Shader.Find("Sprites/Default"));
        }

        PlacedBuildable[] placedBuildables = FindObjectsByType<PlacedBuildable>(FindObjectsSortMode.None);
        List<Vector3> corners = new List<Vector3>();
        List<Color32> colours = new List<Color32>();
        List<int> faces = new List<int>();
        float half = GridManager.Instance.cellSize * 0.4625f;
        for (int x = 0; x < GridManager.Instance.width; x++)
        {
            for (int z = 0; z < GridManager.Instance.height; z++)
            {
                if (!GridManager.Instance.IsTileFree(x, z) ||
                    !TryGetAnyBuildSurfaceHit(new Vector2Int(x, z), out RaycastHit tileHit))
                {
                    continue;
                }

                Vector3 middle = GridManager.Instance.GetWorldPositionCenter(x, z, tileHit.point.y + 0.02f);
                float score = RatingManager.GetDecorationScoreAtPosition(middle, placedBuildables);
                Color32 colour = Color.Lerp(DecorationOverlayMinColor, DecorationOverlayMaxColor, Mathf.Clamp01(score / RatingManager.MaxDecorationScorePerPassenger)).linear;
                int first = corners.Count;
                corners.Add(middle + new Vector3(-half, 0f, -half));
                corners.Add(middle + new Vector3(-half, 0f, half));
                corners.Add(middle + new Vector3(half, 0f, half));
                corners.Add(middle + new Vector3(half, 0f, -half));
                for (int i = 0; i < 4; i++) colours.Add(colour);
                faces.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
        }

        decorationMesh.Clear();
        decorationMesh.SetVertices(corners);
        decorationMesh.SetColors(colours);
        decorationMesh.SetTriangles(faces, 0);
        decorationMesh.RecalculateBounds();
        decorationOverlay.SetActive(true);
    }

    private bool ShouldShowDecorationOverlay()
    {
        return showDecorationOverlay &&
               GridManager.Instance != null;
    }

    private void RefreshModeState()
    {
        UpdateFlooringMaterials(IsAnyBuildModeActive);
        UpdateDecorationOverlayVisibility();
    }

    private void SetBuildContextActive(bool isActive)
    {
        if (isBuildContextActive == isActive)
        {
            return;
        }

        isBuildContextActive = isActive;
        RefreshModeState();
    }

    private bool TryGetAnyBuildSurfaceHit(Vector2Int gridPos, out RaycastHit hitInfo)
    {
        hitInfo = default;

        if (GridManager.Instance == null)
        {
            return false;
        }

        Vector3 tileCenter = GridManager.Instance.GetWorldPositionCenter(gridPos.x, gridPos.y, 0f);
        Ray ray = new Ray(tileCenter + Vector3.up * 100f, Vector3.down);
        return Physics.Raycast(ray, out hitInfo, 200f, buildFloorLayerMask, QueryTriggerInteraction.Ignore) &&
               IsBuildSurface(hitInfo);
    }

    private void HideDecorationOverlay()
    {
        showDecorationOverlay = false;
        RefreshModeState();
    }

    // ---------- by finger: the thing stays where it's put until a button says so ----------

    public string PlacingName => objectBuildable != null ? objectBuildable.objectName : "";
    public int PlacingCost => GetBuildCost(objectBuildable);
    public bool CanPlace => isBuildingMode && hasPreviewPlacement && currentPreviewPlacementValid;
    public bool CanAfford => EconomyManager.Instance != null && EconomyManager.Instance.money >= PlacingCost;
    public bool HasDemolishTarget => currentDemolishTarget != null;
    public int DemolishRefund => currentDemolishTarget != null ? currentDemolishTarget.cost : 0;
    public void Rotate() { RotatePreviewClockwise(); if (!hasPreviewPlacement) SettleNear(spot); }
    public void Demolish() => DemolishCurrentTarget();

    /// Shows what was chosen at the nearest free place to a spot on the screen.
    public void StartNear(Vector2 screenPosition)
    {
        placedBefore = null;
        step = CameraRight();
        SettleNear(OrthographicCameraController.Instance.Ground(screenPosition));
    }

    public void Place()
    {
        Vector2Int from = currentPreviewGridPos, size = currentPreviewSize;
        if (!TryPlaceCurrentPreview()) return;

        // The next one goes beside it, carrying on the way the player was going, so a row takes one press each.
        if (placedBefore is Vector2Int before && (from.x == before.x) != (from.y == before.y))
            step = new Vector2Int(Math.Sign(from.x - before.x), Math.Sign(from.y - before.y));
        placedBefore = from;
        foreach (Vector2Int way in new[] { step, -step, new Vector2Int(step.y, step.x), new Vector2Int(-step.y, -step.x) })
        {
            Vector3 there = GridManager.Instance.GetWorldPositionForArea(from.x + way.x * size.x, from.y + way.y * size.y, size.x, size.y, spot.y);
            if (TryMoveTo(there, true)) return;
        }
        SettleNear(spot);
    }

    /// Does this finger land on the thing being placed? If so, where is its middle on the screen, so it keeps its distance from the finger.
    public bool TryGrab(Vector2 at, out Vector2 middle)
    {
        middle = at;
        Camera view = Camera.main;
        if (!isBuildingMode || view == null || previewObjectInstance == null || !previewObjectInstance.activeSelf) return false;
        middle = view.WorldToScreenPoint(spot);
        float unit = Screen.height / (2f * view.orthographicSize);
        float half = Mathf.Max(currentPreviewSize.x, currentPreviewSize.y) * GridManager.Instance.cellSize * 0.5f * unit;
        float up = Mathf.Clamp(at.y - middle.y, 0f, 3f * unit);   // it stands about four units tall
        return Vector2.Distance(at, middle + Vector2.up * up) < half + 24f * Web.Px;
    }

    public void CarryTo(Vector2 screenPosition)
    {
        Vector3 to = OrthographicCameraController.Instance.Ground(screenPosition);
        if (!TryMoveTo(to) && !TryMoveTo(new Vector3(to.x, to.y, spot.z))) TryMoveTo(new Vector3(spot.x, to.y, to.z));
    }

    public void Tap(Vector2 at)
    {
        if (isBuildingMode) CarryTo(at);
        else if (isDemolishMode) PickForDemolition(at);
    }

    private void PickForDemolition(Vector2 at)
    {
        ClearDemolishTarget();
        float near = 16f * Web.Px;
        foreach (Vector2 off in new[] { Vector2.zero, Vector2.down, Vector2.up, Vector2.left, Vector2.right })
        {
            if (!Physics.Raycast(Camera.main.ScreenPointToRay(at + off * near), out RaycastHit hit, Mathf.Infinity, demolishLayerMask)) continue;
            currentDemolishTarget = hit.collider.GetComponentInParent<PlacedBuildable>();
            if (currentDemolishTarget == null) continue;
            UpdateDemolishHighlight();
            return;
        }
    }

    private bool TryMoveTo(Vector3 to, bool onlyIfFree = false)
    {
        Vector3 before = spot;
        spot = to;
        if (TryGetBuildPreviewPlacement(out BuildPreviewPlacement there) && (there.isValid || !onlyIfFree)) return true;
        spot = before;
        return false;
    }

    private void SettleNear(Vector3 to)
    {
        float cell = GridManager.Instance.cellSize;
        for (int ring = 0; ring < 40; ring++)
            for (int x = -ring; x <= ring; x++)
                for (int z = -ring; z <= ring; z++)
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) == ring && TryMoveTo(to + new Vector3(x * cell, 0f, z * cell), true)) return;
        spot = to;
    }

    private static Vector2Int CameraRight()
    {
        Vector3 r = Camera.main.transform.right;
        return Mathf.Abs(r.x) >= Mathf.Abs(r.z) ? new Vector2Int(Math.Sign(r.x), 0) : new Vector2Int(0, Math.Sign(r.z));
    }

    /// Red over the spot when something is already there. A mouse finds that out by clicking, a finger can't.
    private void ShowBlockedSpot()
    {
        if (isDemolishMode || demolishHighlightBox == null) return;
        bool blocked = Web.Touch && isBuildingMode && hasPreviewPlacement && !currentPreviewPlacementValid;
        if (demolishHighlightBox.activeSelf != blocked) demolishHighlightBox.SetActive(blocked);
        if (blocked) PutHighlight(currentPreviewSize, previewObjectInstance.transform.position);
    }

    private struct BuildPreviewPlacement
    {
        public Vector2Int gridPos;
        public Vector2Int size;
        public float surfaceY;
        public bool isValid;
    }

    public static int GetBuildCost(ObjectBuildable buildable)
    {
        if (buildable == null)
        {
            return 0;
        }

        int baseCost = Mathf.Max(0, buildable.cost);
        if (!IsMaterializerBuildable(buildable))
        {
            return baseCost;
        }

        return HasPlacedMaterializer() ? baseCost * MaterializerCostMultiplier : baseCost;
    }

    private static bool IsMaterializerBuildable(ObjectBuildable buildable)
    {
        return buildable != null &&
               buildable.prefab != null &&
               buildable.prefab.GetComponent<MaterializerController>() != null;
    }

    private static bool HasPlacedMaterializer()
    {
        return Instance != null && Instance.placedMaterializerCount > 0;
    }

    private static bool IsPlacedMaterializer(PlacedBuildable buildable)
    {
        return buildable != null && buildable.GetComponent<MaterializerController>() != null;
    }

    private void RefreshPlacedMaterializerCount()
    {
        placedMaterializerCount = FindObjectsByType<MaterializerController>(FindObjectsSortMode.None).Length;
    }

    private void NotifyBuildablesChanged()
    {
        OnBuildablesChanged?.Invoke();
    }
}

public static class PointerUiUtility
{
    private static readonly List<RaycastResult> RaycastResults = new List<RaycastResult>();
    private static EventSystem cachedEventSystem;
    private static PointerEventData pointerEventData;

    private static int cachedFrame = -1;
    private static Vector2 cachedPosition;

    public static bool IsPointerOverBlockingUi() => IsPointerOverUi(Hand.At, ShouldBlockPointer);
    public static bool IsOverBlockingUi(Vector2 screenPosition) => IsPointerOverUi(screenPosition, ShouldBlockPointer);
    public static bool IsPointerOverScrollableUi() => IsPointerOverUi(Hand.At, ShouldCaptureScroll);

    private static bool IsPointerOverUi(Vector2 screenPosition, Predicate<GameObject> shouldCapturePointer)
    {
        if (UIController.IsUiHidden || EventSystem.current == null)
        {
            return false;
        }

        // Several things ask about the same spot in the same frame.
        if (cachedFrame != Time.frameCount || cachedPosition != screenPosition)
        {
            cachedFrame = Time.frameCount;
            cachedPosition = screenPosition;
            EnsurePointerEventData();
            pointerEventData.position = screenPosition;
            RaycastResults.Clear();
            EventSystem.current.RaycastAll(pointerEventData, RaycastResults);
        }

        for (int i = 0; i < RaycastResults.Count; i++)
        {
            if (shouldCapturePointer(RaycastResults[i].gameObject))
            {
                return true;
            }
        }

        return false;
    }

    private static void EnsurePointerEventData()
    {
        if (pointerEventData == null || cachedEventSystem != EventSystem.current)
        {
            cachedEventSystem = EventSystem.current;
            pointerEventData = new PointerEventData(EventSystem.current);
        }
    }

    public static void DisableRaycastTargets(GameObject root)
    {
        if (root == null)
        {
            return;
        }

        Graphic[] graphics = root.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            if (graphics[i] != null)
            {
                graphics[i].raycastTarget = false;
            }
        }
    }

    public static void DisableWorldSpaceCanvasInteraction(GameObject root)
    {
        if (root == null)
        {
            return;
        }

        DisableRaycastTargets(root);

        Canvas[] canvases = root.GetComponentsInChildren<Canvas>(true);
        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (canvas == null || canvas.renderMode != RenderMode.WorldSpace)
            {
                continue;
            }

            GraphicRaycaster raycaster = canvas.GetComponent<GraphicRaycaster>();
            if (raycaster != null)
            {
                raycaster.enabled = false;
            }
        }
    }

    private static bool ShouldBlockPointer(GameObject target)
    {
        if (target == null)
        {
            return false;
        }

        Canvas canvas = target.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            return true;
        }

        return canvas.renderMode != RenderMode.WorldSpace;
    }

    private static bool ShouldCaptureScroll(GameObject target)
    {
        if (target == null)
        {
            return false;
        }

        GameObject scrollHandler = ExecuteEvents.GetEventHandler<IScrollHandler>(target);
        if (scrollHandler == null)
        {
            return false;
        }

        Canvas canvas = scrollHandler.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            return true;
        }

        return canvas.renderMode != RenderMode.WorldSpace;
    }
}

public static class PointerDragUtility
{
    public const float RightClickDragThresholdPixels = 8f;

    public static bool HasExceededDragThreshold(Vector2 startPosition, Vector2 currentPosition, float dragThresholdPixels = RightClickDragThresholdPixels)
    {
        float threshold = Mathf.Max(0f, dragThresholdPixels);
        return (currentPosition - startPosition).sqrMagnitude >= threshold * threshold;
    }

    public static bool TryGetGroundPlanePoint(Camera camera, Vector2 screenPosition, out Vector3 worldPoint, float planeHeight = 0f)
    {
        worldPoint = default;

        if (camera == null)
        {
            return false;
        }

        Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, planeHeight, 0f));
        Ray ray = camera.ScreenPointToRay(screenPosition);
        if (!groundPlane.Raycast(ray, out float distance))
        {
            return false;
        }

        worldPoint = ray.GetPoint(distance);
        return true;
    }
}
