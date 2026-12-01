using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using System.Collections.Generic;
using System.Collections;

/// <summary>
/// 南通大学3D校园可视化系统
/// 提供3D建筑、人员流动、设备状态的立体展示
/// </summary>
public class Campus3DVisualizer : MonoBehaviour
{
    [Header("3D场景组件")]
    public Transform campusRoot;              // 校园3D模型根节点
    public Transform[] buildingModels;        // 建筑物模型数组
    public Transform[] dormitoryModels;       // 宿舍楼模型
    public Transform[] labModels;             // 实验楼模型
    
    [Header("可视化效果")]
    public Material buildingNormalMaterial;   // 建筑正常材质
    public Material buildingHighlightMaterial; // 建筑高亮材质
    public Material buildingAlertMaterial;    // 建筑警报材质
    public GameObject personFlowPrefab;       // 人员流动效果预制体
    public GameObject dataNodePrefab;         // 数据节点预制体

    [Header("动态标签")]
    public Canvas worldSpaceCanvas;           // 世界空间画布
    public GameObject infoLabelPrefab;        // 信息标签预制体

    [Header("粒子系统")]
    public ParticleSystem campusAtmosphere;   // 校园氛围粒子
    public ParticleSystem dataFlowEffect;     // 数据流效果
    public ParticleSystem activityIndicator;  // 活动指示器

    private Dictionary<Transform, BuildingInfo> buildingInfos = new Dictionary<Transform, BuildingInfo>();
    private List<GameObject> activeLabels = new List<GameObject>();
    private List<GameObject> flowEffects = new List<GameObject>();
    private SmartCampusDataManager dataManager;

    [System.Serializable]
    public class BuildingInfo
    {
        public string buildingName;
        public BuildingType type;
        public int capacity;
        public int currentOccupancy;
        public float utilizationRate;
        public bool hasAlert;
        public Vector3 originalScale;
        public Color originalColor;
    }

    public enum BuildingType
    {
        Teaching,    // 教学楼
        Dormitory,   // 宿舍楼
        Laboratory,  // 实验楼
        Administration, // 行政楼
        Library,     // 图书馆
        Sports,      // 体育设施
        Dining       // 食堂
    }

    void Start()
    {
        InitializeVisualization();
        dataManager = FindObjectOfType<SmartCampusDataManager>();
        
        if (dataManager != null)
        {
            SmartCampusDataManager.OnDataUpdated += UpdateVisualization;
        }
        
        StartCoroutine(AnimationLoop());
    }

    /// <summary>
    /// 初始化3D可视化
    /// </summary>
    void InitializeVisualization()
    {
        InitializeBuildingData();
        SetupAtmosphereEffects();
        CreateCampusOverview();
    }

    /// <summary>
    /// 初始化建筑数据
    /// </summary>
    void InitializeBuildingData()
    {
        // 教学楼
        for (int i = 0; i < buildingModels.Length; i++)
        {
            if (buildingModels[i] != null)
            {
                var info = new BuildingInfo
                {
                    buildingName = $"教学楼{i + 1}",
                    type = BuildingType.Teaching,
                    capacity = Random.Range(800, 1500),
                    currentOccupancy = Random.Range(400, 1200),
                    originalScale = buildingModels[i].localScale,
                    originalColor = GetBuildingColor(buildingModels[i])
                };
                info.utilizationRate = (float)info.currentOccupancy / info.capacity;
                buildingInfos[buildingModels[i]] = info;
                
                // 添加点击事件
                AddBuildingInteraction(buildingModels[i]);
            }
        }

        // 宿舍楼
        for (int i = 0; i < dormitoryModels.Length; i++)
        {
            if (dormitoryModels[i] != null)
            {
                var info = new BuildingInfo
                {
                    buildingName = $"宿舍楼{i + 1}",
                    type = BuildingType.Dormitory,
                    capacity = Random.Range(300, 600),
                    currentOccupancy = Random.Range(250, 580),
                    originalScale = dormitoryModels[i].localScale,
                    originalColor = GetBuildingColor(dormitoryModels[i])
                };
                info.utilizationRate = (float)info.currentOccupancy / info.capacity;
                buildingInfos[dormitoryModels[i]] = info;
                
                AddBuildingInteraction(dormitoryModels[i]);
            }
        }

        // 实验楼
        for (int i = 0; i < labModels.Length; i++)
        {
            if (labModels[i] != null)
            {
                var info = new BuildingInfo
                {
                    buildingName = $"实验楼{i + 1}",
                    type = BuildingType.Laboratory,
                    capacity = Random.Range(200, 400),
                    currentOccupancy = Random.Range(100, 350),
                    originalScale = labModels[i].localScale,
                    originalColor = GetBuildingColor(labModels[i])
                };
                info.utilizationRate = (float)info.currentOccupancy / info.capacity;
                buildingInfos[labModels[i]] = info;
                
                AddBuildingInteraction(labModels[i]);
            }
        }
    }

