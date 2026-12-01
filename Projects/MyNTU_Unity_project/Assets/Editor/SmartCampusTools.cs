#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class SmartCampusTools
{
    static string OutputFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Builds/NTU_CampusUI"));

    [MenuItem("南通大学/新版界面/生成 Windows 程序")]
    public static void BuildWindows()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("请先退出播放，再生成程序。"); return; }
        Directory.CreateDirectory(OutputFolder);
        PlayerSettings.defaultScreenWidth = 1600;
        PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.resizableWindow = true;
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = Path.Combine(OutputFolder, "NTU_CampusUI.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        string summary = "SmartCampusBuild: " + result.summary.result + " | " + result.summary.totalSize + " bytes | " + result.summary.outputPath;
        File.WriteAllText(Path.Combine(OutputFolder, "BuildResult.txt"), summary);
        if (result.summary.result == BuildResult.Succeeded) Debug.Log(summary);
        else if (Application.isBatchMode) throw new System.Exception(summary);
        else Debug.LogError(summary);
    }

    [MenuItem("南通大学/新版界面/保存当前预览")]
    public static void CapturePreview()
    {
        if (!EditorApplication.isPlaying) { Debug.LogWarning("请先运行入口场景再保存预览。"); return; }
        string folder = Path.Combine(OutputFolder, "Previews");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "SmartCampus_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
        ScreenCapture.CaptureScreenshot(path);
        Debug.Log("SmartCampusPreview: " + path);
    }
}
#endif
