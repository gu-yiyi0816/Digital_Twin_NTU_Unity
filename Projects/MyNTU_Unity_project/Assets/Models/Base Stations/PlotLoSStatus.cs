using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class PlotLoSStatus : MonoBehaviour
{
    public string dataFilePath = "Assets/unity_plot_data.csv";  // 数据文件路径
    public GameObject uePrefab;  // 用于绘制用户位置的小球预制件
    public Color losColor = Color.green;    // LoS 状态颜色 (绿色)
    public Color nlosColor = Color.red;     // NLoS 状态颜色 (红色)
    public Color noPathColor = Color.blue;  // 无路径状态颜色 (蓝色)
    public Transform parentObject;          // 用户对象的父对象

    void Start()
    {
        LoadDataAndPlot();
    }

    void LoadDataAndPlot()
    {
        // 确保父对象存在，如果没有指定则创建一个新空对象作为父对象
        if (parentObject == null)
        {
            GameObject parent = new GameObject("UserObjectsParent");
            parentObject = parent.transform;
        }

        string[] dataLines = File.ReadAllLines(dataFilePath);

        foreach (string line in dataLines)
        {
            // 解析每一行的数据
            string[] values = line.Split(',');
            float z = float.Parse(values[0]); // 原来的 x 坐标现在作为 z
            float x = float.Parse(values[1]);  // 原来的 y 坐标现在作为 x
            int losStatus = int.Parse(values[2]);

            // 设置颜色和位置
            Color userColor;
            switch (losStatus)
            {
                case 1:
                    userColor = losColor;  // LoS
                    break;
                case 0:
                    userColor = nlosColor;  // NLoS
                    break;
                case -1:
                    userColor = noPathColor;  // 无路径
                    break;
                default:
                    userColor = Color.white;
                    break;
            }

            // 创建用户对象并设置父对象，将 x 和 z 位置调换
            GameObject ueObject = Instantiate(uePrefab, new Vector3(x-330, 10, z-440), Quaternion.identity, parentObject);
            ueObject.GetComponent<Renderer>().material.color = userColor;
            ueObject.transform.localScale = Vector3.one * 0.5f;  // 设置用户对象的大小
        }
    }
}