    /// <summary>
    /// 获取建筑颜色
    /// </summary>
    Color GetBuildingColor(Transform building)
    {
        Renderer renderer = building.GetComponent<Renderer>();
        if (renderer != null && renderer.material != null)
        {
            return renderer.material.color;
        }
        return Color.white;
    }

    /// <summary>
    /// 添加建筑交互功能
    /// </summary>
    void AddBuildingInteraction(Transform building)
    {
        // 添加碰撞器（如果没有的话）
        if (building.GetComponent<Collider>() == null)
        {
            building.gameObject.AddComponent<BoxCollider>();
        }

        // 添加点击脚本
        BuildingClickHandler clickHandler = building.gameObject.AddComponent<BuildingClickHandler>();
        clickHandler.visualizer = this;
        clickHandler.buildingTransform = building;
    }

    /// <summary>
    /// 设置氛围效果
    /// </summary>
    void SetupAtmosphereEffects()
    {
        if (campusAtmosphere != null)
        {
            var main = campusAtmosphere.main;
            main.startLifetime = 8f;
            main.startSpeed = 2f;
            main.startSize = 1f;
            main.startColor = new Color(1f, 1f, 1f, 0.3f);
            main.maxParticles = 100;

            var emission = campusAtmosphere.emission;
            emission.rateOverTime = 5f;

            var shape = campusAtmosphere.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(200f, 50f, 200f);

            campusAtmosphere.Play();
        }

        SetupDataFlowEffect();
    }

    /// <summary>
    /// 设置数据流效果
    /// </summary>
    void SetupDataFlowEffect()
    {
        if (dataFlowEffect != null)
        {
            var main = dataFlowEffect.main;
            main.startLifetime = 3f;
            main.startSpeed = 20f;
            main.startSize = 0.5f;
            main.startColor = new Color(0.2f, 0.8f, 1f, 0.8f);

            var emission = dataFlowEffect.emission;
            emission.rateOverTime = 15f;

            // 创建连接各建筑的数据流路径
            CreateDataFlowPaths();
        }
    }

    /// <summary>
    /// 创建数据流路径
    /// </summary>
    void CreateDataFlowPaths()
    {
        if (buildingModels.Length < 2) return;

        for (int i = 0; i < buildingModels.Length - 1; i++)
        {
            if (buildingModels[i] != null && buildingModels[i + 1] != null)
            {
                StartCoroutine(CreateDataFlowBetweenBuildings(
                    buildingModels[i].position,
                    buildingModels[i + 1].position
                ));
            }
        }
    }

    /// <summary>
    /// 在建筑间创建数据流
    /// </summary>
    IEnumerator CreateDataFlowBetweenBuildings(Vector3 start, Vector3 end)
    {
        GameObject flowObject = new GameObject("DataFlow");
        flowObject.transform.SetParent(campusRoot);
        
        LineRenderer line = flowObject.AddComponent<LineRenderer>();
        line.material = CreateDataFlowMaterial();
        line.startWidth = 0.5f;
        line.endWidth = 0.5f;
        line.positionCount = 2;
        line.useWorldSpace = true;

        // 动画绘制数据流
        float duration = 2f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float progress = elapsed / duration;
            
            Vector3 currentEnd = Vector3.Lerp(start, end, progress);
            line.SetPosition(0, start);
            line.SetPosition(1, currentEnd);
            
            yield return null;
        }

        line.SetPosition(0, start);
        line.SetPosition(1, end);

        // 添加流动效果
        StartCoroutine(AnimateDataFlow(line));
        
