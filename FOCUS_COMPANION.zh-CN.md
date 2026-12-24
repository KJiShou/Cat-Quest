# 专注页面与桌面伙伴

[English](FOCUS_COMPANION.md) | [简体中文](FOCUS_COMPANION.zh-CN.md)

在 `Assets/Scenes/CharacterHome.unity` 选择 Focus。支持默认 Pomodoro、Stopwatch 和 Countdown。正计时直到 End Focus，可超过三小时。倒计时接受 1–180 整分钟，默认 25，结束自动结算。只有番茄钟进入休息，其专注和休息滑条各 1–60 分钟，默认 25/5。可从任务标签目录选择一个标签，标签不影响奖励或完成任务。

所有模式均提供带确认的 End Focus，按既有规则保存已专注时间与奖励；番茄钟仅在保存成功后进入休息。真正的取消或技术中断仍不发奖。

手机竖屏 Focus 会话保存成功后自动回首页。提前结束会跳过休息，按现有规则结算已获得的奖励。番茄钟自然结束时回到首页，已设定的休息时间继续计时。保存失败时停留在 Focus，显示 Retry Save。

训练场景填满圆角裁切背景，隐藏独立页标题和 Return to Dashboard，使用共用侧栏。各模式按需显示白色专注与休息卡，天空显示计时，湖景内有 Start Focus。标签框按名字不区分大小写搜索，选择替换旧标签并关闭，No tags 清空，点击外部或 Escape 关闭。奖励格复用 Task Details 的蓝色鱼币、EXP 格并补同风格券格，显示预览和已结算值。额度卡显示当日使用量及限制。

## Windows 与 Apple Silicon Mac 浮岛桌宠

达到 2 级解锁专注后，使用顶栏 **Pet Widget** 开关显示或隐藏伙伴。在 Windows 的 **Settings → Pet Widget Mode** 选择 **Desktop Pet**（浮岛猫）或 **Training Window**（原训练窗口）。两种模式沿用同一场专注和计时。首次进入时，本机有 `PetWidgetEnabled` 记录就沿用训练窗口，包括曾关闭的情况。没有记录时默认浮岛猫。手动切换后记住最近的选择。

拖动猫咪或浮岛可以移动。靠近屏幕边缘时猫会转向，拔掉显示器后会回到可见桌面。猫咪在普通窗口上方显示，全屏时暂时隐藏。右键单击（Mac 也可按住 Control 单击）可开始专注、确认提前结束、结束休息或重试保存。菜单提供 **S**、**M**、**L** 三档大小。选择 **Hide pet** 后专注继续。

右键菜单的 **Timer** 一行可选 **Hover**（默认，悬停在猫或浮岛上时显示）或 **Always**（常显）。靠近屏幕顶部时，计时框移到岛下方。开关、显示器、位置、大小和计时显示方式各设备单独记忆。

猫咪的视线会跟随鼠标，摸头和摸身体会得到不同回应。它会舔爪、伸懒腰，平时约 5 分钟、休息时约 45 秒没有互动就会收刀，戴着面罩趴在前爪上睡觉。轻点猫咪可以叫醒它。专注期间会练剑和击打橡果，成功保存完成记录后可以触发庆祝。开启「减少动态效果」后，主要通过静态姿势和表情反馈。

打开 **Pet profile** 查看五级亲密度。门槛依次为 0、20、60、150、300 点，逐步解锁蹭手、伸爪、翻身和行礼。每天前五次有效轻点各计 1 点，密集点击合并。首次完成一项有效任务加 3 点，当日结算的有效专注每累计 10 分钟加 2 点。隐藏桌宠也能通过任务和专注成长。

未初始化的旧存档按每项未撤销的完成记录 3 点、历史有效专注每满 10 分钟 2 点折算一次，合计最高 20 点。已有亲密度保留原样。亲密度随玩家备份恢复，也随启用的[云存档](Firebase/CLOUD_SYNC.zh-CN.md)同步。

### Windows 托盘与绘制

浮岛开启时，点击主窗口 **×** 会收进系统托盘。计时、桌宠和同步继续运行。单击托盘图标或再次启动 Cat Quest 可恢复主窗口。右键菜单可打开主窗口、显示或隐藏桌宠、按原保存和确认流程退出。即使通知已关闭，收起主窗后再隐藏猫也会保留托盘入口。使用训练窗口或关闭桌宠时，主窗口沿用原退出流程。

