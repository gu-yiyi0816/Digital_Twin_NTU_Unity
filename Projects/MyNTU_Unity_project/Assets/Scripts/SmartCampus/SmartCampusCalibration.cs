using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class SmartCampusDashboard
{
    [Serializable] sealed class CalibrationAsset
    {
        public double[] xCoefficients, zCoefficients;
        public CalibrationAnchor[] anchors;
    }
    [Serializable] sealed class CalibrationAnchor
    {
        public string id;
        public double[] pixel, worldXZ;
        public double residual;
        [NonSerialized] public double x, z, distance;
    }
    CalibrationAsset calibration;
    string calibrationIssue;
    double calibrationRms, calibrationMax;
    int calibrationIndex, calibrationMaxIndex;
    static string CalNumber(double n) => n.ToString("0.00", CultureInfo.InvariantCulture);
    static bool CalFinite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
    static bool CalVector(double[] a, int count) => a != null && a.Length == count && Array.TrueForAll(a, CalFinite);
    static double MapValue(double[] c, double[] pixel) => c[0] * pixel[0] + c[1] * pixel[1] + c[2];

    void OpenCalibration()
    {
        if (calibration == null)
        {
            var file = Resources.Load<TextAsset>("SmartCampus/map-calibration");
            calibrationIssue = ReadCalibration(file == null ? null : file.text);
        }
        DrawCalibration();
    }

    string ReadCalibration(string json)
    {
        calibration = null;
        if (string.IsNullOrWhiteSpace(json)) return "配准数据尚未载入。";
        CalibrationAsset data;
        try { data = JsonUtility.FromJson<CalibrationAsset>(json); }
        catch (ArgumentException) { return "配准文件格式无法识别。"; }
        if (data == null || !CalVector(data.xCoefficients, 3) || !CalVector(data.zCoefficients, 3))
            return "仿射系数缺失或无效。";
        var det = data.xCoefficients[0] * data.zCoefficients[1] - data.xCoefficients[1] * data.zCoefficients[0];
        if (!CalFinite(det) || Math.Abs(det) < 1e-10) return "配准变换不可逆。";
        if (data.anchors == null || data.anchors.Length != 10) return "本版核验应包含十个控制点，文件记录与预期不符。";
        var ids = new HashSet<string>(StringComparer.Ordinal);
        double sumSquares = 0, largest = -1; int largestIndex = 0;
        for (int i = 0; i < data.anchors.Length; i++)
        {
            var a = data.anchors[i];
            if (a == null || string.IsNullOrWhiteSpace(a.id) || !ids.Add(a.id) || !CalVector(a.pixel,2) || !CalVector(a.worldXZ,2))
                return "控制点标识重复或坐标缺失。";
            a.x = MapValue(data.xCoefficients,a.pixel); a.z = MapValue(data.zCoefficients,a.pixel);
            double dx = a.x - a.worldXZ[0], dz = a.z - a.worldXZ[1];
            a.distance = Math.Sqrt(dx * dx + dz * dz);
            if (!CalFinite(a.distance) || !CalFinite(a.residual) || a.residual < 0 || Math.Abs(a.distance - a.residual) > .01)
                return "控制点 " + a.id + " 的重算结果与配准记录不符。";
            sumSquares += a.distance * a.distance;
            if (a.distance > largest) { largest = a.distance; largestIndex = i; }
        }
        double rms = Math.Sqrt(sumSquares / data.anchors.Length);
        if (!CalFinite(rms)) return "均方根残差超出可计算范围。";
        calibration=data; calibrationRms=rms; calibrationMax=largest; calibrationMaxIndex=largestIndex;
        return null;
    }

    string CalibrationName(CalibrationAnchor a)
    {
        var place = navigation.Directory == null ? null : navigation.Directory.Find(a.id);
        return place == null ? a.id : place.name;
    }
    void SelectCalibrationAnchor(int index)
    {
        if (calibration == null || index < 0 || index >= calibration.anchors.Length) return;
        calibrationIndex=index; DrawCalibration();
    }
    void FocusCalibrationAnchor()
    {
        if (calibration == null) return;
        var id=calibration.anchors[calibrationIndex].id;
        var place=navigation.Directory.Find(id);
        if (place == null || !navigation.VerifiedPlacePositions.ContainsKey(id)) return;
        ShowPage(1); SelectExplorerPlace(place);
    }
    void DrawCalibration()
    {
        navigation.PauseTour(); CloseModal();
        modal=Modal("校园漫游  /  开发者工具",1510,868);
        Label(modal,"空间配准核验",40,90,985,72,39,White,FontStyle.Bold).verticalOverflow=VerticalWrapMode.Overflow;
        if (calibration == null)
        {
            Label(modal,"暂时无法核验",42,216,940,65,29,White);
            Label(modal,calibrationIssue ?? "配准数据尚未载入。",42,301,1350,84,21,Muted);
            return;
        }
        Label(modal,"将示意图像素换算为模型 X / Z，与七个建筑轮廓中心和三个校门定位点逐一比较。",43,162,1420,44,19,Muted);
        var anchors=calibration.anchors;
        CalibrationMetric(40, "拟合控制点", anchors.Length.ToString()+" 处");
        CalibrationMetric(526,"均方根残差（RMSE）",CalNumber(calibrationRms));
        CalibrationMetric(1012,"最大残差 · "+CalibrationName(anchors[calibrationMaxIndex]),CalNumber(calibrationMax));
        Label(modal,"选择控制点",42,317,420,47,24,White,FontStyle.Bold);
        for (int i=0;i<anchors.Length;i++)
        {
            int index=i; var a=anchors[i];
            float x=42+(i/5)*286, y=379+(i%5)*68;
            var row=Button(modal,"",x,y,273,58,()=>SelectCalibrationAnchor(index),i==calibrationIndex?new Color32(34,81,78,255):Raised,15);
            Label(row.transform,CalibrationName(a),12,2,204,30,16,White,FontStyle.Bold);
            Label(row.transform,"残差  "+CalNumber(a.distance),12,29,220,22,12,i==calibrationIndex?Accent:Muted);
        }
        var current=anchors[calibrationIndex];
        var panel=Box(modal,"Calibration detail",641,326,827,397,Ink);
        Label(panel,CalibrationName(current),24,14,515,54,29,White,FontStyle.Bold);
        Label(panel,current.id,26,66,590,31,15,Muted);
        CalRow(panel,115,"原图像素 (u, v)",current.pixel[0].ToString("0.##",CultureInfo.InvariantCulture)+" , "+current.pixel[1].ToString("0.##",CultureInfo.InvariantCulture));
        CalRow(panel,166,"仿射推算 (X, Z)",CalNumber(current.x)+" , "+CalNumber(current.z));
        CalRow(panel,217,"模型基准 (X, Z)",CalNumber(current.worldXZ[0])+" , "+CalNumber(current.worldXZ[1]));
        CalRow(panel,268,"二维残差",CalNumber(current.distance)+"  模型单位");
        DrawCalibrationOffset(panel,current);
        Label(panel,"残差按模型平面内两点的欧氏距离计算。",26,340,770,36,15,Muted);
        Box(modal,"Calibration footer rule",42,747,1426,1,Line);
        Label(modal,"统计限于这十个拟合样本。距离以模型单位表示，尚未换算成米，也未经外业实测。",42,779,1062,43,16,Muted);
        var go=Button(modal,"在三维校园中定位  →",1128,767,338,60,FocusCalibrationAnchor,new Color32(27,88,79,255),19);
        go.interactable=navigation.VerifiedPlacePositions.ContainsKey(current.id);
    }
    void CalibrationMetric(float x,string title,string value)
    {
        var tile=Box(modal,"Calibration metric",x,221,456,82,Raised);
        Label(tile,title,16,4,426,29,15,Muted);
        Label(tile,value,16,29,426,49,28,White,FontStyle.Bold);
    }
    void CalRow(RectTransform panel,float y,string title,string value)
    {
        Label(panel,title,25,y,190,35,17,Muted);
        Label(panel,value,220,y,308,35,19,White,FontStyle.Bold);
    }
    void DrawCalibrationOffset(RectTransform panel,CalibrationAnchor a)
    {
        var area=Box(panel,"Residual plot",536,99,261,218,Panel);
        const float ox=127,oy=106;
        Box(area,"X axis",22,oy,213,1,Line); Box(area,"Z axis",ox,17,1,178,Line);
        Label(area,"+X",222,oy+3,30,23,12,Muted); Label(area,"+Z",ox+5,8,34,21,12,Muted);
        float scale=calibrationMax > 0 ? (float)(78/calibrationMax) : 1f;
        Vector2 origin=new Vector2(ox,oy), end=origin+new Vector2((float)(a.x-a.worldXZ[0]),(float)(a.worldXZ[1]-a.z))*scale;
        DrawItineraryLine(area,origin,end,2,Accent);
        Box(area,"Reference point",ox-4,oy-4,8,8,White);
        Box(area,"Estimated point",end.x-3,end.y-3,6,6,Accent);
        Label(area,"白：模型基准     绿：仿射推算",10,187,241,28,13,Muted,FontStyle.Normal,TextAnchor.MiddleCenter);
    }
}