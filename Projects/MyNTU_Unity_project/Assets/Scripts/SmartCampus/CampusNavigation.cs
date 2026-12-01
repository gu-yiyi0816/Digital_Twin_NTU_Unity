using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>Navigation for the restored campus scene. Created by SmartCampusDashboard.</summary>
public sealed class CampusNavigation : MonoBehaviour
{
    public Camera ViewCamera { get; private set; }
    public bool IsWalkMode { get; private set; }
    public bool InputEnabled { get; set; } = true;
    public IReadOnlyDictionary<string, Vector3> Landmarks => landmarks;
    public event Action<string> LandmarkSelected;
    public CampusDirectory Directory { get; private set; }
    public IReadOnlyList<CampusPlace> Places => Directory == null ? Array.Empty<CampusPlace>() : Directory.Places;
    public IReadOnlyDictionary<string, Vector3> VerifiedPlacePositions => verifiedPlacePositions;
    public event Action<CampusPlace> PlaceSelected;
    public event Action TourChanged;
    // The visitor remains where the last walk ended; orbit focus is a separate point.
    public Vector3 VisitorPosition => player != null ? player.position : walkSpawn;
    public float VisitorHeadingDegrees => Mathf.Repeat(yaw, 360f);
    public bool IsTopDown { get; private set; }
    public bool IsTourPlaying { get; private set; }
    public int TourIndex { get; private set; } = -1;
    public int TourCount => tourIds.Count;
    public CampusPlace CurrentTourPlace => TourIndex >= 0 && TourIndex < tourIds.Count ? Directory.Find(tourIds[TourIndex]) : null;
    public string NavigationStatus { get; private set; } = "虚拟校园浏览";
    // Presentation helpers: an unattended slow orbit for large screens and explicit
    // camera poses for scripted full-screen views. Any manual navigation stops the orbit.
    public bool AutoOrbit { get; set; }
    public float AutoOrbitDegreesPerSecond { get; set; } = 3.5f;
    public Bounds CampusBounds => campusBounds;
    public float CampusSpan => campusSpan;
    public float OrbitDistance => distance;

    readonly Dictionary<string, Vector3> landmarks = new Dictionary<string, Vector3>();
    readonly Dictionary<Collider, string> markerColliders = new Dictionary<Collider, string>();
    readonly List<Material> ownedMaterials = new List<Material>();
    readonly List<Renderer> markerRenderers = new List<Renderer>();
    readonly List<MeshCollider> buildingProbes = new List<MeshCollider>();
    bool buildingProbesBuilt;
    const string BuildingProbeName = "Walk spawn building probe";
    readonly Dictionary<string, Vector3> verifiedPlacePositions = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<Collider, string> placeMarkerColliders = new Dictionary<Collider, string>();
    readonly List<Renderer> placeMarkerRenderers = new List<Renderer>();
    readonly List<string> tourIds = new List<string>();
    Transform environment;
    Transform player;
    CharacterController character;
    Bounds campusBounds;
    Vector3 pivot, walkSpawn;
    float yaw = -8f, pitch = 50f, distance, campusSpan;
    float walkPitch, verticalVelocity;
    bool initialized, dragging, transitioning, focusingTourStop;
    Vector3 targetPosition;
    Quaternion targetRotation;
    Rect viewport = new Rect(0, 0, 1, 1);
    bool viewportInitialized;
    float topDownSize, savedOrbitPitch = 50f, tourDwell = 12f, nextTourStep;

    void Awake() { Initialize(); }