[DesktopPetWidget](Assets/Scripts/Desktop/Companion/DesktopPetWidget.cs) 将 Windows 原生分层窗口和 Mac AppKit 面板接到同一个 `CompanionHost` 与 `FocusController`。Windows 在独立线程绘制，两端共用[关节姿势计算](Tools/MacPet/PetPose.inc)、动作数据和素材。Mac 打包见 [Mac 本地测试版](docs/mac-release.zh-CN.md)。

工程已包含 Windows x64 插件。需要重建时，关闭已加载插件的 Editor，准备 Python 3、CMake 和 Visual Studio C++ 工具，执行 `python -B Tools/WindowsPet/build.py`。设置环境变量 `CQ_PET_HIT_TEST=1` 可在独立的 Windows 测试桌面验证透明区域点击穿透。使用 Unity 的 `AppUpdateReleaseBuild.BuildWindowsVerificationBatch` 生成隔离开发包，将 `CATQUEST_BUILD_DIR` 指向尚未创建的绝对路径，指定与当前 Editor 对应的 `CATQUEST_UNITY_VERSION`。再按实际输出路径执行 `Tools/Verify-DesktopPetWindows.ps1 -Executable Builds/WindowsPet/PetQA/CatQuest.exe`。测试插件缺失时的回退行为，可另做一份不带 `CatQuestWindowsPet.dll` 的开发包副本，将 `-Executable` 指向该副本并传入 `-ExpectMissingPlugin`。

## Windows 训练窗口

选择 **Training Window** 后，按需开启 **Preload at startup** 可在下次启动时预加载隐藏的伙伴进程。顶栏 Pet Widget 开关显示或隐藏 420×300 默认置顶窗口，浅色标题栏居中显示主程序发布的玩家名，包含 Pin、Minimize、Close。Close 来自 SimpleCasual Lobby_Popup_User_Info，置顶和最小化用 Lucide 图标，许可在 `Assets/Generated/Icons/WindowControls`。伙伴不读玩家存档。

Pin 切换置顶，缩放不改变该状态。伙伴打开时即显示任务栏入口，最小化及恢复后继续保留；最小化不结束专注。UI 遮罩和原生窗口区域均为 16 像素圆角，随缩放刷新。标题栏下是完整训练画面，天空计时、水面会话操作，不显示任务、奖励、预设细节或悬停提示。

所有尺寸下，指针在外时隐藏会话按钮；已获得焦点的伙伴正在使用键盘导航时除外，进入约 0.32 秒淡入、离开约 0.24 秒淡出。Start、End Focus、Finish Rest、Retry Save 共用行为，不改变动画构图。标题栏拖动，四边四角用标准 Windows 光标缩放，最小 240×180。缩放使用捕获的原生鼠标消息（包含松开时的位置），快速拖动不再依赖 Unity 帧输入；达到最小尺寸时对边保持固定。缩放输入帧内屏蔽 UI 射线，避免移动中的会话按钮把拖动误判为点击。Escape 恢复本次拖动前的尺寸和位置；失去捕获、窗口失焦、隐藏或退出时结束缩放。关闭立即隐藏原生窗并保留进程供下次打开，主应用继续计时。主应用关闭或更新时退出伙伴，失去主机联系 15 秒也会退出孤立进程。

## 键盘与重复输入

Tab 从 Pin 开始键盘导航。Tab / Shift+Tab 在 Pin、Minimize、Close、当前可用的会话操作之间循环，跳过未显示或已禁用的控件。方向键沿用 Unity 导航，Enter 激活选中控件。键盘导航时，即使指针在外，会话操作仍保持可见。Escape 清除选择并恢复指针控制的淡入淡出。End Focus 确认框打开时独立管理 Tab、Enter 和 Escape。

伙伴窗口获得焦点时，整个窗口内的鼠标位置都会驱动训练场景的分层视差。窗口失焦、隐藏、最小化或原生缩放时，画面回中。Reduce Motion 会关闭视差。计时和 Acorn 动画继续。

指针离开原生窗口时会明确清除悬停／按压反馈，同时保留键盘选择。应用失焦或最小化会清除键盘选择并复位反馈。如果伙伴已是 Windows 前台窗口，却没有原生键盘焦点，会补回缺失的焦点；不会主动抢占其他应用。这避免 Enter 被作为系统键／全屏切换命令处理。连续提交会话操作仍由现有 pending 请求和主程序防重机制处理，反馈不额外提交命令，也不结算奖励。

## 编辑与构建

伙伴的七个按钮（Start、End/Cancel、Finish Rest、Retry Save、Pin、Minimize、Close）复用项目的 `JuicyButton` / `JuicyButtonMesh`，提供悬停、按压回弹及键盘选中/提交反馈，保持点击区域与原有布局不动。伙伴打开时即显示任务栏入口，最小化及恢复后继续保留。修改伙伴 prefab 后，需重新构建 `Builds/Windows/CatQuest.exe`，Editor 启动的预览才会更新。

