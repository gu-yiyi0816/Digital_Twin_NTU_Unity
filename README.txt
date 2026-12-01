F:\Unity 目录说明（2026-12-01）

Projects\MyNTU_Unity_project      智慧校园交互界面的 Unity 工程（Unity 2022.3.62f2c1），说明见工程内 README.md
Builds\NTU_CampusUI               交互界面 Windows 构建：NTU_CampusUI.exe
Research\NTUTrafficTwin            校园交通数字孪生研究工程：Unity 渲染 + 本机桥接服务 + SUMO 仿真；
                                   运行程序 Build\NTU_TrafficResearch.exe，说明见 开始使用.txt 与 项目索引.md
Showcase\NTUCampusUI               交互界面的项目宣传与使用教程视频（Deliverables）、各平台宣传稿与配图（Publication\宣传稿）与开源副本（GitHub）
Research\NTUTrafficTwin\Showcase   交通仿真的项目宣传与使用教程视频（Deliverables）
Research\NTUTrafficTwin\Publication  交通仿真的各平台宣传稿与配图（宣传稿）及代码样例包
Releases\NTUWirelessLab、Environments\ntu-wireless-rt   无线平台的发布包与运行环境

Unity 编辑器：D:\Unity_Project\2022.3.62f2-x86_64\Editor\Unity.exe；Unity Hub 新建项目默认位置为 F:\Unity\Projects。
F 盘是 exFAT 外接 SSD；使用 Unity 时保持连接，关闭 Unity 后再安全弹出。

GitHub 仓库：git@github.com:gu-yiyi0816/Digital_Twin_NTU_Unity.git
  仓库只收录自研内容：两个 Unity 工程的脚本、场景与资源配置，交通仿真的桥接服务、场景与指标脚本，宣传视频与宣传稿。
  宣传视频（*.mp4）通过 Git LFS 存储，克隆前先执行 git lfs install。
  以下内容未上传，克隆后需自行准备：
    · 第三方素材：Chart And Graph（Unity Asset Store）、Pladin Models、Package Manager 示例（Assets/Samples）、
      TextMesh Pro 的 Examples & Extras；按原渠道导入到 Projects\MyNTU_Unity_project\Assets 对应目录。
    · Unity 自动生成目录（Library、Temp、Logs 等）：首次用 Unity 打开工程时自动重建。
    · Windows 构建（Builds、Research\NTUTrafficTwin\Build）：在 Unity 中重新构建。
    · 原始实验数据（Research\NTUTrafficTwin 下的 datasets、runs、logs 与回放报告）和 Python 环境（Environments）。
