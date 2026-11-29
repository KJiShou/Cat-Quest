# Master Loke 教学与功能解锁

[English](TUTORIAL_SYSTEM.md) | [简体中文](TUTORIAL_SYSTEM.zh-CN.md)

## 产品行为

Tasks 从 Lv.1 可用，Focus 在 Lv.2，Boss 和 Leaderboard 在 Lv.5，所有新旧存档一致，不依赖教学完成。Dashboard、Tasks、Settings、Chat 和原装备解锁规则不变，后续 Boss 仍需前关胜利和 Lv.10/Lv.20，Master 仍需 Boss 3 胜利。

侧栏保留项目并显示 SimpleCasual 锁与悬停键盘解释，Dashboard 对应卡在可用前显示锁内容。导航、Focus 创建、Boss 入场和排行榜读取共用门槛。已有活动会话及战斗仍可结算、取消或恢复，不可验证中断后保留原语义。

新玩家跟随 Master Loke 创建真实任务，保存才推进，教学不会标记工作完成或发奖，首次真实奖励解释实际收据。升级后开放 Focus、Boss 和排行榜介绍，解锁提示等候奖励升级表现，不未经选择导航。每日奖励和装备解释观察真实条件。

教学使用 Back、Continue 和 Skip。Back 返回当前指南的上一段说明，第一步隐藏；只改变讲解进度，保留任务草稿、已保存任务、奖励、装备和进行中的会话。等待真实点击目标或任务保存时隐藏 Continue。Skip 停止自动教学但不绕过锁。Settings > Tutorial 可看主题和开始恢复 Tasks，锁主题只解释不打开功能。旧存档不自动重放已解锁介绍。

## 所有权与静态 UI

- `TaskService.Tutorial.cs` 定义功能门槛和带版本的教学进度模型。应用通过 `SqlitePlayerService` 保存进度，旧存档可以没有 `PlayerData.tutorial` 字段。
- TutorialController 观察已提交状态并协调，不发奖或确认游戏操作。
- StoryDialogueView 提供共用未缩放打字效果，保留 Story 移动、镜头、输入和结尾。
- `Assets/Prefabs/Tutorial/MasterTutorial.prefab` 是可编辑教学、导师、对话、帮助和高亮，Canvas 有序列化实例，不运行整页生成。
- FeatureLockUI 持有锁、提示、卡片表现及锁定控件键盘限制。
- CharacterHomePreview 为导师提供可选固定构图与动画参数，旧调用者仍默认。

TutorialSpotlight 在目标周围绘制暗罩并阻止其他指针，键盘只在允许目标及可见的 Back/Continue/Skip 内，关闭禁用失焦恢复原选择导航。说明步骤包含完成勾选框时仅高亮，不允许实际操作。创建任务和 Focus 设置启动仅放行对应控制。

打字时透明全屏输入盾接管点击，任意点击只补全当前句，不穿透下面控件。下一句开始时保留任务输入键盘焦点，避免草稿取消。SimpleCasual Tutorial_Focus_Icon_Up 标出可操作目标。任务页签、加号、History、Boss Stage/Challenge 和 Focus Start 都需玩家真实点击，纯说明用 Continue，不强制任务完成。

Tasks 教学接管输入时，切换焦点或回看页签不会保存快速新增草稿，Enter 仍可明确保存，因此 Back 会保留未写完的文字。关闭教学后释放接管，恢复普通的失焦、切页签及离页保存行为。

排行榜教学在 Account 上分三步介绍显示名、Google 登录与五个排名类别（含 Cat Home 商店装备宝箱的累计开启数量）、统计上传与移除，以及公开数据范围。讲解控件只读，教学结束只关闭自己打开的 Account，`leaderboardStep` 通过现有原子保存路径写入。

## 分功能步骤

**Tasks 共 29 步**。玩家先通过加号创建并保存真实任务，查看完成勾选框，再了解快速新增选项和右键菜单，最后查看 Today、Daily、Todo、Tags、搜索筛选、日历和 History。符合条件的历史记录可以撤销完成。成功保存后，收据等待 Continue；任务勾选框仅供说明。快捷新增选项和日历分别使用新编号 28 和 27，旧进度编号和真实任务收据的含义保持一致。