时长控件来自 SimpleCasual Light/Material_Level_Up 的 Quantity 行，保留蓝色填充、三角标记、青色加减。点击拖动选整分钟，加减每次一分钟，边界禁用。模式选择来自 `Btn_MenuButton_Rectangle01-Group.prefab` 的 `Btn_MenuButton_Rectangle01_Light`，保留互斥 Toggle、反馈、字体及蓝色选中线，使用循环箭头、秒表和沙漏。正计时隐藏时长卡，倒计时隐藏休息，开始后锁定设置。

Window 根对象保留现有 `CompanionRoundedMask` / `Mask` 所需的 `CanvasRenderer`。未指定子 visual 时，反馈通过网格动画实现，不移动按钮 RectTransform，也不接管点击操作。原生任务栏样式在窗口配置时设置，不再于最小化／恢复时来回切换。

- 直接编辑序列化控件，不运行旧整页或伙伴生成器。
- Windows x64 启用场景顺序为 CatQuestBootstrap、IntroStory、CharacterHome，伙伴以独立参数启动同一 exe，分发完整构建目录。
- Editor 训练窗口预览查找 `Builds/Windows/CatQuest.exe`，Editor 保持计时权威。

[FocusController](Assets/Scripts/Shared/Tasks/FocusController.cs) 控制计时与结算，[CompanionHost](Assets/Scripts/Desktop/Companion/CompanionHost.cs) 管理伙伴连接。[专注验证](Assets/Editor/Shared/FocusImplementationVerification.cs)覆盖结算边界与重试。

## 验证入口

**Tools > Cat Quest > Verify Rewards and Focus** 检查奖励及 Dashboard。FocusImplementationVerification 增加时长边界、自定义滑条、保存失败重试、提前结束、取消、重复、任务快照、非法预设和兼容检查。独立冒烟仅在明确 `--focus-smoke`、`--smoke-dir` 参数下使用隔离存档。

Windows 集成证据在 `Library/FocusCompanionVerification`，通过真实独立进程检查置顶、悬停、拖动缩放、最小化计时及同步。旧文件不是当前通过证明。

`Temp/verify-focus-layout.request` 使用隔离存档检查背景、隐藏标题、滑条、可搜索标签、设置锁定、休息奖励及 1920×1080/1280×720。时间戳输出在 `Library/FocusLayoutVerification`，恢复环境、起始场景和 Game View。

## 子进程关闭清理

伙伴使用 `-force-d3d11`。已有 Unity 6000.3.10f1 诊断记录显示 D3D12Core.dll 在工具窗关闭时出现 0xc0000005，而 D3D11 正常退出。参数仅作用于子进程，不修改主应用图形设置。

`SpriteSkinShutdown` 在 Application.quitting 调用 2D Animation 13.0.4 的幂等 `ClearFallbackBuffer`。该包即使没有 SpriteSkin 实例也可能分配静态 ComputeBuffer，而序列帧伙伴没有对应变形系统清理者。`Assets/Scripts/Shared/UI/link.xml` 保留此内部方法供裁剪构建使用。升级到自行清理的包后应重查并移除补丁。

## 三模式与 Windows 检查

主页面、Dashboard 和伙伴一小时内显示 MM:SS，之后 H:MM:SS。正计时向下取秒，倒计时向上取秒。伙伴快照增加模式及 elapsedSeconds，同时保留 remainingSeconds，主程序与伙伴须一起重建。断连仍冻结。

领域验证覆盖四小时正计时、三小时单次奖励、跨模式日额度、重试重复、中断、旧用量和零休息重载。

```powershell
pwsh -NoProfile -File Tools/Verify-FocusModesWindows.ps1 -Executable Builds/FocusModes/CatQuest.exe
```

使用已有开发构建和隔离数据，检查主伙伴状态、保存重试、重复陈旧错误 owner、额度、心跳冻结、原生尺寸最小化及关闭。恢复 PlayerPrefs，只关闭自身进程。Windows 拒绝移动鼠标时，真实指针检查明确未验证，不算通过。输出 `Library/FocusModesVerification/native-*`。

## End Focus 确认

主页面和伙伴共用 `Assets/Prefabs/Focus/FocusCancelConfirmation.prefab`，来自 Boss Skip / SimpleCasual 双按钮弹窗。默认 Keep focus，Escape 或背景关闭不改会话。弹窗期间继续计时，确认校验捕获的会话身份。会话结束、变化、切页或断连清除过期提示。主机允许各模式经身份与会话校验的 `end` 命令，拒绝错误 owner、陈旧会话和重复请求。提前结束结算有效时间与奖励；真正取消仍为原子无奖励结算，失败用 Retry Save。

