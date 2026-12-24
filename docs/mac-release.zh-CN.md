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

猫咪始终待在同一座小岛上。专注时，猫会原地练剑、击打悬浮橡果、打坐，偶尔会跳起来斩击。相邻两组练习的起手时间相隔 12 至 22 秒，组间能看到猫持刀调整呼吸。每次挥刀约半秒，猫会后仰蓄力、腾空出刀，落地时屈膝再收刀。短时间专注可能只看到一两组动作。开启「减少动态效果」后，桌宠使用静态姿势和表情反馈。

### 陪猫互动

- 将鼠标移到猫身上，看看它的视线和耳朵怎样跟着动。单击头部或身体会得到不同回应。短时间连续点三次，猫可能会甩尾表示不满，亲密度不会下降。
- 训练中轻点猫，猫会用耳朵或尾巴回应，出刀和计时不受影响。专注结束后，猫会在游戏确认结算后庆祝一次。
- 猫自己会舔爪、擦刀、伸懒腰或整理头带。休息时约 45 秒、平时约 5 分钟没有与桌宠互动，猫会趴下睡觉。点一下就能叫醒它。
- 右键打开 **Pet profile** 查看关系等级。亮色圆点表示已解锁，**Next** 标出下一项。五级依次为初见、熟悉、亲近、信赖、挚友。逐步解锁蹭手、伸爪迎接、翻身和行礼。平时桌面不显示分数。

每天前五次有效轻点各计 1 点，密集点击合并。首次完成一项有效任务计 3 点，撤销再完成不会重复计分。当日结算的有效专注时长每累计 10 分钟计 2 点。离线不扣分，桌宠隐藏时完成任务和专注也会积累。

未初始化的旧存档按每项未撤销的完成记录 3 点、历史有效专注每满 10 分钟 2 点折算一次，合计最高 20 点（熟悉）。已初始化的亲密度保持原样。亲密度随玩家存档备份和恢复。在兼容的服务端启用[云存档](../Firebase/CLOUD_SYNC.zh-CN.md)后，Mac 和 Windows 共享亲密度及已解锁的动作。首次试用前建议退出游戏并备份原存档。

### 桌宠控制

- **拖动猫咪或浮岛**调整位置。松手后若右侧空间不足，猫咪会原地转向左边。切换尺寸时尽量保持猫脚位置，显示器断开后会将猫咪移回可用桌面。
- **右键或 Control 单击**打开菜单。Start focus 沿用主窗口的模式和时长。End focus… 需要再次确认，Keep focusing 可返回。休息期间可选 Finish rest，保存失败时可选 Retry save。
- **Timer** 可选 **Hover**（默认，悬停时显示）或 **Always**（始终显示）。计时框相对于小岛固定，上方空间不足时移到岛下方。番茄钟和倒计时显示剩余时间，正计时显示已用时间。
- **S、M、L** 分别切换小、中、大。选择 Hide pet 或关闭顶栏开关可隐藏桌宠，专注继续。
- 猫咪保持在普通窗口上方，切换到全屏空间时暂时隐藏，回到桌面后恢复。退出 Cat Quest 时桌宠也会退出。重启恢复开关、屏幕、相对位置、大小和计时显示方式，专注会话仍遵循游戏的退出规则。

桌宠使用当前应用内的 AppKit 面板。动画和交互无需额外安装组件。切换空间时会在本机根据显示器与窗口边界判断全屏，不截屏或记录窗口内容。

## 功能范围

- 保留手动任务、Focus / Rest、奖励、角色成长、装备、Boss 和本地存档。End Early 和取消规则不变。
- 信箱支持阅读邮件、领取奖励和查看更新通知。首次启用信箱时记录当前版本，此后升级到更高版本可领取一次对应的版本礼包。
- [正式发布包](desktop-release.zh-CN.md)启动后检查更新，也可通过 Settings → Updates 手动检查。点击 Download 后可以关掉面板，下载完成后点击 Restart & update 安装。按需通过 macOS 授权。没有更新器的旧版需先手动安装一次正式包。
- 本地 Unity 测试包没有 Sparkle 组件，无法直接安装更新。Windows 桌面通知仍不可用。
- 与 Web 版一样，ChatGPT、Google 登录和排行榜联网入口不可用。
- Mac 使用本机 SQLite 存档，与浏览器存档独立。当前 Mac 版不提供系统文件选择器，因此设置中的备份导入和导出不可用。
- 完全退出应用后，可通过访达「前往文件夹」打开 `~/Library/Application Support/DefaultCompany/Cat Quest/`，备份包含 `catquest-data.sqlite3` 的存档目录。桌宠偏好单独保存在本机 PlayerPrefs 的 `MacPetWidget` 键中。

