#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace NTU.SmartCampus.EditorTools
{
    public static class BuildTools
    {
        private const string DefaultWindowsFolder = "../../Builds/NTU/Windows";
        private const string DefaultWebGLFolder = "../../Builds/NTU/WebGL";

        [MenuItem("南通大学/发布/构建 Windows(64-bit)")]
        public static void BuildWindows64()
        {
            if (!EnsureScenesConfigured()) return;
            var outDir = AskOutputFolder("选择 Windows 出包目录", DefaultWindowsFolder);
            if (string.IsNullOrEmpty(outDir)) return;

            var exeName = PlayerSettings.productName;
            if (!exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                exeName += ".exe";
            var locationPathName = Path.Combine(outDir, exeName);

            var options = new BuildPlayerOptions
            {
                scenes = GetEnabledScenes(),
                locationPathName = locationPathName,
                target = BuildTarget.StandaloneWindows64,
                options = AskDevBuildOption()
            };

            DoBuild(options);
        }

        [MenuItem("南通大学/发布/构建 WebGL")]
        public static void BuildWebGL()
        {
            if (!EnsureScenesConfigured()) return;
            var outDir = AskOutputFolder("选择 WebGL 出包目录", DefaultWebGLFolder);
            if (string.IsNullOrEmpty(outDir)) return;

            // 建议：Brotli + Decompression Fallback 便于静态托管环境（如 GitHub Pages）
            var prevCompression = PlayerSettings.WebGL.compressionFormat;
            var prevFallback = PlayerSettings.WebGL.decompressionFallback;

            try
            {
                if (EditorUtility.DisplayDialog("发布建议",
                    "建议使用 Brotli 压缩并开启 Decompression Fallback，以便在无法设置服务器响应头时仍能运行（如 GitHub Pages）。\n\n是否临时应用该设置进行构建？",
                    "应用", "保持现状"))
                {
                    PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
                    PlayerSettings.WebGL.decompressionFallback = true;
                }

                var options = new BuildPlayerOptions
                {
                    scenes = GetEnabledScenes(),
                    locationPathName = outDir,
                    target = BuildTarget.WebGL,
                    options = AskDevBuildOption()
                };

                DoBuild(options);
            }
            finally
            {
                // 还原设置
                PlayerSettings.WebGL.compressionFormat = prevCompression;
                PlayerSettings.WebGL.decompressionFallback = prevFallback;
            }
        }

        private static string[] GetEnabledScenes()
        {
            return EditorBuildSettings.scenes
                .Where(s => s.enabled)
                .Select(s => s.path)
                .ToArray();
        }

        private static bool EnsureScenesConfigured()
        {
            var scenes = GetEnabledScenes();
            if (scenes.Length > 0) return true;

            if (!EditorUtility.DisplayDialog("未配置 Build Settings",
                "当前没有勾选任何场景。是否自动扫描 Assets/Scenes 下的 .unity 并加入 Build Settings？",
                "扫描并加入", "取消"))
            {
                return false;
            }

            var scenePaths = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Distinct()
                .ToArray();

            if (scenePaths.Length == 0)
            {
                EditorUtility.DisplayDialog("未找到场景",
                    "未在 Assets/Scenes 下找到任何 .unity 场景，请手动打开 File > Build Settings 添加。",
                    "知道了");
                return false;
            }

            var list = EditorBuildSettings.scenes.ToList();
            foreach (var p in scenePaths)
            {
                if (list.Any(s => s.path == p)) continue;
                list.Add(new EditorBuildSettingsScene(p, true));
            }
            EditorBuildSettings.scenes = list.ToArray();
            EditorUtility.DisplayDialog("已更新 Build Settings",
                $"已将 {scenePaths.Length} 个场景加入 Build Settings。",
                "好");
            return true;
        }

        private static BuildOptions AskDevBuildOption()
        {
            var isDev = EditorUtility.DisplayDialog("构建选项",
                "是否以 Development Build 构建（包含调试符号与 Profiler）？",
                "Development", "Release");
            var opts = BuildOptions.None;
            if (isDev)
            {
                opts |= BuildOptions.Development | BuildOptions.AllowDebugging | BuildOptions.ConnectWithProfiler;
            }
            return opts;
        }

        private static void DoBuild(BuildPlayerOptions options)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(options.locationPathName) ?? options.locationPathName);
            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                EditorUtility.RevealInFinder(options.locationPathName);
                EditorUtility.DisplayDialog("构建成功",
                    $"平台: {summary.platform}\n大小: {EditorUtility.FormatBytes((long)summary.totalSize)}\n耗时: {summary.totalTime}\n输出: {options.locationPathName}",
                    "确定");
                Debug.Log($"✅ 构建成功: {summary.outputPath}");
            }
            else if (summary.result == BuildResult.Failed)
            {
                EditorUtility.DisplayDialog("构建失败", "请打开 Console 查看错误详情。", "确定");
                Debug.LogError("❌ 构建失败");
            }
            else if (summary.result == BuildResult.Cancelled)
            {
                Debug.LogWarning("⚠️ 构建被取消");
            }
        }

        private static string AskOutputFolder(string title, string defaultRelative)
        {
            var projectDir = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var defaultDir = Path.GetFullPath(Path.Combine(projectDir, defaultRelative)).Replace('\\', '/');
            if (!Directory.Exists(defaultDir)) Directory.CreateDirectory(defaultDir);
            var selected = EditorUtility.SaveFolderPanel(title, defaultDir, "");
            return selected;
        }
    }
}
#endif
