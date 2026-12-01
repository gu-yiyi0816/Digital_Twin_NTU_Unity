using UnityEngine;

// 通用的面板主题预设，集中管理颜色与动画参数
public enum PanelKind
{
    News,
    MediaWatch,
    Highlights,
    Stories,
    VideoNtu,
    DataNtu
}

public struct PanelTheme
{
    public Color leftColor;     // 左侧或单色主题色
    public Color rightColor;    // 右侧颜色（仅在 useDual=true 时有效）
    public bool useDual;        // 是否左右采用不同颜色
    public float sweepInterval; // 竖向扫描带一次扫描时长（秒）
    public float hdrPulseMul;   // HDR 发光脉冲强度乘子
}

public static class UIThemePresets
{
    public static PanelTheme Get(PanelKind kind)
    {
        switch (kind)
        {
            case PanelKind.News:
                return new PanelTheme
                {
                    leftColor = new Color(0.20f, 0.80f, 1.00f, 0.95f), // 青蓝
                    rightColor = new Color(0.20f, 0.80f, 1.00f, 0.95f),
                    useDual = false,
                    sweepInterval = 2.2f,
                    hdrPulseMul = 1.6f
                };
            case PanelKind.MediaWatch:
                return new PanelTheme
                {
                    leftColor = new Color(0.25f, 0.80f, 1.00f, 1.00f), // 冷色青蓝
                    rightColor = new Color(0.25f, 0.80f, 1.00f, 1.00f),
                    useDual = false,
                    sweepInterval = 2.6f,
                    hdrPulseMul = 1.6f
                };
            case PanelKind.Highlights:
                return new PanelTheme
                {
                    leftColor = new Color(1.00f, 0.65f, 0.25f, 1.00f), // 橙
                    rightColor = new Color(0.25f, 0.90f, 0.95f, 1.00f), // 青
                    useDual = true,
                    sweepInterval = 2.8f,
                    hdrPulseMul = 1.6f
                };
            case PanelKind.Stories:
                return new PanelTheme
                {
                    leftColor = new Color(1.00f, 0.85f, 0.40f, 1.00f), // 暖金
                    rightColor = new Color(1.00f, 0.85f, 0.40f, 1.00f),
                    useDual = false,
                    sweepInterval = 2.5f,
                    hdrPulseMul = 1.5f
                };
            case PanelKind.VideoNtu:
                return new PanelTheme
                {
                    leftColor = new Color(1.10f, 0.70f, 0.20f, 1.00f), // 琥珀/金
                    rightColor = new Color(1.10f, 0.70f, 0.20f, 1.00f),
                    useDual = false,
                    sweepInterval = 3.0f,
                    hdrPulseMul = 1.8f
                };
            case PanelKind.DataNtu:
                return new PanelTheme
                {
                    leftColor = new Color(1.00f, 0.80f, 0.30f, 1.00f), // 金黄
                    rightColor = new Color(1.00f, 0.80f, 0.30f, 1.00f),
                    useDual = false,
                    sweepInterval = 2.4f,
                    hdrPulseMul = 1.5f
                };
            default:
                return new PanelTheme
                {
                    leftColor = Color.white,
                    rightColor = Color.white,
                    useDual = false,
                    sweepInterval = 2.5f,
                    hdrPulseMul = 1.6f
                };
        }
    }
}
