# 智慧通大 · 啬园校区三维交互界面

Unity 2022.3.62f2c1 工程。构建只包含 `Assets/Scenes/NTU UI.unity`；界面在运行时由 `Assets/Scripts/SmartCampus` 生成，共六个栏目：校园总览、校园漫游、数据通大、校园资讯、校园服务、智慧交通。

## 目录

| 位置 | 内容 |
| --- | --- |
| `Assets/Scenes/NTU UI.unity` | 交互界面场景 |
| `Assets/Scripts/SmartCampus` | 界面、单一摄像机导航、地点目录、行程与行程库、空间配准、智慧交通演示、全屏浏览与内置录制器 |
| `Assets/Resources/SmartCampus` | `campus-places.json`（52 条地点，51 处已核对三维位置）、参考照片、着色器与字体 |
| `Docs` | 当前项目说明、界面说明、建筑与智慧交通资料核验、模型配准记录 |

## 构建

菜单“南通大学 → 新版界面 → 生成 Windows 程序”，或命令行：

```
Unity.exe -batchmode -quit -buildTarget Win64 -projectPath "F:\Unity\Projects\MyNTU_Unity_project" -executeMethod SmartCampusTools.BuildWindows
```

输出 `F:\Unity\Builds\NTU_CampusUI\NTU_CampusUI.exe`，结果写入同目录 `BuildResult.txt`。分发时保留可执行文件同目录的全部资源。

## 操作

右键拖动旋转 · 滚轮缩放 · WASD 移动 · F 全屏浏览（校园总览、校园漫游页）· Esc 返回界面。

## 演示录制

```
NTU_CampusUI.exe -showcase-record <输出文件夹> -showcase-ffmpeg <ffmpeg.exe> [-showcase-shots campus_hero,home_page,...]
```

录制器以固定 30 帧步长驱动真实界面与按钮点击，逐帧输出 1920 × 1080 片段，结束后恢复本机行程、收藏与行程库。

## 相关位置

- 交通研究独立工程：`F:\Unity\Research\NTUTrafficTwin`
- 项目宣传与使用教程视频：`F:\Unity\Showcase\NTUCampusUI\Deliverables`

详细说明见 [当前项目与存储说明](Docs/当前项目与存储说明.md) 与 [智慧校园界面说明](Docs/智慧校园界面说明.md)。