`Temp/verify-pomodoro-cancel.request` 检查隔离 UI、陈旧会话和主机防护及两种标准尺寸。`Tools/Verify-PomodoroCancelWindows.ps1 -Executable <development build>` 检查真实主伙伴确认、普通最小尺寸、错误命令、自然结束和干净关闭。仅 `--companion-smoke` 接受冒烟 UI 请求。

只查标签时，在编译后将 `tags` 写入 `Temp/verify-focus-layout.request`，检查搜索、单标签替换、键盘选择清空、重开、锁定及快照并恢复环境，不能替代完整模式反馈检查。

完整布局验证先确认升级弹窗阻挡背景，再通过最上层 EventSystem 射线点击 Continue，不关闭射线来绕过。记录模式、标签、滑条、悬停按下释放、快速输入及复位到 `interactions.txt`、`motion.csv`、`pointer-motion-*.png`。事件经 EventSystem 分发，不覆盖实际 OS 鼠标或焦点切换。

## Focus insights

从 Focus 页的 Insights 打开统计，使用图标导航、大号时长与次数摘要。Today 位于标题栏周期标签的左侧；日期和前后箭头位于摘要下方、Trend 图表正上方，仅占图表宽度，右栏 By tag 标题和列表上移。Day 按小时，Week 为周一到周日，Month 按日期，Year 按月。前后和 Today 切换周期，未来禁用。默认按标签堆叠并配颜色图例，目录重复颜色使用稳定显示颜色区分，不改保存颜色。悬停点击片段查看标签时长，图例可单选标签，图层图标（All focus）恢复，日历图标回到当前周期。图标提供置顶悬停／键盘提示。关闭图标、Escape 或切页关闭。标签时长条与最长标签比较，不代表唯一专注时长百分比。

只统计已提交 Completed/EndedEarly。优先实际 elapsedSeconds，含超过奖励额度的时间，旧数据回退 eligibleSeconds/分钟。以 completedUtc 为结束向前推活动时长，再按本地小时、日、月拆分。统计不是奖励，不写入或重定价。运行中、取消、无效中断和休息不计。跨期会话每期计一次，先合计精确秒再显示完整分钟，少于一分钟显示 <1 min。

新会话最多一个不同标签。旧无标签归 No tag，按稳定 ID 分组，目录存在时用当前名字颜色，删除标签保留快照。旧多标签保留并在各标签计入，标签合计可能重叠，All focus 每收据只算一次。About this data 与解释区已移除，图和列表使用空间。当前周期 Today 蓝色，其他周期浅蓝。

静态资产为 `Assets/Prefabs/Focus/FocusStatistics.prefab`，嵌套在原 Focus 页。`FocusStatistics` 纯查询，`FocusStatisticsUI` 显示输入，`FocusStatisticsGraph` 批量网格柱图。按钮来自 SimpleCasual Btn_MenuButton_Rectangle01_Light 并保留字体、JuicyButton。无需图表包、迁移或重置。

编译后创建空 `Temp/verify-focus-statistics.request`，隔离领域和 Play 结果在 `Library/FocusStatisticsVerification`。恢复环境、起始场景、暂停及 Game View，不修改修复资产。指针检查是 EventSystem，不是真实 OS 鼠标。

## 伙伴输入回归

对最新 Windows 构建执行 `pwsh -NoProfile -File Tools/Verify-CompanionInputWindows.ps1 -Executable Builds/Windows/CatQuest.exe`。需可交互的 Windows 桌面：运行器发送真实键盘／鼠标输入，并实际点击任务栏按钮，不用 ShowWindow 代替恢复。它使用已解锁功能的虚构隔离存档，检查普通／最小尺寸、键盘焦点与导航、快速输入、pending 请求防重、保存失败／重试及确认框行为，并恢复 PlayerPrefs、指针和前台窗口。结果与截图在 `Library/CompanionInputVerification/native-*`；找不到任务栏目标或原生输入被拒绝均判为失败。此检查不替代完整奖励验证。


Focus 应用内通知与 Task 共用 NotificationReveal：0.24 秒从中间向左右展开，高度不变，文字保持正常尺寸并淡入。相同内容的计时刷新不会重播。保留短暂通知时长和保存错误的持续显示；减少动态效果开启时立即显示。Windows 桌面通知保留系统控制的动画。
