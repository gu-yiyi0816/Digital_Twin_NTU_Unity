using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class BaseStationManager : MonoBehaviour
{
    [System.Serializable]
    public class BaseStation
    {
        public int id;
        public GameObject gameObject;
        public Canvas uiCanvas;
        public TextMeshProUGUI canvasText;  // 基站画布上的文本
        public GameObject LoS_statusFigure;  // 基站的 Pathloss Status Figure
        public GameObject path_dBFigure;  // 基站的 Pathloss Figure
    }

    public List<BaseStation> baseStations;      // 基站信息列表
    public Transform group1Panel;               // Group1 的按钮面板
    public Transform group2Panel;               // Group2 的按钮面板
    public Button LoS_statusButton;               // Pathloss 按钮
    public Button path_dBButton;               // Path_dB 按钮

    private Dictionary<int, Button> group1Buttons = new Dictionary<int, Button>();  // Group1中的按钮
    private Dictionary<int, Button> group2Buttons = new Dictionary<int, Button>();  // Group2中的按钮
    private int selectedBaseStationGroup1 = -1;  // 当前被选中的group1基站ID
    private int selectedBaseStationGroup2 = -1;  // 当前被选中的group2基站ID

    void Start()
    {
        InitializeBaseStations();
        LinkButtonsToBaseStations(group1Panel, 1);
        LinkButtonsToBaseStations(group2Panel, 2);
        LinkPathlossButton();
    }

    // 初始化基站的透明度和 UI Canvas
    void InitializeBaseStations()
    {
        foreach (var bs in baseStations)
        {
            if (bs.gameObject == null || bs.uiCanvas == null || bs.canvasText == null)
            {
                Debug.LogError("BaseStation gameObject, uiCanvas, or canvasText is not set for base station ID: " + bs.id);
                continue;
            }

            SetTransparency(bs.gameObject, 0.5f);  // 设置透明度为 0.5
            bs.uiCanvas.gameObject.SetActive(false);  // 隐藏基站的画布
            bs.canvasText.color = Color.white;  // 默认文本颜色为白色
            bs.LoS_statusFigure.transform.localScale = Vector3.zero;  // 隐藏 pathloss_figure
            bs.path_dBFigure.transform.localScale = Vector3.zero;  // 隐藏 pathloss_figure
        }
    }

    // 将按钮与基站关联，并添加点击事件
    void LinkButtonsToBaseStations(Transform groupPanel, int groupID)
    {
        Button[] buttons = groupPanel.GetComponentsInChildren<Button>();
        for (int i = 0; i < buttons.Length && i < baseStations.Count; i++)
        {
            int bsID = baseStations[i].id;

            TextMeshProUGUI buttonText = buttons[i].GetComponentInChildren<TextMeshProUGUI>();
            if (buttonText == null)
            {
                Debug.LogError("Button in group panel for group ID: " + groupID + " is missing a TextMeshProUGUI component.");
                continue;
            }

            buttonText.text = "BS " + bsID;
            buttons[i].onClick.AddListener(() => OnBaseStationButtonClicked(bsID, groupID));

            // 将按钮存入字典，以便后续改变其颜色
            if (groupID == 1)
                group1Buttons[bsID] = buttons[i];
            else
                group2Buttons[bsID] = buttons[i];
        }
    }
    // 绑定 Pathloss 按钮事件
    void LinkPathlossButton()
    {
        if (LoS_statusButton == null)
        {
            Debug.LogError("Pathloss Button is not assigned.");
            return;
        }

        LoS_statusButton.onClick.AddListener(OnLoSStatusButtonClicked);
        path_dBButton.onClick.AddListener(OnPath_dBButtonClicked);
    }

    // 基站按钮点击事件处理
    void OnBaseStationButtonClicked(int bsID, int groupID)
    {
        // 检查是否已经在另一面板中选择了同一个基站
        if (groupID == 1 && selectedBaseStationGroup2 == bsID)
        {
            Debug.Log("该基站已被 Group 2 选择，不能再次选择！");
            return;
        }
        else if (groupID == 2 && selectedBaseStationGroup1 == bsID)
        {
            Debug.Log("该基站已被 Group 1 选择，不能再次选择！");
            return;
        }

        if (groupID == 1)
        {
            // 仅更新 group1 的按钮颜色
            foreach (var button in group1Buttons.Values)
            {
                SetButtonColor(button, Color.white);  // 重置为白色
            }
            SetButtonColor(group1Buttons[bsID], new Color(0f, 0.5f, 0f));  // 设置当前按钮为深绿色

            // 将基站 canvasText 颜色改为深绿色
            BaseStation selectedBaseStation = baseStations.Find(bs => bs.id == bsID);
            if (selectedBaseStation != null)
            {
                selectedBaseStation.canvasText.color = new Color(0f, 0.5f, 0f);
            }

            // 更新选中的基站ID
            selectedBaseStationGroup1 = bsID;
        }
        else if (groupID == 2)
        {
            // 仅更新 group2 的按钮颜色
            foreach (var button in group2Buttons.Values)
            {
                SetButtonColor(button, Color.white);  // 重置为白色
            }
            SetButtonColor(group2Buttons[bsID], new Color(1f, 0.5f, 0f));  // 设置当前按钮为橙色

            // 将基站 canvasText 颜色改为橙色
            BaseStation selectedBaseStation = baseStations.Find(bs => bs.id == bsID);
            if (selectedBaseStation != null)
            {
                selectedBaseStation.canvasText.color = new Color(1f, 0.5f, 0f);
            }

            // 更新选中的基站ID
            selectedBaseStationGroup2 = bsID;
        }

        UpdateBaseStationState();  // 更新基站的透明度和 Canvas 显示状态
    }
    // Pathloss 按钮点击事件处理
    void OnLoSStatusButtonClicked()
    {
        if (selectedBaseStationGroup1 == -1)
        {
            Debug.Log("No base station selected in Group 1.");
            return;
        }

        // 显示选中基站的 LoS status_figure
        BaseStation selectedBaseStation = baseStations.Find(bs => bs.id == selectedBaseStationGroup1);
        if (selectedBaseStation != null)
        {
            selectedBaseStation.LoS_statusFigure.transform.localScale = Vector3.one;  // 显示 LoS status Figure
            Debug.Log("Pathloss Status Figure displayed for BS ID: " + selectedBaseStationGroup1);
        }
    }
    // Pathloss 按钮点击事件处理
    void OnPath_dBButtonClicked()
    {
        if (selectedBaseStationGroup1 == -1)
        {
            Debug.Log("No base station selected in Group 1.");
            return;
        }

        // 显示选中基站的 path_dB_figure
        BaseStation selectedBaseStation = baseStations.Find(bs => bs.id == selectedBaseStationGroup1);
        if (selectedBaseStation != null)
        {
            selectedBaseStation.path_dBFigure.transform.localScale = Vector3.one;  // 显示 Pathloss Figure
            Debug.Log("Pathloss (dB) Figure displayed for BS ID: " + selectedBaseStationGroup1);
        }
    }
    // 根据选择更新基站透明度和 UI 显示状态
    void UpdateBaseStationState()
    {
        foreach (var bs in baseStations)
        {
            if (bs.id == selectedBaseStationGroup1 || bs.id == selectedBaseStationGroup2)
            {
                SetTransparency(bs.gameObject, 0f);  // 设置透明度为 0
                bs.uiCanvas.gameObject.SetActive(true);  // 显示基站的画布
            }
            else
            {
                SetTransparency(bs.gameObject, 0.5f);  // 透明度恢复为 0.5
                bs.uiCanvas.gameObject.SetActive(false);  // 隐藏基站的画布
                bs.canvasText.color = Color.white;  // 未选择时重置文本颜色为白色
                bs.LoS_statusFigure.transform.localScale = Vector3.zero;  // 隐藏 LoS_statusfigure
                bs.path_dBFigure.transform.localScale = Vector3.zero;  // 隐藏 pathloss_figure
            }
        }
    }

    // 设置基站透明度
    void SetTransparency(GameObject obj, float alpha)
    {
        Renderer renderer = obj.GetComponent<Renderer>();
        if (renderer != null)
        {
            Color color = renderer.material.color;
            color.a = alpha;
            renderer.material.color = color;
        }
    }

    // 设置按钮的选中颜色
    void SetButtonColor(Button button, Color selectedColor)
    {
        ColorBlock cb = button.colors;
        cb.normalColor = selectedColor;  // 直接设置 normalColor 以生效
        cb.selectedColor = selectedColor;
        button.colors = cb;
    }
}