    public void Initialize()
    {
        if (initialized) return;
        if (SceneManager.GetActiveScene().name != "NTU UI") { enabled = false; return; }
        initialized = true;
        var scene = gameObject.scene;
        environment = GameObject.Find("Environment")?.transform;
        var world = GameObject.Find("World Camera");
        ViewCamera = world != null ? world.GetComponent<Camera>() : Camera.main;
        if (ViewCamera == null)
        {
            ViewCamera = new GameObject("Campus View", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            ViewCamera.tag = "MainCamera";
        }
        // The restored navigation owns one camera. Old orbit/freelook components must not fight it.
        foreach (var behaviour in FindObjectsOfType<MonoBehaviour>(true))
        {
            if (behaviour == null || behaviour.gameObject.scene != scene) continue;
            if (behaviour is OrbitCamera || behaviour is CameraFreelook || behaviour is CameraController ||
                behaviour is CameraControl || behaviour is UIIdleCruiseManager || behaviour.GetType().Name == "CinemachineBrain")
                behaviour.enabled = false;
        }
        foreach (var camera in FindObjectsOfType<Camera>(true))
            if (camera.gameObject.scene == scene) camera.enabled = camera == ViewCamera;
        foreach (var listener in FindObjectsOfType<AudioListener>(true))
            if (listener.gameObject.scene == scene) listener.enabled = listener.gameObject == ViewCamera.gameObject;
        if (ViewCamera.GetComponent<AudioListener>() == null) ViewCamera.gameObject.AddComponent<AudioListener>();
        ViewCamera.gameObject.SetActive(true);
        ViewCamera.enabled = true;
        ViewCamera.clearFlags = CameraClearFlags.SolidColor;
        ViewCamera.backgroundColor = new Color(0.027f, 0.055f, 0.085f);
        ViewCamera.nearClipPlane = 0.2f;
        ViewCamera.fieldOfView = 42f;
        ViewCamera.orthographic = false;
        ViewCamera.usePhysicalProperties = false;
        ViewCamera.ResetProjectionMatrix();
        ViewCamera.ResetWorldToCameraMatrix();
        // Existing post processing was tuned for the old bright presentation.
        foreach (var behaviour in ViewCamera.GetComponents<MonoBehaviour>())
            if (behaviour != null && behaviour.GetType().Name == "PostProcessLayer") behaviour.enabled = false;

        var renderers = environment != null ? environment.GetComponentsInChildren<Renderer>() : Array.Empty<Renderer>();
        bool hasBounds = false;
        foreach (var renderer in renderers)
        {
            if (renderer is ParticleSystemRenderer || renderer.GetComponentInParent<Canvas>() != null) continue;
            if (!hasBounds) { campusBounds = renderer.bounds; hasBounds = true; }
            else campusBounds.Encapsulate(renderer.bounds);
        }
        if (!hasBounds) campusBounds = new Bounds(Vector3.zero, new Vector3(1500f, 50f, 1100f));
        campusSpan = Mathf.Max(campusBounds.size.x, campusBounds.size.z);
        ViewCamera.farClipPlane = Mathf.Max(5000f, campusSpan * 5f);
        pivot = new Vector3(campusBounds.center.x, campusBounds.min.y + campusBounds.size.y * 0.2f, campusBounds.center.z);
        ApplyCampusMaterials(renderers);
        CampusVisualEnhancer.Enhance(environment);
        ConfigureLighting();
        CreateLandmarks();
        Directory = CampusDirectory.Load();
        CreatePlaceMarkers();
        Debug.Log($"[CampusNavigation] Model renderers={renderers.Length}, bounds center={campusBounds.center}, size={campusBounds.size}");

        player = GameObject.Find("Player")?.transform;
        if (player == null) player = new GameObject("Campus Visitor").transform;
        foreach (var renderer in player.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
        character = player.GetComponent<CharacterController>();
        if (character == null) character = player.gameObject.AddComponent<CharacterController>();
        character.enabled = false;
        character.height = 2.1f;
        character.radius = 0.5f;
        character.center = Vector3.up * 1.05f;
        character.stepOffset = 0.35f;
        character.slopeLimit = 50f;
        Vector3 gate;
        walkSpawn = landmarks.TryGetValue("南门", out gate) ? gate : new Vector3(campusBounds.center.x, 0, campusBounds.min.z + campusBounds.size.z * 0.25f);
        // Spawn a little toward campus from the gate, clear of the decorative marker collider.
        Vector3 inward = Vector3.ProjectOnPlane(pivot - walkSpawn, Vector3.up).normalized;
        walkSpawn += inward * Mathf.Clamp(campusSpan * 0.015f, 8f, 25f);
        walkSpawn.y = GroundHeight(walkSpawn, campusBounds.max.y + 30f) + 0.15f;
        ResetView();
        ViewCamera.transform.SetPositionAndRotation(targetPosition, targetRotation);
        transitioning = false;
    }

    public void SetViewport(Rect rect)
    {
        bool changed = Mathf.Abs(viewport.x - rect.x) > 0.0001f || Mathf.Abs(viewport.y - rect.y) > 0.0001f ||
            Mathf.Abs(viewport.width - rect.width) > 0.0001f || Mathf.Abs(viewport.height - rect.height) > 0.0001f;
        viewport = rect;
        if (ViewCamera == null) return;
        ViewCamera.rect = viewport;
        ViewCamera.aspect = Mathf.Max(0.4f, Screen.width * viewport.width / Mathf.Max(1f, Screen.height * viewport.height));
        if (changed) ViewCamera.ResetProjectionMatrix();
        if (!viewportInitialized && !IsWalkMode) ResetView();
        viewportInitialized = true;
    }

    public void ResetView()
    {
        if (!initialized || ViewCamera == null) return;
        PauseTour();
        IsWalkMode = false;
        if (character != null) character.enabled = false;
        SetMarkersVisible(true);
        yaw = -8f;
        pitch = 50f;
        pivot = campusBounds.center;
        if (IsTopDown)
        {
            yaw = 0f;
            float mapAspect = Mathf.Max(0.4f, ViewCamera.aspect);
            topDownSize = Mathf.Max(campusBounds.extents.z, campusBounds.extents.x / mapAspect) * 1.10f;
            ViewCamera.orthographic = true;
            ViewCamera.orthographicSize = topDownSize;
            UpdateOrbitTarget(); transitioning = true; return;
        }
        ViewCamera.orthographic = false;
        // Fit the complete model to the actual dashboard viewport, including narrow windows.
        float aspect = Mathf.Max(0.4f, Screen.width * viewport.width / Mathf.Max(1f, Screen.height * viewport.height));
        float verticalFov = ViewCamera.fieldOfView * Mathf.Deg2Rad;
        float tanVertical = Mathf.Tan(verticalFov * 0.5f) * 0.87f;
        float tanHorizontal = tanVertical * aspect;
        Quaternion inverse = Quaternion.Inverse(Quaternion.Euler(pitch, yaw, 0f));
        distance = 1f;
        // Fit actual projected AABB corners, not its enclosing sphere. A sphere wastes
        // most of the horizontal viewport for a wide, nearly flat campus model.
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 corner = inverse * Vector3.Scale(campusBounds.extents, new Vector3(x, y, z));
            distance = Mathf.Max(distance, Mathf.Abs(corner.x) / tanHorizontal - corner.z,
                Mathf.Abs(corner.y) / tanVertical - corner.z);
        }
        // This recovered campus has a diagonal, trapezoidal footprint. Its empty
        // AABB corners would waste nearly half a panoramic viewport. A measured
        // framing correction fills the actual model while retaining all landmarks.
        // Narrow viewports retain the conservative fit to avoid cropping.
        distance *= Mathf.Lerp(1f, 0.70f, Mathf.InverseLerp(1.6f, 3.1f, aspect));
        UpdateOrbitTarget();
        transitioning = true;
        Debug.Log($"[CampusNavigation] Fit viewport={viewport}, aspect={aspect:F3}, pivot={pivot}, distance={distance:F1}, pitch={pitch}, yaw={yaw}, projection={ViewCamera.projectionMatrix.m00:F3}/{ViewCamera.projectionMatrix.m11:F3}");
    }

    public void FocusLandmark(string name)
    {
        Vector3 location;
        if (!landmarks.TryGetValue(name, out location)) return;
        PauseTour();
        if (IsWalkMode) SetWalkMode(false);
        pivot = location;
        pitch = 50f;
        distance = Mathf.Clamp(campusSpan * 0.25f, 170f, 500f);
        UpdateOrbitTarget();
        transitioning = true;
        LandmarkSelected?.Invoke(name);
    }

    public void SetWalkMode(bool enabled)
    {
        if (!initialized || ViewCamera == null || enabled == IsWalkMode) return;
        PauseTour();
        if (!enabled) { ResetView(); return; }
        if (IsTopDown) SetTopDown(false);
        IsWalkMode = true;
        transitioning = false;
        dragging = false;
        SetMarkersVisible(false);
        character.enabled = false;
        player.position = walkSpawn;
        yaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(campusBounds.center - walkSpawn, Vector3.up)).eulerAngles.y;
        player.rotation = Quaternion.Euler(0f, yaw, 0f);
        walkPitch = 0f;
        verticalVelocity = 0f;
        character.enabled = true;
        UpdateWalkCamera();
    }

