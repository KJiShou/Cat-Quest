# Windows 和 macOS 统一发布

两台电脑从同一个已提交的 `main` 版本构建。任一台先创建一个 GitHub 草稿，两台分别上传，最后由一位发布人检查并确认公开。脚本固定使用 [KJiShou/Cat-Quest](https://github.com/KJiShou/Cat-Quest/releases)。以下命令都在仓库根目录执行，版本号仅作示例。

## 发布前准备

- 两端安装 Git、Git LFS、Python 3.9 或更高版本、支持 `gh api --slurp` 的 GitHub CLI 和项目指定的 Unity 编辑器。用有仓库写入权限的账号执行 `gh auth login`，然后用 `gh auth status` 确认。保持 `gh` 在 PATH 中。
- 在 Unity 设置中把 `bundleVersion` 调高到三段数字，例如 `1.5.5`。保持公司名、产品名和应用标识不变。将版本变更、代码和 UTF-8 发布说明一起合入 main。说明不超过 8000 个 UTF-16 单元，会作为 Windows 更新提示公开。
- 两端同步相同的 Git 提交，执行 `git lfs pull`，核对 `git rev-parse HEAD` 和 `git status --short`。关闭此项目的 Unity Editor，处理完待执行的 Editor 请求。只在干净的发布工作区构建，不要将私钥、密码或本机配置写入仓库。
- Windows 安装 Windows Build Support 和更新器所需的 .NET Framework 工具。按 [Firebase 设置](../Firebase/SETUP.md) 在本机配置排行榜。缺少配置会阻止正式打包。Mac 安装 Mac Build Support (Mono)、Command Line Tools 以及带私钥的 Developer ID Application 证书。

## 1. 在任一台电脑初始化一次

```sh
python3 Tools/release/release.py init docs/releases/v1.5.5.md
```

Windows 可将 `python3` 换成 `py -3`。版本号读取自 ProjectSettings，文件名不决定版本。首次初始化要求 HEAD 等于远端 main，版本高于当前 Latest。先由一人完成初始化，再通知另一端使用输出中的完整提交。即使 main 继续前进，仍然从该提交构建。同一版本重复初始化只复用匹配的草稿，不修改说明。重复草稿、已公开版本和标签冲突均会阻止继续。

## 2. 分别构建与上传

两个平台可按任意顺序执行。构建完成后，先在本机验证，再上传。构建目录为 `Builds/Releases/v<版本>/<提交>/<win 或 mac>/`，其中包含 Unity 日志、构建报告、player 和 assets。脚本只上传指定附件。

### Windows PowerShell

```powershell
$env:UNITY_EDITOR = 'C:\Program Files\Unity\Hub\Editor\6000.3.10f1\Editor\Unity.exe'
py -3 Tools/release/release.py build win
# 验证安装包能启动，并使用隔离存档测试从上一版升级后再上传
py -3 Tools/release/release.py upload win
```

脚本调用 [Windows 打包工具](../Tools/Publish-CatQuestPackage.ps1)，检查非开发版、排行榜配置、SQLite 原生库、更新器及内嵌版本。上传 Windows x64 ZIP、`catquest-update.json` 和 `build-win.json`。更新器的测试工具见 [Windows 更新说明](../UPDATES.zh-CN.md)。

### macOS 终端

首次使用时，在仓库外准备安装镜像工具。按本机实际路径设置 Unity 可执行文件。

```sh
python3 -m venv "$HOME/.venvs/catquest-release"
source "$HOME/.venvs/catquest-release/bin/activate"
python3 -m pip install dmgbuild==1.6.5
security find-identity -v -p codesigning
```

首次发布 Mac 应用内更新时，下载固定版本的 Sparkle SDK，核对下载摘要，并创建专用的 EdDSA 签名密钥。

```sh
SDK=$(python3 Tools/release/sparkle.py)
"$SDK/bin/generate_keys" --account CatQuest-Sparkle
```

私钥留在发布机的登录钥匙串中。按 [Sparkle 密钥说明](https://sparkle-project.org/documentation/#2-set-up-your-private-key) 将备份保存到仓库外的加密存储，换机时导入同一密钥。不要把私钥放入应用、构建记录或 Git。后续构建自动读取公钥。请勿重新生成密钥，否则旧版可能无法验证更新。

在钥匙串已有 `CatQuest-Notarization` 时直接复用。新电脑可执行下面的命令，在 Apple 提示时输入 App 专用密码。不要将密码写到命令行。

```sh
xcrun notarytool store-credentials CatQuest-Notarization --apple-id "你的 Apple 账号邮箱" --team-id "你的团队 ID"
```

每次构建时执行以下命令，将占位符替换为证书列表中对应的签名身份。另有钥匙串配置时可设置 `CATQUEST_NOTARY_PROFILE`。

```sh
source "$HOME/.venvs/catquest-release/bin/activate"
export UNITY_EDITOR="/Applications/Unity/Unity-6000.3.10f1/Unity.app/Contents/MacOS/Unity"
export CATQUEST_SIGN_ID="Developer ID Application 证书的 SHA-1 指纹"
python3 Tools/release/release.py build mac
# 分别解压 ZIP、挂载 DMG，检查应用启动、桌宠与拖拽安装
python3 Tools/release/release.py upload mac
```

Mac 脚本向 Apple 提交两次公证。先签名并公证应用，再用附带票据的应用生成 ZIP 和 DMG。DMG 独立签名、公证。上传前检查 Gatekeeper、票据、ARM64 架构、版本、Applications 链接和两个包中的应用内容。用 Sparkle 对最终 ZIP 和 `appcast.xml` 分别签名并验证，签名后不可修改附件。上传 Mac ZIP、DMG、`appcast.xml` 和 `build-mac.json`。构建记录仅含应用标识、版本、提交、草稿 ID、平台、附件哈希与大小、Apple 受理结果及提交 ID。发布端核对记录与 GitHub 的摘要，实际签名和票据检查由 Mac 完成。

## 3. 复核并手动公开

在检出同一提交的电脑运行。确认草稿说明、测试结果及附件无误后，再执行第二条。

```sh
python3 Tools/release/release.py verify
python3 Tools/release/release.py publish
```

`verify` 只读。两端的提交、版本、草稿 ID、文件名、大小、SHA-256、Windows 更新地址、Mac 清单的版本与 ZIP 地址及摘要、两次 Apple 公证记录必须匹配。只接受上述七个附件，以及脚本生成的可选 `SHA256SUMS.txt`。额外附件也会阻止发布。

`publish` 要求键入完整标签（如 `v1.5.5`），再次校验附件，写入校验和文件，最后将草稿公开并设为 Latest。由一位发布人完成，确认期间请勿手动编辑草稿或同时发布其他版本。直接在 GitHub 网页点击发布会绕过脚本检查。

公开后脚本检查 Git 标签、Latest、匿名更新清单和安装包下载入口。网络延迟或超时可能发生在已经公开之后，先核实 GitHub 状态，使用 `python3 Tools/release/release.py check-public` 只读重查。不会自动撤回已公开的版本。

## 中断与恢复

- **上传中断**。保留本地构建目录，重新运行对应的 upload。已完整上传且哈希相同的附件会跳过。部分文件需重新上传，不续传单个文件的字节。
- **同名冲突、摘要缺失或上传状态异常**。脚本不会删除、覆盖或自动选取草稿。由发布人核对草稿 ID 和本地原件，查明原因后再处理冲突。不要把不同批次的签名文件拼在一起。
- **构建失败**。查看对应目录的 unity.log、build-result.txt 和 Apple 返回的 JSON。先将原工作目录移到安全位置，再用空目录重新构建。若已经成功构建，只需重试上传。
- **本地演练**。运行 `python3 -m unittest discover -s Tools/tests`。测试使用模拟 GitHub 与测试文件，不创建线上草稿或标签。真机签名、公证和 Windows 更新验证仍应在实际发版时执行。


## Mac 升级验证

首次从旧版升级，手动将带 Sparkle 的应用拖入「应用程序」并从那里运行。普通 Unity 导出的应用没有打包更新器，只能用作开发测试。正式版本通过 GitHub Releases 的 `latest/download/appcast.xml` 检查更新。安装时 Unity 仅在回环地址临时提供已下载的 ZIP，Sparkle 验签后解压。用户取消授权时应能继续使用旧版。

使用隔离的 macOS 测试账户和两个递增版本，分别验证普通可写安装和需管理员授权的安装。先检查信箱、设置显示同一版本，关闭面板再打开应保留下载进度。模拟断网、损坏包、授权取消、存档只读、专注及战斗状态，确认不会误装或中断活动。成功重启后核对存档、桌宠、过期通知和礼包领取记录。发布后从上一正式版本复测，并运行 `check-public` 确认两个匿名更新入口。
