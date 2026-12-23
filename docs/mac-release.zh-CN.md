# Cat Quest：Mac 本地测试版

本文面向本地测试。签名、公证和 GitHub 正式发布请使用[双平台统一发布流程](desktop-release.zh-CN.md)。

这是面向 Apple Silicon（M 系列）、macOS 12 或更高版本的桌面版，使用 Unity 6000.3.10f1 / Mono 构建。支持离线任务、成长和无边框桌宠。

## 在 Mac 上运行

1. 把生成的整个 `CatQuest-Mac-*.zip` 复制到 Mac，再用访达解压。不要在 Windows 解压后只复制应用的可执行文件。
2. 将 `Cat Quest.app` 放到你选择的文件夹，双击启动；无需安装 Unity 或 Xcode。
3. 这是尚未经过 Apple Developer ID 签名和公证的测试包。如果 macOS 阻止打开，在确认是自己构建的文件后，使用「系统设置 → 隐私与安全性 → 仍要打开」。参见 [Apple 官方说明](https://support.apple.com/zh-cn/102445)。

ZIP 保留了 Unix 执行权限。如果其他传输或解压工具丢失权限，在终端输入 `chmod +x `，将 `Cat Quest.app/Contents/MacOS/Cat Quest` 拖到命令后面，再执行。

## 打开桌宠

达到 **2 级**解锁 Focus 后，打开主界面顶栏右侧的 **Pet Widget**。首次开启会在桌面右下方显示中号猫咪，Cat Quest 可以最小化。

待机和休息时，猫咪独自站在小浮岛上。开始专注后，浮岛展开，橡果跳上来陪练。猫咪每次命中，橡果会弹起，接触点会短暂闪出金色星光。专注结束时，浮岛会缩回。开启游戏中的「减少动态效果」后，画面会直接切换到对应的静态姿势。

- **拖动猫咪或浮岛**调整位置。松手后若右侧空间不足，猫咪会原地转向左边。切换尺寸时尽量保持猫脚位置，显示器断开后会将猫咪移回可用桌面。
- **右键或 Control 单击**打开菜单。Start focus 沿用主窗口的模式和时长。End focus… 需要再次确认，Keep focusing 可返回。休息期间可选 Finish rest，保存失败时可选 Retry save。
- **Timer** 可选 **Hover**（默认，悬停时显示）或 **Always**（始终显示）。计时框随浮岛的展开和收起居中移动，上方空间不足时移到岛下方。番茄钟和倒计时显示剩余时间，正计时显示已用时间。
- **S、M、L** 分别切换小、中、大。选择 Hide pet 或关闭顶栏开关可隐藏桌宠，专注继续。
- 猫咪保持在普通窗口上方，切换到全屏空间时暂时隐藏，回到桌面后恢复。退出 Cat Quest 时桌宠也会退出。重启恢复开关、屏幕、相对位置、大小和计时显示方式，专注会话仍遵循游戏的退出规则。

桌宠使用当前应用内的 AppKit 面板。动画和交互无需额外安装组件。切换空间时会在本机根据显示器与窗口边界判断全屏，不截屏或记录窗口内容。

## 功能范围

- 保留手动任务、Focus / Rest、奖励、角色成长、装备、Boss 和本地存档。End Early 和取消规则不变。
- Windows 桌面通知和 Windows 自动更新不可用。
- 与 Web 版一样，ChatGPT、Google 登录和排行榜联网入口不可用。
- Mac 使用本机 SQLite 存档，与浏览器存档独立。当前 Mac 版不提供系统文件选择器，因此设置中的备份导入和导出不可用。
- 完全退出应用后，可通过访达「前往文件夹」打开 `~/Library/Application Support/DefaultCompany/Cat Quest/`，备份包含 `catquest-data.sqlite3` 的存档目录。桌宠偏好单独保存在本机 PlayerPrefs 的 `MacPetWidget` 键中。

## Mac 实机检查

首次运行或更换设备后，建议按以下项目检查。

1. 启动、输入名字、进入主界面；1280×720 与 1920×1080 下的布局、字体和点击。
2. 创建并完成任务，退出重开后任务和奖励保留，没有重复奖励。
3. Focus 开始、End Early、取消、Rest；切换应用、最小化和恢复后的计时。
4. 音乐、音效、装备和 Boss。首次解锁 Focus 后，确认桌宠开关出现，测试左右键、透明区域点击、全屏隐藏与重启恢复。

出现问题时保留 `~/Library/Logs/DefaultCompany/Cat Quest/Player.log`，记录 macOS 版本、芯片和复现步骤。请勿把真实任务内容放入公开日志。

## 重新构建

工程内含 `Assets/Plugins/CatQuestMacPet.bundle`，只在 Apple Silicon 的 Mac Editor 和 macOS 玩家构建中启用。常规构建直接使用它。若修改原生代码或动画，在 Mac 上退出已加载插件的 Editor，用 Xcode Command Line Tools 和 Python 3.9+ 从项目根目录运行 `python3 Tools/MacPet/build.py`。脚本读取 FocusIdle、FocusTrainingLoop 里的猫咪与橡果动画，按橡果受击帧同步星光。`BakeArt.m` 在构建时裁切角色和浮岛素材，插件同时打包 Fredoka 字体和 SimpleCasual 控件。重开 Unity 让它导入更新。

1. Unity Hub 为 **6000.3.10f1** 安装 **Mac Build Support (Mono)**，然后重启当前项目的 Editor。
2. 保存场景，退出 Play Mode。使用 `Tools → Cat Quest → Build Mac Version (Apple Silicon)`。
3. 工具使用已有启用场景，生成 `Builds/CatQuest-Mac-时间戳/Cat Quest.app`；完成后恢复原构建平台、后端与架构。结果在 `Library/MacBuildVerification/build-result.txt`。
4. 使用 Python 3.9+ 运行 `python3 Tools/Package-MacBuild.py Builds/CatQuest-Mac-时间戳`，生成同名 ZIP。工具核对 ARM64 主程序、Mono 程序集、桌宠插件与资源、ZIP CRC 和执行权限，并输出 SHA-256。

这份 ZIP 可以作为 itch.io 的 **macOS 下载文件**，不是「在浏览器中运行」文件。公开发布前先完成 Mac 实测；面向广泛分发的 Developer ID 签名和公证仍需另外处理。

参考：[Unity macOS 构建说明](https://docs.unity3d.com/6000.3/Documentation/Manual/macos-building.html)、[Unity macOS 分发](https://docs.unity3d.com/6000.3/Documentation/Manual/macos-delivery.html)。