    public void SetTopDown(bool value)
    {
        if (!initialized || ViewCamera == null || IsTopDown == value) return;
        PauseTour();
        if (IsWalkMode) { IsWalkMode = false; character.enabled = false; SetMarkersVisible(true); }
        IsTopDown = value;
        ViewCamera.orthographic = value;
        if (value)
        {
            savedOrbitPitch = pitch;
            topDownSize = Mathf.Clamp(distance * Mathf.Tan(ViewCamera.fieldOfView * Mathf.Deg2Rad * 0.5f), campusSpan * 0.04f, campusSpan * 2f);
            ViewCamera.orthographicSize = topDownSize;
        }
        else
        {
            pitch = savedOrbitPitch;
            distance = Mathf.Clamp(topDownSize / Mathf.Tan(ViewCamera.fieldOfView * Mathf.Deg2Rad * 0.5f), campusSpan * 0.07f, campusSpan * 3f);
        }
        dragging = false;
        UpdateOrbitTarget(); transitioning = true;
    }

    void Update()
    {
        if (!initialized || ViewCamera == null) return;
        ViewCamera.rect = viewport;
        if (IsTourPlaying && InputEnabled && ViewCamera.enabled && Time.unscaledTime >= nextTourStep)
            NextTourStop();
        if (!InputEnabled)
        {
            dragging = false;
            if (!IsWalkMode && !IsTopDown && AutoOrbit)
            {
                yaw += AutoOrbitDegreesPerSecond * Time.unscaledDeltaTime;
                UpdateOrbitTarget();
                float follow = 1f - Mathf.Exp(-Time.unscaledDeltaTime * (transitioning ? 3.5f : 8f));
                ViewCamera.transform.position = Vector3.Lerp(ViewCamera.transform.position, targetPosition, follow);
                ViewCamera.transform.rotation = Quaternion.Slerp(ViewCamera.transform.rotation, targetRotation, follow);
                if (Vector3.Distance(ViewCamera.transform.position, targetPosition) < 0.5f) transitioning = false;
            }
            else if (!IsWalkMode && transitioning)
            {
                float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 3.5f);
                ViewCamera.transform.position = Vector3.Lerp(ViewCamera.transform.position, targetPosition, blend);
                ViewCamera.transform.rotation = Quaternion.Slerp(ViewCamera.transform.rotation, targetRotation, blend);
                if (Vector3.Distance(ViewCamera.transform.position, targetPosition) < 0.5f) transitioning = false;
            }
            return;
        }
        bool inView = ViewCamera.pixelRect.Contains(Input.mousePosition);
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        if (Input.GetMouseButtonDown(1) && inView && !overUi) { dragging = true; AutoOrbit = false; PauseTour(); }
        if (!Input.GetMouseButton(1)) dragging = false;
        if (Input.GetKeyDown(KeyCode.Escape)) { dragging = false; if (IsWalkMode) SetWalkMode(false); }
        bool typing = EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null &&
            (EventSystem.current.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>() != null ||
             EventSystem.current.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null);
        if (dragging)
        {
            yaw += Input.GetAxis("Mouse X") * 3f;
            if (IsWalkMode) walkPitch = Mathf.Clamp(walkPitch - Input.GetAxis("Mouse Y") * 2.5f, -65f, 70f);
            else if (!IsTopDown) pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 2.5f, 18f, 82f);
            transitioning = false;
        }
        if (IsWalkMode)
        {
            MoveVisitor(inView && !overUi && !typing);
            UpdateWalkCamera();
        }
        else
        {
            if (inView && !overUi && !typing)
            {
                var move = new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical"));
                if (move.sqrMagnitude > 0.01f)
                {
                    AutoOrbit = false;
                    PauseTour();
                    move = Quaternion.Euler(0f, yaw, 0f) * Vector3.ClampMagnitude(move, 1f);
                    pivot += move * (IsTopDown ? topDownSize * 2f : distance) * 0.35f * Time.unscaledDeltaTime;
                    pivot.x = Mathf.Clamp(pivot.x, campusBounds.min.x, campusBounds.max.x);
                    pivot.z = Mathf.Clamp(pivot.z, campusBounds.min.z, campusBounds.max.z);
                    transitioning = false;
                }
                float zoom = Input.GetAxis("Mouse ScrollWheel");
                if (Mathf.Abs(zoom) > 0.001f)
                {
                    AutoOrbit = false;
                    PauseTour();
                    if (IsTopDown) topDownSize = Mathf.Clamp(topDownSize * Mathf.Exp(-zoom * 1.7f), campusSpan * 0.025f, campusSpan * 2f);
                    else distance = Mathf.Clamp(distance * Mathf.Exp(-zoom * 1.7f), campusSpan * 0.07f, campusSpan * 3f);
                    transitioning = false;
                }
            }
            if (AutoOrbit && !IsTopDown && !dragging) yaw += AutoOrbitDegreesPerSecond * Time.unscaledDeltaTime;
            UpdateOrbitTarget();
            float smooth = 1f - Mathf.Exp(-Time.unscaledDeltaTime * (transitioning ? 3.5f : 12f));
            ViewCamera.transform.position = Vector3.Lerp(ViewCamera.transform.position, targetPosition, smooth);
            ViewCamera.transform.rotation = Quaternion.Slerp(ViewCamera.transform.rotation, targetRotation, smooth);
            if (Vector3.Distance(ViewCamera.transform.position, targetPosition) < 0.5f) transitioning = false;
        }
        if (inView && !overUi && Input.GetMouseButtonDown(0)) SelectLandmark();
    }

    void UpdateOrbitTarget()
    {
        if (IsTopDown)
        {
            ViewCamera.orthographicSize = topDownSize;
            targetRotation = Quaternion.Euler(90f, yaw, 0f);
            targetPosition = new Vector3(pivot.x, campusBounds.max.y + campusSpan * 1.5f, pivot.z);
            return;
        }
        targetRotation = Quaternion.Euler(pitch, yaw, 0f);
        targetPosition = pivot - targetRotation * Vector3.forward * distance;
        targetPosition.y = Mathf.Max(targetPosition.y, campusBounds.max.y + 8f);
    }

    void MoveVisitor(bool allowKeys)
    {
        if (character == null || !character.enabled) return;
        player.rotation = Quaternion.Euler(0f, yaw, 0f);
        var axes = allowKeys ? new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical")) : Vector3.zero;
        Vector3 movement = player.rotation * Vector3.ClampMagnitude(axes, 1f);
        float speed = Input.GetKey(KeyCode.LeftShift) ? 24f : 8f;
        if (character.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity = Mathf.Max(verticalVelocity - 20f * Time.unscaledDeltaTime, -35f);
        character.Move((movement * speed + Vector3.up * verticalVelocity) * Time.unscaledDeltaTime);
        Vector3 position = player.position;
        position.x = Mathf.Clamp(position.x, campusBounds.min.x + 2f, campusBounds.max.x - 2f);
        position.z = Mathf.Clamp(position.z, campusBounds.min.z + 2f, campusBounds.max.z - 2f);
        // Prevent falling through holes in the recovered mesh; follow the nearest ground below.
        float ground = GroundHeight(position, position.y + 3f);
        if (position.y < ground + 0.05f) { position.y = ground + 0.05f; verticalVelocity = 0f; }
        if ((position - player.position).sqrMagnitude > 0.001f)
        {
            character.enabled = false;
            player.position = position;
            character.enabled = true;
        }
    }

    void UpdateWalkCamera()
    {
        ViewCamera.transform.SetPositionAndRotation(player.position + Vector3.up * 1.75f, Quaternion.Euler(walkPitch, yaw, 0f));
    }

    public void SetOrbit(Vector3 newPivot, float newYaw, float newPitch, float newDistance, bool instant)
    {
        if (!initialized || ViewCamera == null) return;
        PauseTour();
        if (IsWalkMode) { IsWalkMode = false; character.enabled = false; SetMarkersVisible(true); }
        if (IsTopDown) { IsTopDown = false; ViewCamera.orthographic = false; }
        pivot = newPivot;
        yaw = newYaw;
        pitch = Mathf.Clamp(newPitch, 5f, 89f);
        distance = Mathf.Max(1f, newDistance);
        UpdateOrbitTarget();
        if (instant) { ViewCamera.transform.SetPositionAndRotation(targetPosition, targetRotation); transitioning = false; }
        else transitioning = true;
    }

    // Scripted equivalent of a short walk input, used by presentation recordings.
    public void StepVisitor(float forwardMeters, float turnDegrees, float lookPitch)
    {
        if (!IsWalkMode || character == null || !character.enabled) return;
        yaw += turnDegrees;
        walkPitch = Mathf.Clamp(lookPitch, -65f, 70f);
        player.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (character.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity = Mathf.Max(verticalVelocity - 20f * Time.deltaTime, -35f);
        character.Move(player.forward * forwardMeters + Vector3.up * verticalVelocity * Time.deltaTime);
        Vector3 position = player.position;
        float ground = GroundHeight(position, position.y + 3f);
        if (position.y < ground + 0.05f)
        {
            position.y = ground + 0.05f; verticalVelocity = 0f;
            character.enabled = false; player.position = position; character.enabled = true;
        }
        UpdateWalkCamera();
    }

    public IReadOnlyList<CampusPlace> SearchPlaces(string query = "", string category = "", bool onlyVerifiedPositions = false)
    {
        return Directory == null ? Array.Empty<CampusPlace>() : Directory.Search(query, category, onlyVerifiedPositions);
    }

    public bool FocusPlace(string id)
    {
        var place = Directory?.Find(id);
        Vector3 point;
        if (place == null || !place.positionVerified || !verifiedPlacePositions.TryGetValue(place.id, out point))
        { NavigationStatus = "此地点的三维位置尚未核实，可先查看资料。"; return false; }
        if (!focusingTourStop) PauseTour();
        if (IsWalkMode) { IsWalkMode = false; character.enabled = false; SetMarkersVisible(true); }
        pivot = place.position;
        if (IsTopDown) topDownSize = Mathf.Clamp(campusSpan * 0.12f, 50f, 280f);
        else { pitch = 50f; distance = Mathf.Clamp(campusSpan * 0.13f, 180f, 340f); }
        UpdateOrbitTarget(); transitioning = true;
        NavigationStatus = "已定位：" + place.name + " · 官方地图与项目模型对应位置";
        PlaceSelected?.Invoke(place);
        return true;
    }

    public Vector3 GetLabelPosition(string id)
    {
        Vector3 point;
        return verifiedPlacePositions.TryGetValue(id ?? "", out point) ? point : Vector3.zero;
    }

    public string GuidanceSummary(string id)
    {
        var place = Directory?.Find(id);
        if (place == null || !place.positionVerified || !verifiedPlacePositions.ContainsKey(place.id))
            return "位置待核实，暂不提供方向或距离。";
        if (!IsWalkMode) return "已定位：" + place.name + " · 进入虚拟步行后可查看相对方位";
        Vector3 delta = place.position - VisitorPosition; delta.y = 0f;
        float units = delta.magnitude;
        float relativeAngle = Mathf.DeltaAngle(yaw, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg);
        string[] relative = { "前方", "右前方", "右侧", "右后方", "后方", "左后方", "左侧", "左前方" };
        int index = Mathf.RoundToInt(Mathf.Repeat(relativeAngle, 360f) / 45f) % 8;
        string distanceText = Directory.ModelMetersPerUnit > 0f ? "约 " + (units * Directory.ModelMetersPerUnit).ToString("0") + " 米" : units.ToString("0") + " 模型单位";
        return "相对虚拟漫游位置：" + relative[index] + " · " + distanceText + "（直线示意，非步行路线）";
    }

    public string HeadingSummary
    {
        get
        {
            if (Directory != null && Directory.NorthVerified)
                return "朝向 " + Mathf.Repeat(yaw - Directory.ModelNorthYawDegrees, 360f).ToString("0") + "°（已校准北向）";
            return "模型朝向 " + VisitorHeadingDegrees.ToString("0") + "° · 地理北向未校准";
        }
    }

    public bool EnterWalkNearPlace(string id)
    {
        var place = Directory?.Find(id);
        if (place == null || !place.positionVerified || !verifiedPlacePositions.ContainsKey(place.id))
        { NavigationStatus = "位置待核实，不能在此进入步行。"; return false; }
        Vector3 safe;
        if (!TryFindOutdoorSpawn(place.position, out safe))
        { NavigationStatus = "附近尚未找到可靠的室外起步点，请使用地图浏览。"; return false; }
        PauseTour();
        if (IsTopDown) SetTopDown(false);
        character.enabled = false;
        player.position = safe;
        Vector3 look = Vector3.ProjectOnPlane(place.position - safe, Vector3.up);
        if (look.sqrMagnitude > 0.01f) yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
        player.rotation = Quaternion.Euler(0f, yaw, 0f);
        walkPitch = 0f; verticalVelocity = 0f; dragging = false; transitioning = false;
        IsWalkMode = true;
        character.enabled = true;
        SetMarkersVisible(false);
        UpdateWalkCamera();
        NavigationStatus = "已进入 " + place.name + " 附近的虚拟室外漫游 · 非真实入口导航";
        PlaceSelected?.Invoke(place);
        return true;
    }

    bool TryFindOutdoorSpawn(Vector3 target, out Vector3 safe)
    {
        // Building meshes carry no colliders at runtime; temporary probes let the roof and wall tests below
        // reject points inside or under a building footprint.
        // Prefer open ground several metres from any facade, so the first view shows the building and its
        // surroundings rather than a wall; narrower spots are the fallback.
        SetBuildingProbes(true);
        try
        {
            bool found = SearchOutdoorSpawn(target, 8f, out safe) || SearchOutdoorSpawn(target, 2.5f, out safe);
            Debug.Log("[CampusNavigation] walk spawn: probes=" + buildingProbes.Count + " found=" + found + " offset=" + (safe - target));
            return found;
        }
        finally { SetBuildingProbes(false); }
    }

    void SetBuildingProbes(bool enabled)
    {
        if (enabled && !buildingProbesBuilt && environment != null)
        {
            buildingProbesBuilt = true;
            foreach (var filter in environment.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<Collider>() != null) continue;
                string meshName = filter.sharedMesh.name.ToLowerInvariant();
                bool building = false;
                for (int layer = 4; layer <= 8 && !building; layer++)
                    building = meshName.EndsWith("cityenginematerial_" + layer, StringComparison.Ordinal);
                if (!building) continue;
                var probe = new GameObject(BuildingProbeName);
                probe.transform.SetParent(filter.transform, false);
                probe.layer = 2;
                var collider = probe.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                collider.enabled = false;
                buildingProbes.Add(collider);
            }
        }
        foreach (var probe in buildingProbes) if (probe != null) probe.enabled = enabled;
        if (enabled) Physics.SyncTransforms();
    }

    bool SearchOutdoorSpawn(Vector3 target, float clearance, out Vector3 safe)
    {
        safe = Vector3.zero;
        // The imported campus terrain slopes; each registered point stores its local
        // ground height. Using the south gate's height rejects safe uphill locations.
        float baseline = target.y;
        float[] radii = { 12f, 22f, 36f, 55f, 80f };
        foreach (float radius in radii)
        for (int i = 0; i < 24; i++)
        {
            float angle = i * Mathf.PI / 12f;
            var candidate = target + new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);
            if (candidate.x < campusBounds.min.x || candidate.x > campusBounds.max.x || candidate.z < campusBounds.min.z || candidate.z > campusBounds.max.z) continue;
            var hits = Physics.RaycastAll(new Vector3(candidate.x, campusBounds.max.y + 30f, candidate.z), Vector3.down,
                campusBounds.size.y + 100f, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit nearest = default(RaycastHit); float best = float.PositiveInfinity;
            foreach (var hit in hits)
            {
                if (environment == null || !hit.transform.IsChildOf(environment) || hit.distance >= best) continue;
                best = hit.distance; nearest = hit;
            }
            if (float.IsPositiveInfinity(best) || nearest.normal.y < 0.85f ||
                nearest.point.y > baseline + 2.5f || nearest.point.y < baseline - 2.5f || IsWater(nearest.collider)) continue;
            candidate = nearest.point + Vector3.up * 0.12f;
            // Require a level patch around the capsule, avoiding edges of roofs/meshes.
            bool level = true;
            for (int k = 0; k < 4; k++)
            {
                Vector3 sample = candidate + (k < 2 ? Vector3.right : Vector3.forward) * (k % 2 == 0 ? 0.9f : -0.9f);
                if (Mathf.Abs(GroundHeight(sample, candidate.y + 2f) - nearest.point.y) > 0.3f) { level = false; break; }
            }
            if (!level) continue;
            var overlaps = Physics.OverlapCapsule(candidate + Vector3.up * 0.65f, candidate + Vector3.up * 1.65f,
                0.5f, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            foreach (var overlap in overlaps)
                if (overlap != character && (player == null || !overlap.transform.IsChildOf(player))) { blocked = true; break; }
            if (blocked) continue;
            foreach (var near in Physics.OverlapSphere(candidate + Vector3.up * 1.7f, clearance, ~0, QueryTriggerInteraction.Ignore))
                if (IsBuildingCollider(near)) { blocked = true; break; }
            if (blocked) continue;
            safe = candidate; return true;
        }
        return false;
    }

    static bool IsBuildingCollider(Collider collider)
    {
        if (collider.gameObject.name == BuildingProbeName) return true;
        var mesh = collider as MeshCollider;
        if (mesh != null && mesh.sharedMesh != null)
        {
            string meshName = mesh.sharedMesh.name.ToLowerInvariant();
            for (int layer = 4; layer <= 8; layer++)
                if (meshName.EndsWith("cityenginematerial_" + layer, StringComparison.Ordinal)) return true;
        }
        for (var t = collider.transform; t != null; t = t.parent)
            if (t.name == "Official-map reference architecture") return true;
        return false;
    }

    static bool IsWater(Collider collider)
    {
        string name = collider.name.ToLowerInvariant();
        var mesh = collider as MeshCollider;
        if (mesh != null && mesh.sharedMesh != null) name += " " + mesh.sharedMesh.name.ToLowerInvariant();
        var renderer = collider.GetComponent<Renderer>();
        if (renderer != null)
            foreach (var material in renderer.sharedMaterials)
                if (material != null) name += " " + material.name.ToLowerInvariant();
        return name.Contains("water") || name.Contains("lake") || name.Contains("水面") || name.Contains("湖面");
    }

    public bool BeginTour(IEnumerable<string> ids = null)
    {
        EndTour();
        var source = ids ?? (Directory == null ? Array.Empty<string>() : Directory.NewStudentTourIds);
        foreach (string id in source)
        {
            var place = Directory?.Find(id);
            if (place != null && place.positionVerified && verifiedPlacePositions.ContainsKey(place.id) && !tourIds.Contains(place.id)) tourIds.Add(place.id);
        }
        if (tourIds.Count == 0) { NavigationStatus = "导览地点尚未完成位置核实。"; return false; }
        TourIndex = 0;
        FocusTourStop(tourIds[0]);
        NavigationStatus = "新生导览 1/" + TourCount + " · 镜头浏览顺序，非步行路线";
        TourChanged?.Invoke(); return true;
    }
    public bool NextTourStop()
    {
        if (TourIndex < 0 || TourIndex + 1 >= tourIds.Count) { IsTourPlaying = false; TourChanged?.Invoke(); return false; }
        TourIndex++; FocusTourStop(tourIds[TourIndex]); nextTourStep = Time.unscaledTime + tourDwell;
        TourChanged?.Invoke(); return true;
    }
    public bool PreviousTourStop()
    {
        if (TourIndex <= 0) return false;
        TourIndex--; FocusTourStop(tourIds[TourIndex]); nextTourStep = Time.unscaledTime + tourDwell;
        TourChanged?.Invoke(); return true;
    }
    public void PlayTour(float dwellSeconds = 12f)
    {
        if (TourCount == 0 && !BeginTour()) return;
        tourDwell = Mathf.Clamp(dwellSeconds, 5f, 60f);
        IsTourPlaying = true; nextTourStep = Time.unscaledTime + tourDwell; TourChanged?.Invoke();
    }
    void FocusTourStop(string id)
    {
        focusingTourStop = true;
        try { FocusPlace(id); }
        finally { focusingTourStop = false; }
    }
    public void PauseTour()
    {
        if (!IsTourPlaying) return;
        IsTourPlaying = false; TourChanged?.Invoke();
    }
    public void EndTour() { IsTourPlaying = false; TourIndex = -1; tourIds.Clear(); TourChanged?.Invoke(); }

    void CreatePlaceMarkers()
    {
        if (Directory == null) return;
        var allowedBounds = campusBounds; allowedBounds.Expand(new Vector3(100f, 100f, 100f));
        var materials = new Dictionary<string, Material>();
        foreach (var place in Directory.Places)
        {
            if (!place.positionVerified) continue;
            if (!allowedBounds.Contains(place.position))
            { place.positionVerified = false; Debug.LogWarning("校园地点位于模型范围外，取消标注：" + place.name); continue; }
            Vector3 point = place.position;
            point.y = Mathf.Max(point.y, GroundHeight(point, campusBounds.max.y + 30f)) + Mathf.Clamp(campusSpan * 0.009f, 5f, 16f);
            verifiedPlacePositions[place.id] = point;
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "Verified Campus Place · " + place.id;
            marker.transform.SetParent(transform, false); marker.transform.position = point;
            marker.transform.localScale = Vector3.one * Mathf.Clamp(campusSpan * 0.004f, 3f, 8f);
            var collider = marker.GetComponent<Collider>(); collider.isTrigger = true;
            placeMarkerColliders[collider] = place.id;
            Material material;
            if (!materials.TryGetValue(place.category, out material))
            {
                material = new Material(Shader.Find("Standard"));
                material.color = place.category == "dining" ? new Color(1f, 0.66f, 0.3f) : place.category == "sports" ? new Color(0.42f, 0.75f, 1f) : new Color(0.3f, 0.9f, 0.77f);
                material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", material.color * 0.35f);
                materials.Add(place.category, material); ownedMaterials.Add(material);
            }
            var renderer = marker.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            // Projected UI labels identify buildings. Keep the hit target without
            // drawing a floating sphere over the architecture.
            renderer.enabled = false;
            placeMarkerRenderers.Add(renderer);
        }
        SetMarkersVisible(true);
        if (verifiedPlacePositions.Count > 0)
        {
            string[] ids = { "library", "gate_south", "gate_west", "gate_northwest", "gate_northeast" };
            string[] legacyNames = { "图书馆", "南门", "西门", "北门1", "北门2" };
            for (int i = 0; i < ids.Length; i++)
            {
                var place = Directory.Find(ids[i]);
                if (place != null && place.positionVerified) landmarks[legacyNames[i]] = place.position;
                else landmarks.Remove(legacyNames[i]);
            }
        }
    }

    float GroundHeight(Vector3 position, float rayHeight)
    {
        var hits = Physics.RaycastAll(new Vector3(position.x, rayHeight, position.z), Vector3.down,
            Mathf.Max(campusSpan, rayHeight - campusBounds.min.y + 50f), ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        float result = campusBounds.min.y;
        foreach (var hit in hits)
        {
            if (environment == null || !hit.transform.IsChildOf(environment)) continue;
            if (hit.distance < nearest) { nearest = hit.distance; result = hit.point.y; }
        }
        return result;
    }

    void CreateLandmarks()
    {
        string[] names = { "图书馆", "南门", "西门", "北门1", "北门2" };
        foreach (string name in names)
        {
            string sceneName = name == "北门1" ? "北1门" : name == "北门2" ? "北2门" : name;
            GameObject root = null;
            foreach (var sceneRoot in gameObject.scene.GetRootGameObjects())
                if (sceneRoot.name == sceneName) { root = sceneRoot; break; }
            if (root == null) continue;
            Transform location = null;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                if (child.name.EndsWith("定位", StringComparison.Ordinal)) { location = child; break; }
            if (location == null) continue;
            Vector3 point = location.position;
            point.y = GroundHeight(point, campusBounds.max.y + 30f);
            landmarks[name] = point;
            foreach (var canvas in root.GetComponentsInChildren<Canvas>(true)) canvas.gameObject.SetActive(false);
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            foreach (var collider in root.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            // Several old avatar labels are on nested overlays rather than world Canvases.
            // New markers are independent children of this navigation object.
            root.SetActive(false);
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "Campus Landmark · " + name;
            marker.transform.SetParent(transform, false);
            float size = Mathf.Clamp(campusSpan * 0.012f, 10f, 24f);
            marker.transform.position = point + Vector3.up * size;
            marker.transform.localScale = Vector3.one * size;
            var colliderComponent = marker.GetComponent<Collider>();
            colliderComponent.isTrigger = true;
            markerColliders[colliderComponent] = name;
            var material = new Material(Shader.Find("Standard"));
            material.color = name == "图书馆" ? new Color(0.18f, 0.95f, 0.83f) : new Color(0.2f, 0.58f, 0.9f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", material.color * 0.4f);
            ownedMaterials.Add(material);
            var rendererComponent = marker.GetComponent<Renderer>();
            rendererComponent.sharedMaterial = material;
            markerRenderers.Add(rendererComponent);
        }
    }

    void SelectLandmark()
    {
        Ray ray = ViewCamera.ScreenPointToRay(Input.mousePosition);
        var hits = Physics.RaycastAll(ray, ViewCamera.farClipPlane, ~0, QueryTriggerInteraction.Collide);
        if (verifiedPlacePositions.Count > 0)
        {
            string selected = null; float closest = float.PositiveInfinity;
            foreach (var hit in hits)
            {
                string id;
                if (placeMarkerColliders.TryGetValue(hit.collider, out id) && hit.distance < closest)
                { selected = id; closest = hit.distance; }
            }
            if (selected == null && !IsWalkMode)
            {
                float best = 18f * Mathf.Max(0.6f, Screen.height / 1080f);
                foreach (var pair in verifiedPlacePositions)
                {
                    Vector3 screen = ViewCamera.WorldToScreenPoint(pair.Value);
                    if (screen.z <= 0f) continue;
                    float pixels = Vector2.Distance(screen, Input.mousePosition);
                    if (pixels < best) { selected = pair.Key; best = pixels; }
                }
            }
            if (selected != null) FocusPlace(selected);
            return;
        }
        float nearest = float.PositiveInfinity;
        string name = null;
        foreach (var hit in hits)
        {
            string found;
            if (markerColliders.TryGetValue(hit.collider, out found) && hit.distance < nearest)
            { name = found; nearest = hit.distance; }
        }
        // Small markers remain selectable at the full-campus scale without enlarging their geometry.
        if (name == null && !IsWalkMode)
        {
            float best = 24f * Mathf.Max(0.6f, Screen.height / 1080f);
            foreach (var landmark in landmarks)
            {
                Vector3 screen = ViewCamera.WorldToScreenPoint(landmark.Value + Vector3.up * campusSpan * 0.012f);
                if (screen.z <= 0f) continue;
                float pixels = Vector2.Distance(screen, Input.mousePosition);
                if (pixels < best) { name = landmark.Key; best = pixels; }
            }
        }
        if (name != null) LandmarkSelected?.Invoke(name);
    }

    void SetMarkersVisible(bool visible)
    {
        bool legacyVisible = visible && verifiedPlacePositions.Count == 0;
        foreach (var marker in markerRenderers) if (marker != null) marker.enabled = legacyVisible;
        foreach (var pair in markerColliders) if (pair.Key != null) pair.Key.enabled = legacyVisible;
        foreach (var marker in placeMarkerRenderers) if (marker != null) marker.enabled = false;
        foreach (var pair in placeMarkerColliders) if (pair.Key != null) pair.Key.enabled = visible;
    }

    void ApplyCampusMaterials(Renderer[] renderers)
    {
        var cache = new Dictionary<string, Material>();
        foreach (var renderer in renderers)
        {
            if (renderer is ParticleSystemRenderer || renderer.GetComponentInParent<Canvas>() != null) continue;
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                Material original = materials[i];
                if (original == null) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                string meshName = filter != null && filter.sharedMesh != null ? filter.sharedMesh.name.ToLowerInvariant() : renderer.name.ToLowerInvariant();
                string key = meshName + ":" + original.name;
                Material replacement;
                if (!cache.TryGetValue(key, out replacement))
                {
                    string name = original.name.ToLowerInvariant();
                    Color source = original.HasProperty("_Color") ? original.color : Color.gray;
                    Color color = new Color(0.29f, 0.43f, 0.55f);
                    // The scene replaced many original materials with one shared pale material.
                    // The imported OBJ mesh names still retain their CityEngine material roles.
                    if (meshName.Contains("cityengineshapematerial") || meshName.EndsWith("cityenginematerial_11") || meshName.EndsWith("cityenginematerial_12"))
                        color = new Color(0.035f, 0.105f, 0.14f);
                    else if (meshName.EndsWith("cityenginematerial_4")) color = new Color(0.19f, 0.31f, 0.42f);
                    else if (meshName.EndsWith("cityenginematerial_5")) color = new Color(0.25f, 0.39f, 0.51f);
                    else if (meshName.EndsWith("cityenginematerial_6")) color = new Color(0.31f, 0.46f, 0.58f);
                    else if (meshName.EndsWith("cityenginematerial_7")) color = new Color(0.38f, 0.54f, 0.65f);
                    else if (meshName.EndsWith("cityenginematerial_8")) color = new Color(0.53f, 0.67f, 0.74f);
                    else if (meshName.Contains("water")) color = new Color(0.025f, 0.22f, 0.27f);
                    else if (meshName.Contains("cityenginematerial")) color = new Color(0.13f, 0.24f, 0.30f);
                    else if (name.Contains("floor") || name.Contains("ground") || name.Contains("grass") || name.Contains("tree") ||
                        (source.g > source.r * 1.18f && source.g > source.b * 1.12f))
                        color = new Color(0.075f, 0.17f, 0.20f);
                    else if (name.Contains("road") || name.Contains("sidewalk")) color = new Color(0.23f, 0.34f, 0.40f);
                    else if (name.Contains("water") || name.Contains("lake")) color = new Color(0.055f, 0.28f, 0.36f);
                    else if (name.Contains("line")) color = new Color(0.55f, 0.72f, 0.72f);
                    replacement = new Material(Shader.Find("Standard"));
                    replacement.name = "CampusRuntime_" + original.name;
                    replacement.color = color;
                    replacement.SetFloat("_Glossiness", 0.18f);
                    replacement.SetFloat("_Metallic", 0.05f);
                    cache.Add(key, replacement);
                    ownedMaterials.Add(replacement);
                }
                materials[i] = replacement;
            }
            renderer.sharedMaterials = materials;
        }
    }

    void ConfigureLighting()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.28f, 0.38f, 0.50f);
        RenderSettings.ambientEquatorColor = new Color(0.12f, 0.18f, 0.23f);
        RenderSettings.ambientGroundColor = new Color(0.035f, 0.06f, 0.08f);
        RenderSettings.ambientIntensity = 0.8f;
        RenderSettings.reflectionIntensity = 0.2f;
        foreach (var light in FindObjectsOfType<Light>())
        {
            if (light.gameObject.scene != gameObject.scene || light.type != LightType.Directional) continue;
            light.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            light.color = new Color(0.81f, 0.90f, 1f);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
        }
    }

    [ContextMenu("Log navigation diagnostics")]
    public void LogDiagnostics()
    {
        if (ViewCamera == null) return;
        Debug.Log($"[CampusNavigation] camera={ViewCamera.transform.position}, rect={ViewCamera.rect}, aspect={ViewCamera.aspect:F3}, walk={IsWalkMode}, player={player.position}, modelBounds={campusBounds}");
        if (environment == null) return;
        foreach (var renderer in environment.GetComponentsInChildren<Renderer>())
            Debug.Log($"[CampusNavigation] mesh={renderer.name} bounds={renderer.bounds}");
    }

    void OnDisable() { dragging = false; }
    void OnDestroy()
    {
        foreach (var material in ownedMaterials) if (material != null) Destroy(material);
    }
}