这是可用性设计调整，尚未开展新用户实验；首次保存耗时、跳过率及理解度还没有实测结论。

**Boss 共七步**，介绍当前敌人、券来源与鱼币兑换、猫的生命和属性、选关、后续门槛、熟练度、Master Stage 和 Challenge 确认。选关和 Challenge 由玩家点击，原有确认流程负责入场与扣券，恢复时继续同一个 `bossStep`。

Boss 熟练度与 Cat Home 背包说明明确每个普通 Boss 的固定奖励：5 胜武器、10 胜护甲、15 胜头饰，对应离线导师语音同步。说明不提供任选奖励，也不改变领取条件。

**Focus 共九步**，介绍番茄钟、计时模式、专注和休息时长、标签、结束与取消、单局每满 25 分钟的券规则、专注统计、Windows 宠物窗口和启动。统计和宠物窗口使用编号 7、8，排在原有 Start（编号 6）之前。短时专注也能累计每日目标，券按单局的完整 25 分钟计算。玩家实际点击 Start Focus 后才启动会话，可从 Settings > Tutorial 重看。

**Rewards 和 Equipment**。Rewards 介绍 Dashboard 每日任务与专注奖励的领取方式，再介绍顶部收件箱。继续进入 Cat Home 后有七段语音，说明背包与熟练度奖励、装备槽、筛选、装备与卸下、批量强化、Auto Select、套装和商店。玩家点击 Continue 才前往 Cat Home，讲解期间装备操作保持锁定。从 Rewards 重开时会从头讲解装备，既有已读收据仍有效。

## 视觉参考

高亮保留 SimpleCasual 三层圆角，项目副本采用九宫边框和 Sliced Image 防拉伸，遮罩和输入限制不变。对白从 IntroStory DialoguePanel 复制并保留字体图形，参考 Light/Lobby_Tutorial_Message、Light/Popup_Tutorial、Tutorial_Focus_RoundSquare 和 PictoIcon_Lock_1。按钮沿用设置风格与 JuicyButton，Master Loke 使用 Sensei Sprites，打字时 sensei-talk，结束后 sensei-idle。

## 兼容与备份

不重置余额、历史、装备或成长。首次对有效旧存档写教学前，一次保存 `catquest-data.json.before-tutorial.bak`，同时保留原滚动 `.bak`。失败保持已提交玩法与教学，JsonUtility 复制显式保留旧 null 字段。

测试用 Library 隔离存档，禁止重置玩家存档演示。

## 验证

- `Temp/verify-tutorial.request`：有界规则和 Play，时间戳 `Library/TutorialVerification/`，恢复存档环境、起始场景、暂停和 Game View。
- 请求文件写入 `settings` 可单独检查 Settings 教程的十步，在 1920×1080 与 1280×720 下验证布局、输入遮挡和设置保留。
- `Temp/tutorial-rules.result`：等级、失败写入、任务收据、重复、旧会话恢复、Boss 前置、迁移备份重载及 TaskSystemVerification。
- 既有聚合 `Temp/verify-battle-rules.request` 包含 FocusImplementationVerification 和 RewardSystemVerification，Focus 数据从 Lv.2 并明确断言原等级奖励。

截图不能单独证明动效或交互，审查本次图像、录像、日志和结果。旧 PASS 不是当前证据。

Settings 教程在真实面板上高亮十个区域，介绍通知与宠物预载、音效与静音、音乐与失焦暂停、Dashboard 排行（可选 Chests Opened）、默认任务页、Dashboard 显示与 Reduce motion、标签、Account、ChatGPT 草稿确认，以及 JSON 备份导入导出。结束或 Skip 后回到可操作的 Settings，失焦后恢复原步骤。

Tasks 在创建和完成勾选说明之后、分页介绍之前，新增 18 段右键菜单语音讲解：编辑、三档难度、保存、标签、日期快捷键／日历／清除日期、完成、删除及取消／关闭。复用 TaskContextMenu 预制体的教学专用实例，不绑定写入或操作回调，遮罩阻止菜单操作。Back／Continue／Skip 及失焦会释放演示，沿用旧步骤 ID，新步骤使用 9–26，不重置已完成的教程。任务不存在时使用不保存的示例。
