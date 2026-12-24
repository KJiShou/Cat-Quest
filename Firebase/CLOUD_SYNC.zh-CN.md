# Cat Quest 私人云同步

[English](CLOUD_SYNC.md) | [简体中文](CLOUD_SYNC.zh-CN.md) · [Google 账号与排行榜配置](SETUP.zh-CN.md)

手机打开 **Settings → Cloud sync**，电脑打开 **Settings → Account → Cloud sync**。登录 Google，兑换一个一次性 Developer Code。兑换资格跟随 Firebase UID。另一台设备用同一 Google 账号登录后即可打开自己的开关。每台设备默认关闭。这个版本没有 RM10 收款、订阅或购买入口。

## 玩家会看到什么

- 首次开启会先查看存档。设备和云端都有独立进度时，玩家选择主存档，还可勾选导入另一份存档里未完成的任务及关联标签。同名标签沿用主存档，金币、装备、奖励、历史不会叠加。手动关闭后有独立进度，再次开启时也走这一步。
- 启用前会在本地数据库旁的 `CloudBackups` 写入 `before-cloud-*.sqlite3`。只有玩家确认后才会切换。导入备份前先关闭本机同步。备份可能包含私人任务，请妥善保管。不要用旧的本地文件直接覆盖在线数据库。
- 如果另一台设备在本机离线时更换了主存档，请在 **Review saves** 检查新旧进度。取消会保留本机状态。确认切换时可导入未完成的任务，旧存档的待结算奖励不会计入新存档。如果还有待上传操作或未解决的冲突，切换前会额外保留包含原始队列和账号标识的本机恢复副本 `CloudBackups/unsynced-*.sqlite3`。此副本仅供本机排查，请勿分享或作为便携存档导入。
- 同步包含任务、子任务、标签、重复规则、完成与撤销记录、奖励日、专注、角色进度、鱼币、票券、装备、宝箱、战斗、教学与邮件状态。设备偏好、凭据、通知、排行榜授权留在本机。开启私人同步不会开启排行榜。
- 在同步开启期间，断网仍可管理和完成任务、记录专注。未确认操作和任务变更在同一笔 SQLite 事务中保存。联网重试保留操作 ID。奖励按实际完成或结束时间和当时的账号时区结算。购物、兑换、领取、升级和战斗等需要联网。关闭前要先完成进行中的专注或战斗，并同步、解决待处理更改。
- 不同字段自动合并，子任务按 ID 匹配。若两端改了同一字段，可保留其中一版或逐项合并。手机上点任务详情里的 **Review conflicting edits** 可以直接查看这条任务的两个版本。也可以在 **Settings → Review sync → Review edits** 查看所有冲突，包括已删除的任务。其他任务可以继续同步。
- 删除与完成同时发生时，任务保持删除，历史与奖励只保留一份。
- **Time zone** 接受 `Asia/Kuala_Lumpur`、`America/New_York` 或 `UTC+08:00`。首次上传按设备选取时区。无法识别的系统时区使用当时的固定偏移，建议有夏令时的账号手动选择城市。变更时区跨越午夜不会再发一次已结算的奖励。
- 在线设备共享一份运行中的专注计时。断网记录的时间按 UTC 区间取并集。两个 25 分钟的时段重叠 15 分钟时，总计 35 分钟、1 张票。主动切换主存档会让其他设备在下一次同步时重新核对版本。

## 桌宠亲密度

Windows 与 Mac 读取同一个 `Profile.petBond`。模式、开关、大小、位置和计时显示方式留在各设备。未开启同步时，亲密度保存在本地 SQLite。开启后，离线摸猫先在本机显示，重连按服务端结果校准。任务和专注的亲密度由服务端确认后写入。

先部署兼容的 Functions，再发布两端客户端。存档回复以 `petBondVersion: 1` 表示支持，新客户端收到标记后才会将摸猫操作写入待同步队列。服务端兼容旧 Mac 的前后资料快照，仅取新增的一个互动 ID，忽略客户端提交的积分和其他资料修改。新记录另带 `petUtc`。每一代存档用内部的 `PetDays` 和 `PetTouches` 分别记录每日额度和已计分的互动。按账号时区合并不同设备的记录，两秒内密集点击合并，每天最多五次。换时区会继承已用额度，专注零头保留在原日期。