        flowEffects.Add(flowObject);
    }

    /// <summary>
    /// 动画数据流
    /// </summary>
    IEnumerator AnimateDataFlow(LineRenderer line)
    {
        Material mat = line.material;
        float scrollSpeed = 2f;
        
        while (line != null)
        {
            float offset = Time.time * scrollSpeed;
            mat.SetTextureOffset("_MainTex", new Vector2(offset, 0));
            yield return new WaitForSeconds(0.02f);
        }
    }

    /// <summary>
    /// 创建数据流材质
    /// </summary>
    Material CreateDataFlowMaterial()
    {
        Material mat = new Material(Shader.Find("Sprites/Default"));
        mat.color = new Color(0.2f, 0.8f, 1f, 0.6f);
        return mat;
    }

    /// <summary>
    /// 创建校园总览
    /// </summary>
    void CreateCampusOverview()
    {
        // 创建校园中心指示器
        CreateCenterIndicator();
        
        // 初始化摄像机动画
        StartCoroutine(InitialCameraAnimation());
    }

    /// <summary>
    /// 创建中心指示器
    /// </summary>
    void CreateCenterIndicator()
    {
        GameObject centerIndicator = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        centerIndicator.name = "CampusCenter";
        centerIndicator.transform.SetParent(campusRoot);
        centerIndicator.transform.localPosition = Vector3.zero;
        centerIndicator.transform.localScale = new Vector3(20f, 0.5f, 20f);
        
        Renderer renderer = centerIndicator.GetComponent<Renderer>();
        Material centerMat = new Material(Shader.Find("Standard"));
        centerMat.color = new Color(0.2f, 0.8f, 1f, 0.3f);
        centerMat.SetFloat("_Mode", 3); // 透明模式
        renderer.material = centerMat;

        // 旋转动画
        centerIndicator.transform.DORotate(new Vector3(0, 360, 0), 10f, RotateMode.FastBeyond360)
            .SetLoops(-1, LoopType.Restart)
            .SetEase(Ease.Linear);

        // 呼吸效果
        centerIndicator.transform.DOScale(new Vector3(25f, 0.5f, 25f), 3f)
            .SetLoops(-1, LoopType.Yoyo)
            .SetEase(Ease.InOutSine);
    }

    /// <summary>
    /// 初始摄像机动画
    /// </summary>
    IEnumerator InitialCameraAnimation()
    {
        Camera mainCam = Camera.main;
        if (mainCam == null) yield break;

        Vector3 startPos = mainCam.transform.position;
        Vector3 targetPos = startPos + new Vector3(0, 50f, -100f);
        
        yield return mainCam.transform.DOMove(targetPos, 3f)
            .SetEase(Ease.OutCubic)
            .WaitForCompletion();
        
        yield return mainCam.transform.DOLookAt(campusRoot.position, 2f)
            .WaitForCompletion();
    }

    /// <summary>
    /// 更新可视化数据
    /// </summary>
    void UpdateVisualization(SmartCampusDataManager.CampusRealTimeData data)
    {
        UpdateBuildingStates(data);
        UpdatePersonFlow(data);
        UpdateActivityIndicators(data);
    }

    /// <summary>
    /// 更新建筑状态
    /// </summary>
    void UpdateBuildingStates(SmartCampusDataManager.CampusRealTimeData data)
    {
        foreach (var kvp in buildingInfos)
        {
            Transform building = kvp.Key;
            BuildingInfo info = kvp.Value;
            
            // 根据建筑类型更新数据
            switch (info.type)
            {
                case BuildingType.Teaching:
                    info.currentOccupancy = Random.Range(
                        Mathf.RoundToInt(data.activeClassrooms * 0.7f),
                        Mathf.RoundToInt(data.activeClassrooms * 1.2f)
                    );
                    break;
                case BuildingType.Laboratory:
                    info.currentOccupancy = Random.Range(
                        Mathf.RoundToInt(data.activeLabs * 0.8f),
                        Mathf.RoundToInt(data.activeLabs * 1.5f)
                    );
                    break;
                case BuildingType.Dormitory:
                    // 宿舍按时间变化
                    float timeOfDay = System.DateTime.Now.Hour;
                    float dormOccupancyRate = timeOfDay < 8 || timeOfDay > 22 ? 0.9f : 0.3f;
                    info.currentOccupancy = Mathf.RoundToInt(info.capacity * dormOccupancyRate);
                    break;
            }
            
            info.utilizationRate = (float)info.currentOccupancy / info.capacity;
            
            // 更新建筑视觉效果
            UpdateBuildingVisuals(building, info);
        }
    }

    /// <summary>
    /// 更新建筑视觉效果
    /// </summary>
    void UpdateBuildingVisuals(Transform building, BuildingInfo info)
    {
        // 根据利用率调整建筑高度和颜色
        float targetScale = info.originalScale.y * (0.8f + 0.4f * info.utilizationRate);
        building.DOScaleY(targetScale, 1f);

        // 根据利用率设置颜色
        Color targetColor;
        if (info.utilizationRate > 0.9f)
        {
            targetColor = Color.red; // 超负荷
            info.hasAlert = true;
        }
        else if (info.utilizationRate > 0.7f)
        {
            targetColor = Color.yellow; // 繁忙
            info.hasAlert = false;
        }
        else if (info.utilizationRate > 0.3f)
        {
            targetColor = Color.green; // 正常
            info.hasAlert = false;
        }
        else
        {
            targetColor = Color.blue; // 空闲
            info.hasAlert = false;
        }

        // 应用颜色变化
        Renderer renderer = building.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.material.DOColor(targetColor, 1f);
        }

        // 如果有警报，添加闪烁效果
        if (info.hasAlert)
        {
            StartCoroutine(FlashBuilding(building));
        }
    }

    /// <summary>
    /// 建筑闪烁效果
    /// </summary>
    IEnumerator FlashBuilding(Transform building)
    {
        Renderer renderer = building.GetComponent<Renderer>();
        if (renderer == null) yield break;

        Color originalColor = renderer.material.color;
        Color flashColor = Color.white;

        for (int i = 0; i < 3; i++)
        {
            renderer.material.color = flashColor;
            yield return new WaitForSeconds(0.2f);
            renderer.material.color = originalColor;
            yield return new WaitForSeconds(0.2f);
        }
    }

    /// <summary>
    /// 更新人员流动
    /// </summary>
    void UpdatePersonFlow(SmartCampusDataManager.CampusRealTimeData data)
    {
        // 清除旧的人员流动效果
        foreach (var effect in flowEffects)
        {
            if (effect != null) Destroy(effect);
        }
        flowEffects.Clear();

        // 根据人员数量创建流动效果
        int flowCount = Mathf.RoundToInt(data.onCampusStudents / 5000f * 10f);
        for (int i = 0; i < flowCount; i++)
        {
            StartCoroutine(CreatePersonFlowEffect());
        }
    }

    /// <summary>
    /// 创建人员流动效果
    /// </summary>
    IEnumerator CreatePersonFlowEffect()
    {
        if (personFlowPrefab == null || buildingModels.Length < 2) yield break;

        // 随机选择起点和终点
        Transform startBuilding = buildingModels[Random.Range(0, buildingModels.Length)];
        Transform endBuilding = buildingModels[Random.Range(0, buildingModels.Length)];
        
        while (endBuilding == startBuilding && buildingModels.Length > 1)
        {
            endBuilding = buildingModels[Random.Range(0, buildingModels.Length)];
        }

        GameObject person = Instantiate(personFlowPrefab);
        person.transform.position = startBuilding.position;
        person.transform.SetParent(campusRoot);

        // 移动动画
        yield return person.transform.DOMove(endBuilding.position, Random.Range(3f, 6f))
            .SetEase(Ease.InOutQuad)
            .WaitForCompletion();

        Destroy(person);
    }

    /// <summary>
    /// 更新活动指示器
    /// </summary>
    void UpdateActivityIndicators(SmartCampusDataManager.CampusRealTimeData data)
    {
        if (activityIndicator != null)
        {
            var emission = activityIndicator.emission;
            emission.rateOverTime = data.todayEvents * 2f; // 根据活动数量调整粒子发射率
        }
    }

    /// <summary>
    /// 动画循环
    /// </summary>
    IEnumerator AnimationLoop()
    {
        while (true)
        {
            // 周期性动画效果
            yield return new WaitForSeconds(Random.Range(5f, 10f));
            
            // 随机建筑呼吸效果
            if (buildingModels.Length > 0)
            {
                Transform randomBuilding = buildingModels[Random.Range(0, buildingModels.Length)];
                randomBuilding.DOPunchScale(Vector3.one * 0.1f, 1f, 5, 0.3f);
            }
        }
    }

    /// <summary>
    /// 建筑点击处理
    /// </summary>
    public void OnBuildingClicked(Transform building)
    {
        if (buildingInfos.ContainsKey(building))
        {
            BuildingInfo info = buildingInfos[building];
            ShowBuildingInfo(building, info);
            
            // 高亮建筑
            HighlightBuilding(building);
        }
    }

    /// <summary>
    /// 显示建筑信息
    /// </summary>
    void ShowBuildingInfo(Transform building, BuildingInfo info)
    {
        // 清除旧标签
        ClearActiveLabels();

        if (infoLabelPrefab != null && worldSpaceCanvas != null)
        {
            GameObject label = Instantiate(infoLabelPrefab, worldSpaceCanvas.transform);
            label.transform.position = building.position + Vector3.up * 10f;
            
            Text labelText = label.GetComponentInChildren<Text>();
            if (labelText != null)
            {
                labelText.text = $"{info.buildingName}\n" +
                               $"类型: {GetBuildingTypeName(info.type)}\n" +
                               $"容量: {info.capacity}\n" +
                               $"当前: {info.currentOccupancy}\n" +
                               $"利用率: {info.utilizationRate:P1}";
            }

            activeLabels.Add(label);
            
            // 3秒后自动隐藏
            StartCoroutine(HideLabelAfterDelay(label, 3f));
        }
    }

    /// <summary>
    /// 高亮建筑
    /// </summary>
    void HighlightBuilding(Transform building)
    {
        // 缩放动画
        building.DOPunchScale(Vector3.one * 0.2f, 1f, 5, 0.5f);
        
        // 颜色闪烁
        Renderer renderer = building.GetComponent<Renderer>();
        if (renderer != null)
        {
            Color originalColor = renderer.material.color;
            renderer.material.DOColor(Color.white, 0.3f)
                .SetLoops(2, LoopType.Yoyo)
                .OnComplete(() => renderer.material.color = originalColor);
        }
    }

    /// <summary>
    /// 获取建筑类型名称
    /// </summary>
    string GetBuildingTypeName(BuildingType type)
    {
        switch (type)
        {
            case BuildingType.Teaching: return "教学楼";
            case BuildingType.Dormitory: return "宿舍楼";
            case BuildingType.Laboratory: return "实验楼";
            case BuildingType.Administration: return "行政楼";
            case BuildingType.Library: return "图书馆";
            case BuildingType.Sports: return "体育设施";
            case BuildingType.Dining: return "食堂";
            default: return "未知";
        }
    }

    /// <summary>
    /// 延时隐藏标签
    /// </summary>
    IEnumerator HideLabelAfterDelay(GameObject label, float delay)
    {
        yield return new WaitForSeconds(delay);
        
        if (label != null)
        {
            label.GetComponent<CanvasGroup>()?.DOFade(0f, 0.5f)
                .OnComplete(() => {
                    activeLabels.Remove(label);
                    Destroy(label);
                });
        }
    }

    /// <summary>
    /// 清除活动标签
    /// </summary>
    void ClearActiveLabels()
    {
        foreach (var label in activeLabels)
        {
            if (label != null) Destroy(label);
        }
        activeLabels.Clear();
    }

    void OnDestroy()
    {
        if (dataManager != null)
        {
            SmartCampusDataManager.OnDataUpdated -= UpdateVisualization;
        }
        ClearActiveLabels();
    }
}

/// <summary>
/// 建筑点击处理器
/// </summary>
public class BuildingClickHandler : MonoBehaviour
{
    public Campus3DVisualizer visualizer;
    public Transform buildingTransform;

    void OnMouseDown()
    {
        if (visualizer != null)
        {
            visualizer.OnBuildingClicked(buildingTransform);
        }
    }
}

// 临时的 SmartCampusDataManager 实现
public class SmartCampusDataManager : MonoBehaviour
{
    public static System.Action<CampusRealTimeData> OnDataUpdated;

    public struct CampusRealTimeData
    {
        public int onCampusStudents;
        public int activeClassrooms;
        public int activeLabs;
        public int todayEvents;
    }

    void Start()
    {
        // 模拟数据更新
        InvokeRepeating(nameof(SimulateDataUpdate), 0f, 5f);
    }

    void SimulateDataUpdate()
    {
        var data = new CampusRealTimeData
        {
            onCampusStudents = Random.Range(20000, 50000),
            activeClassrooms = Random.Range(100, 500),
            activeLabs = Random.Range(50, 200),
            todayEvents = Random.Range(5, 20)
        };
        OnDataUpdated?.Invoke(data);
    }
}