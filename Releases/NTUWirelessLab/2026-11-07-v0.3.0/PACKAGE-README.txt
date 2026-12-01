Unity × SUMO｜南通大学数字孪生无线通信交互平台
v0.3.0 本地交付包 · 2026-11-07

源码提交：76c223cee0c7133565141b78eacf4c8679cad838
分支：feature/coherent-channel-engine

文件
  NTUWirelessLab-v0.3.0-Source.zip：该提交的完整 git archive，包含
  Unity 工程、校园资产、Python 后端、文档、测试和可复现依赖记录。
  不含 Unity Library、构建缓存、虚拟环境或生成的录制素材。

  NTUWirelessLab-v0.3.0-Windows.zip：当前已验收的 Windows Player，
  加上运行所需的已跟踪 Engine/Data/Traffic、配置与启动脚本、文档、
  无线环境锁和许可证。它不包含 Unity Editor、Python、SUMO 或 GPU venv。
  两份机器专属 StreamingAssets 配置已从该暂存副本移除；未包含
  local-paths.json。请先配置再启动，不要直接双击 exe 跳过首次配置。

首次运行（建议解压到 F 盘）
  在 Windows 包根目录打开 PowerShell。以下路径都是示例，请替换成
  自己已安装的 CPython 3.12 x64 和 SUMO 路径。

  1. 准备独立无线环境：
     .\setup-radio.ps1 -PythonExecutable C:\Path\Python312\python.exe -WhatIf
     .\setup-radio.ps1 -PythonExecutable C:\Path\Python312\python.exe
     .\setup-radio.ps1 -Diagnose

     默认环境在 F:\Unity\Environments\ntu-wireless-rt，亦可显式指定
     新的 -EnvironmentPath。已有环境只检查，不自动覆盖或升级。
     新安装从 PyPI 获取带精确版本与 SHA256 校验的依赖；需要网络。
     本版本验证组合：Sionna RT 2.2.0、Mitsuba 3.9.1、DrJit 1.5.0，
     原生 Windows x64 / NVIDIA CUDA。无需完整 Sionna PHY、TensorFlow
     或 PyTorch。详细范围、缓存位置和诊断见 Docs/radio-environment.txt。

  2. 写入本机路径：
     .\configure.ps1 -PythonExecutable C:\Path\Python312\python.exe -SumoHome F:\Tools\sumo -RadioPythonExecutable F:\Unity\Environments\ntu-wireless-rt\Scripts\python.exe

     configure.ps1 只生成当前解压目录的 local-paths.json 和运行包配置。
     SUMO 和可选感知环境说明见 README.md、使用说明.txt。

  3. 启动：
     .\launch.ps1

文档与校验
  操作说明：使用说明.txt、Docs/channel-workbench.txt。
  技术与验收摘要：Docs/channel-validation.txt、Docs/validation-summary.json。
  源码重建的本机 Unity Trigger 已知问题见 Docs/unity-build-environment.txt；
  它属于 Editor 构建阶段，不影响已验收 Player/GPU 运行。
  Windows 包内 PACKAGE-MANIFEST.json 记录提交、运行 DLL 与文件 SHA256。
  发布目录中的 release-manifest.json 和 SHA256SUMS.txt 提供两个 ZIP
  的文件清单与校验值；Docs/Font-License-NotoSansCJK.txt 附字体许可证。

人工操作录制（可选）
  本次运行包来自已验证的 BuildManual 构建，在包内映射为 Build 目录，
  正常启动仍使用 launch.ps1。已加入直接读取 Unity framebuffer 的人工录制器。
  它只记录实际操作，不驱动节点/车辆或修改仿真时间。
  FFmpeg 不在本包中；请自行准备可用的 FFmpeg 可执行文件。
  完成 configure.ps1 后，可在包根目录用实际本机路径运行：
  .\Build\NTU_WirelessLab.exe --manual-film --film-output "F:\Recordings\NTUWirelessLab" --film-ffmpeg "F:\Tools\ffmpeg\bin\ffmpeg.exe" -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
  F9开始、F10停止，等待Saved后再退出。完整说明见Docs/manual-recording.txt。
  不要照搬文档中开发机器的NTUTrafficTwin虚拟环境路径。

旧ca71799包和校验记录保留在发布目录_backup/pre-manual-ca71799。
运行包不携带原始录制帧、录屏或机器专属配置；成品视频作为独立Release附件。