客户端拉完更新后，对未初始化的存档请求 `InitializePetBond`。如果有新操作先到达，由首次相关事务在处理新事件前完成折算。未撤销的已完成任务每项 3 点，已完成或提前结束的专注按有效时长每满 10 分钟 2 点，折算合计最高 20 点。已初始化的资料保留原值。后续每项首次有效完成的任务加 3 点，去除重叠后的当日有效专注每累计 600 秒加 2 点，总上限 300 点。部署前运行模拟器测试和 `Tools/Verify-CloudSync.ps1`，无需批量改写存档。

## 配置测试项目

1. 先按[登录指南](SETUP.zh-CN.md)设置 Firebase Authentication 的 Google 登录、Cloud Firestore 和本地 `Assets/Resources/AccountConnectionConfig.asset`。可从 [示例资产](AccountConnectionConfig.asset.example) 复制。生产、预发布、模拟器要使用不同项目。
2. Windows 和 macOS 用桌面 OAuth 客户端、系统浏览器和 PKCE 回调。填写 `firebaseApiKey`、`firebaseProjectId`、`googleDesktopClientId`。仅在该桌面客户端要求时填写它自己的 `googleDesktopClientSecret`。
3. Android 发行包名为 `com.kjishou.catquest.mobile`，本机开发包名为 `com.kjishou.catquest`。在 Firebase 对应的 Android 应用下分别登记实际安装包签名证书的 SHA-1 和 SHA-256。启用 Play App Signing 时，请核对商店签名。将同一项目的 **Web** OAuth 客户端 ID 填到 `googleWebClientId`。Unity 构建回调会加入 [Credential Manager](https://developer.android.com/identity/sign-in/credential-manager-siwg)。本地模拟器验证包 `com.catquest.cloudtest` 只用于隔离测试。
4. iOS 使用与 Bundle ID 匹配的 `googleIosClientId` 及同项目的 `googleWebClientId`。Unity 导出 Xcode 时加入 [Google Sign-In](https://developers.google.com/identity/sign-in/ios/start-integrating) 的 Swift Package、URL Scheme、GIDClientID 与 GIDServerClientID。需要在 Mac 上完成 Xcode 依赖解析、签名、设备回调测试。
5. 不要在客户端或仓库中放 Web 客户端密钥、服务账号密钥、明文兑换码或真实存档。Windows 使用凭据管理器，Apple 平台使用 Keychain，Android 使用 Keystore 密钥保护刷新凭据。系统存储不可用时只维持当前会话。

## 在本机验证

要求 Unity 6000.3.10f1、Node.js 22、适用的 JDK、Firebase CLI 和 PowerShell。安装 Unity 对应目标的构建模块。以下命令从仓库根目录开始，测试只使用 `demo-catquest-sync` 及本机端口。

```powershell
Set-Location Firebase/functions
npm ci
Set-Location ..
firebase emulators:start --only "auth,functions,firestore" --project demo-catquest-sync
```

在另一个终端中运行服务端与 Unity 测试。每次执行都会新建模拟身份。主工程只允许一个 Unity 编辑器实例，运行批处理前请保存手上的场景。

```powershell
$env:FIRESTORE_EMULATOR_HOST = '127.0.0.1:8080'
node --test Firebase/functions/test/sync.test.js
./Tools/Verify-CloudSync.ps1
./Tools/Verify-CloudPlayer.ps1 -Platform Win64
./Tools/Verify-CloudPlayer.ps1 -Platform Android -Emulator emulator-5582
./Tools/Verify-CloudPlayer.ps1 -Platform Android -Emulator emulator-5582 -SkipBuild -WithWindows "$env:TEMP/CatQuest-CloudTest-Win64"
./Tools/Verify-CloudPlayer.ps1 -Platform OSXUniversal -BuildOnly
./Tools/Verify-CloudPlayer.ps1 -Platform iOS -BuildOnly
```

替换为本机测试模拟器的序列号。测试 APK 是 ARM64，需要 ARM64 或支持 ARM64 转译的 Android 模拟器。脚本创建独立目录、空场景和 `com.catquest.cloudtest` 测试包。配对模式需在同一份代码上先构建 Windows、Android 两份测试包。它们使用相同模拟账号、各自独立的 SQLite 文件，测试同时编辑、离线完成与删除、冲突处理、专注接力和奖励。测试不会打开真实 Google 授权页。Firestore 规则请使用 [verify-rules.mjs](verify-rules.mjs) 在专用模拟器项目内运行。

安装 Unity 的 iOS Build Support 后，最后一条命令会用占位客户端 ID 导出独立的 Xcode 工程，检查 GoogleSignIn 包引用、原生插件、Security.framework、URL Scheme 和登录配置。通过时会输出 `CLOUD_IOS_EXPORT_PASS`。导出检查无法验证签名、真机登录、钥匙串读写或回调。发布前请在 Mac 上用真实客户端配置验证这些流程。

## 经授权发布

Cloud Functions 使用 Node.js 22，区域固定为 `asia-southeast1`，与客户端 URL 对应。部署需要 [Blaze 计费项目](https://firebase.google.com/docs/functions/get-started)。用独立测试项目验收后再考虑正式项目。先检查现有 Firestore 规则并合并其他业务规则，避免误覆盖。以下命令会更改所选项目。

```powershell
Set-Location Firebase
$project = '<approved-project-id>'
firebase deploy --only "functions:catQuestSync,firestore:rules" --project $project
```

在独立管理终端中使用受限的 [Application Default Credentials](https://firebase.google.com/docs/admin/setup)。确认未设置 `FIRESTORE_EMULATOR_HOST`、`FIREBASE_AUTH_EMULATOR_HOST`。发行码前，先在云端登记允许领取的邮件奖励及实际发布版本，下面的版本号仅供演示。输出目录应位于仓库外且仅管理员可访问。

```powershell
Set-Location functions
node tools/gifts.js $project 1.5.3
npm run codes -- $project 10 "$env:USERPROFILE/catquest-private-001.codes"
```

每批 1 至 400 组。输出文件必须是新文件，扩展名为 `.codes`。每行一组 128 位随机码，云端仅以摘要定位。兑换与资格写入在同一 Firestore 事务中完成。重复提交不会额外扣码。另一账号无法使用已兑换的码。每个账号每分钟最多尝试 8 次无效的格式正确的码。

## 维护和边界

- 只有验证过 Google 登录的 HTTPS 函数可操作私人存档。客户端无法直接访问 `syncPlayers`、`syncCodes` 或 `syncGifts`。角色身份取自令牌。公开排行榜继续沿用原有规则。
- 主存档分批写入暂存区，只有原版本没变才会切换。普通更新使用递增版本、持久操作回执及[事务](https://firebase.google.com/docs/firestore/manage-data/transactions)。大量补导任务分批提交，网络中断后重新预览会跳过已经导入的 ID。没有自动删除历史存档、操作日志或未激活批次的定时任务。应监控增长，制定保留期限后再清理。
- 正常前台空闲约每 15 秒检查一次，专注中约每 4 秒一次。后台能继续运行时检查间隔至少 30 秒。新增操作、重新聚焦、手动同步可以提前检查。系统挂起期间不能保证实时推送。失败后使用递增退避。按持续运行一小时估算，每台设备约 240 次空闲检查或 900 次计时检查，另计上传、首次下载和重试。无变更的轮询需要一次函数请求和一次账号文档读取。设置[预算提醒和用量监控](https://firebase.google.com/docs/projects/billing/avoid-surprise-bills)，预算提醒不能作为支出硬上限。
- 服务器对在线消费、发奖和战斗结算做校验。玩家选择的已有本地主存档和离线完成时间都存在信任边界。该设计处理同步一致性，无法证明离线游戏行为真实。发布前还要测试真实 Google 登录、断网与重启、切换账号、系统时区变化、商店签名和 Apple 设备。