## Mac 实机检查

首次运行或更换设备后，建议按以下项目检查。

1. 启动、输入名字、进入主界面；1280×720 与 1920×1080 下的布局、字体和点击。
2. 创建并完成任务，退出重开后任务和奖励保留，没有重复奖励。
3. Focus 开始、End Early、取消、Rest；切换应用、最小化和恢复后的计时。
4. 音乐、音效、装备和 Boss。首次解锁 Focus 后，确认桌宠开关出现，测试左右键、透明区域点击、全屏隐藏与重启恢复。
5. 对比大中小尺寸及左右朝向。测试挥刀时摸头、拖动后放手、打坐时结束，以及备份还原后查看 Pet profile。

出现问题时保留 `~/Library/Logs/DefaultCompany/Cat Quest/Player.log`，记录 macOS 版本、芯片和复现步骤。请勿把真实任务内容放入公开日志。

## 重新构建

Mac 和 Windows 共用 `Tools/MacPet/PetMotion.h`、`Tools/MacPet/PetPose.inc` 和 `build.py` 中的素材提取逻辑。改动共用动作或素材后，在各自平台重建两个原生插件。

工程内含 `Assets/Plugins/CatQuestMacPet.bundle`，只在 Apple Silicon 的 Mac Editor 和 macOS 玩家构建中启用。常规构建直接使用它。若修改原生代码或动画，在 Mac 上退出已加载插件的 Editor，用 Xcode Command Line Tools 和 Python 3.9+ 从项目根目录运行 `python3 Tools/MacPet/build.py`。请先确保 Git LFS 已取回 Ninja Cats Spine.zip、橡果帧和界面图片。脚本读取分层猫咪原图、挥刀特效、FocusIdle 的周期和 FocusTrainingLoop 的出刀与受击时机。`BakeArt.m` 在构建时裁切角色和浮岛素材，插件同时打包 Fredoka 字体和 SimpleCasual 控件。重开 Unity 让它导入更新。

`Tools/MacPet/PetMotion.h` 保存了从 Ninja 原始帧整理的关节位置。调整动作幅度时，在 `IdleCycle`、`Guard`、`DownCut` 中分别检查呼吸、重心移动和挥刀。按 60 帧时间轴检查第 12 帧蓄力、第 27 帧击中、第 42 帧回到站姿，再看慢放中刀尖是否避开橡果。运行 `VerifyPet.m` 可检查首次显示、待机接缝、连续两刀、跳斩、落地时再次点击或拖动、翻身中断和减少动态效果。测试会按每秒 30、60、120 次分别采样，比较相同时间点的刀尖与头带位置。

1. Unity Hub 为 **6000.3.10f1** 安装 **Mac Build Support (Mono)**，然后重启当前项目的 Editor。
2. 保存场景，退出 Play Mode。使用 `Tools → Cat Quest → Build Mac Version (Apple Silicon)`。
3. 工具使用已有启用场景，生成 `Builds/CatQuest-Mac-时间戳/Cat Quest.app`；完成后恢复原构建平台、后端与架构。结果在 `Library/MacBuildVerification/build-result.txt`。
4. 使用 Python 3.9+ 运行 `python3 Tools/Package-MacBuild.py Builds/CatQuest-Mac-时间戳`，生成同名 ZIP。工具核对 ARM64 主程序、Mono 程序集、桌宠插件与资源、ZIP CRC 和执行权限，并输出 SHA-256。

这份 ZIP 可以作为 itch.io 的 **macOS 下载文件**，不是「在浏览器中运行」文件。公开发布前先完成 Mac 实测；面向广泛分发的 Developer ID 签名和公证仍需另外处理。

参考：[Unity macOS 构建说明](https://docs.unity3d.com/6000.3/Documentation/Manual/macos-building.html)、[Unity macOS 分发](https://docs.unity3d.com/6000.3/Documentation/Manual/macos-delivery.html)。
