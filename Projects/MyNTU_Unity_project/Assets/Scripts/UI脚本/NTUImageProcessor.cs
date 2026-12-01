using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 南通大学图片资源处理工具
/// 用于处理校徽、校训等图片的透明背景
/// </summary>
public class NTUImageProcessor : MonoBehaviour
{
    [Header("南通大学图片资源")]
    public Texture2D ntuLogo;              // 南通大学校徽
    public Texture2D ntuMotto;             // 校训图片
    public Texture2D historyImage;         // 历史沿革
    public Texture2D mowensuiSpirit;       // 莫文隋精神
    public Texture2D medicalGroup;         // 通医群体
    public Texture2D schoolBadge;          // 校标
    public Texture2D centuryMotto;         // 百年校训

    [Header("处理后的透明图片")]
    public Image logoDisplay;              // 校徽显示组件
    public Image mottoDisplay;             // 校训显示组件

    [Header("透明度处理参数")]
    [Range(0f, 1f)]
    public float whiteThreshold = 0.95f;   // 白色阈值
    [Range(0f, 1f)]
    public float transparencyLevel = 0f;   // 透明度级别

    void Start()
    {
        ProcessNTUImages();
    }

    /// <summary>
    /// 处理南通大学图片
    /// </summary>
    public void ProcessNTUImages()
    {
        // 处理校徽
        if (ntuLogo != null)
        {
            Texture2D processedLogo = RemoveWhiteBackground(ntuLogo);
            if (logoDisplay != null)
            {
                logoDisplay.sprite = CreateSpriteFromTexture(processedLogo);
            }
        }

        // 处理校训
        if (ntuMotto != null)
        {
            Texture2D processedMotto = RemoveWhiteBackground(ntuMotto);
            if (mottoDisplay != null)
            {
                mottoDisplay.sprite = CreateSpriteFromTexture(processedMotto);
            }
        }
    }

    /// <summary>
    /// 移除白色背景
    /// </summary>
    Texture2D RemoveWhiteBackground(Texture2D originalTexture)
    {
        // 创建可读写的纹理副本
        Texture2D readableTexture = MakeTextureReadable(originalTexture);
        
        // 创建新的纹理用于输出
        Texture2D processedTexture = new Texture2D(readableTexture.width, readableTexture.height, TextureFormat.RGBA32, false);
        
        Color[] pixels = readableTexture.GetPixels();
        
        for (int i = 0; i < pixels.Length; i++)
        {
            Color pixel = pixels[i];
            
            // 检测白色像素（RGB值都接近1）
            if (pixel.r >= whiteThreshold && pixel.g >= whiteThreshold && pixel.b >= whiteThreshold)
            {
                // 将白色像素设为透明
                pixels[i] = new Color(pixel.r, pixel.g, pixel.b, transparencyLevel);
            }
            else
            {
                // 保持非白色像素不变
                pixels[i] = pixel;
            }
        }
        
        processedTexture.SetPixels(pixels);
        processedTexture.Apply();
        
        return processedTexture;
    }

    /// <summary>
    /// 创建可读写的纹理副本
    /// </summary>
    Texture2D MakeTextureReadable(Texture2D originalTexture)
    {
        // 创建RenderTexture
        RenderTexture renderTexture = RenderTexture.GetTemporary(
            originalTexture.width, 
            originalTexture.height, 
            0, 
            RenderTextureFormat.Default, 
            RenderTextureReadWrite.Linear
        );
        
        // 将原始纹理渲染到RenderTexture
        Graphics.Blit(originalTexture, renderTexture);
        
        // 保存当前活动的RenderTexture
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = renderTexture;
        
        // 创建新的可读写纹理
        Texture2D readableTexture = new Texture2D(originalTexture.width, originalTexture.height);
        readableTexture.ReadPixels(new Rect(0, 0, renderTexture.width, renderTexture.height), 0, 0);
        readableTexture.Apply();
        
        // 恢复设置
        RenderTexture.active = previousActive;
        RenderTexture.ReleaseTemporary(renderTexture);
        
        return readableTexture;
    }

    /// <summary>
    /// 从纹理创建Sprite
    /// </summary>
    Sprite CreateSpriteFromTexture(Texture2D texture)
    {
        return Sprite.Create(
            texture, 
            new Rect(0, 0, texture.width, texture.height), 
            new Vector2(0.5f, 0.5f)
        );
    }

    /// <summary>
    /// 高级白色背景移除（支持渐变和阴影）
    /// </summary>
    Texture2D AdvancedWhiteBackgroundRemoval(Texture2D originalTexture)
    {
        Texture2D readableTexture = MakeTextureReadable(originalTexture);
        Texture2D processedTexture = new Texture2D(readableTexture.width, readableTexture.height, TextureFormat.RGBA32, false);
        
        Color[] pixels = readableTexture.GetPixels();
        
        for (int i = 0; i < pixels.Length; i++)
        {
            Color pixel = pixels[i];
            
            // 计算像素的亮度
            float brightness = (pixel.r + pixel.g + pixel.b) / 3f;
            
            // 计算与白色的相似度
            float whiteSimilarity = 1f - Mathf.Sqrt(
                Mathf.Pow(1f - pixel.r, 2) + 
                Mathf.Pow(1f - pixel.g, 2) + 
                Mathf.Pow(1f - pixel.b, 2)
            ) / Mathf.Sqrt(3f);
            
            // 根据相似度调整透明度
            if (whiteSimilarity >= whiteThreshold)
            {
                float alpha = 1f - ((whiteSimilarity - whiteThreshold) / (1f - whiteThreshold));
                pixels[i] = new Color(pixel.r, pixel.g, pixel.b, alpha * (1f - transparencyLevel));
            }
            else
            {
                pixels[i] = pixel;
            }
        }
        
        processedTexture.SetPixels(pixels);
        processedTexture.Apply();
        
        return processedTexture;
    }

#if UNITY_EDITOR
    /// <summary>
    /// 编辑器工具：批量处理图片
    /// </summary>
    [ContextMenu("批量处理NTU图片")]
    public void BatchProcessNTUImages()
    {
        string[] imagePaths = new string[]
        {
            "Assets/UI校园图片/NTUlogo.png",
            "Assets/UI校园图片/NTU校训.png"
        };

        foreach (string path in imagePaths)
        {
            Texture2D originalTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (originalTexture != null)
            {
                Texture2D processedTexture = RemoveWhiteBackground(originalTexture);
                
                // 保存处理后的图片
                string newPath = path.Replace(".png", "_transparent.png");
                SaveTextureAsPNG(processedTexture, newPath);
                
                Debug.Log($"已处理图片: {path} -> {newPath}");
            }
        }
        
        AssetDatabase.Refresh();
    }

    /// <summary>
    /// 保存纹理为PNG文件
    /// </summary>
    void SaveTextureAsPNG(Texture2D texture, string path)
    {
        byte[] pngData = texture.EncodeToPNG();
        System.IO.File.WriteAllBytes(path, pngData);
    }
#endif

    /// <summary>
    /// 实时预览透明效果
    /// </summary>
    public void PreviewTransparency()
    {
        ProcessNTUImages();
    }

    /// <summary>
    /// 重置为原始图片
    /// </summary>
    public void ResetToOriginal()
    {
        if (ntuLogo != null && logoDisplay != null)
        {
            logoDisplay.sprite = CreateSpriteFromTexture(ntuLogo);
        }
        
        if (ntuMotto != null && mottoDisplay != null)
        {
            mottoDisplay.sprite = CreateSpriteFromTexture(ntuMotto);
        }
    }
}