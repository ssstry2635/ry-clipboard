# RY Clipboard

一个黑底白字、可拖动的 Windows 剪贴板小框。只显示历史文本，单击或回车直接粘贴。

项目及产品现名为 **RY Clipboard**，当前版本为 **2.0.1**。从旧版升级时先退出旧程序；历史目录沿用 `%LOCALAPPDATA%\QingTie`，改名不会重置历史记录。

适合填写表单、整理资料、回复消息等需要反复粘贴几段文本的场景。使用原生 WPF / .NET 实现，免安装，无第三方界面框架。

![黑底白字的 RY Clipboard 历史小框](docs/images/ry-clipboard.png)

**[下载最新版](https://github.com/ssstry2635/ry-clipboard/releases/latest)** · **[给 agent 的安装与使用指南](docs/AGENT_INSTALL.md)** · **[开发约定](AGENTS.md)**

## 下载与安装

1. 系统要求：Windows 10 / 11 x64，以及 [.NET Desktop Runtime 10 x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)。普通使用不需要 SDK。
2. 打开 [Releases](https://github.com/ssstry2635/ry-clipboard/releases)，下载 `RYClipboard-2.0.1-win-x64.zip` 和可选的 `SHA256SUMS.txt` 校验文件。
3. 解压到固定文件夹，保留全部文件，双击 `RYClipboard.exe`。程序常驻系统托盘。

压缩包不包含 .NET 运行时；应用文件约 250 KB，不代表运行时体积或内存占用。缺少运行环境时，请从上方微软链接安装 **Windows Desktop Runtime** 的 x64 版本。

Agent 可以阅读 [专用指南](docs/AGENT_INSTALL.md)，或审阅后使用仓库中的安装脚本：

```powershell
git clone https://github.com/ssstry2635/ry-clipboard.git
powershell -NoProfile -ExecutionPolicy Bypass -File .\ry-clipboard\tools\Install-RYClipboard.ps1 -Version v2.0.1 -Launch
```

该命令只为此次 PowerShell 进程指定执行策略，不会修改系统的执行策略设置。安装脚本下载固定版本的 Release、核对 SHA-256，并复制到当前用户的程序目录；不会安装 .NET、开启开机启动或要求管理员权限。

## 使用

运行解压目录中的 `RYClipboard.exe`，或源码构建后的 `发布/RYClipboard/RYClipboard.exe`。

1. 在任意软件中依次复制几段文字。
2. 把输入光标放在要粘贴的位置，按 **Ctrl + Alt + V**。
3. 小框出现在输入光标左侧，最近复制的文字排在最上方，默认显示最多六行；上下键或滚轮可继续浏览历史。
4. **↑ / ↓** 选择，**Enter** 粘贴当前选中条目；也可以直接**鼠标单击**某一行粘贴。
5. **Esc** 收起。按住顶部“剪贴板”栏可以拖动小框。

选中哪一条，就粘贴哪一条。长文本在小框中截短显示，实际插入保留完整内容、换行和空格。粘贴后小框自动收起。复制历史不会因为粘贴旧条目而改变顺序。

右键托盘图标可打开设置、暂停记录、清空历史或退出。主界面没有搜索栏、合并按钮、队列按钮或装饰图形。

快捷键注册时检测占用，失败时依次尝试 `Ctrl + Shift + F9`、`Ctrl + Alt + F9`、`Ctrl + Shift + F10`，实际快捷键显示在托盘提示中。也可在设置中更换。旧版的队列快捷键已停用。

## 位置与兼容性

优先读取目标应用的系统输入光标；没有系统光标时，在后台限时尝试读取文本无障碍信息。应用没有公开输入光标位置时，退到鼠标附近，可手动拖动。左侧空间不足时放到右侧，并保证小框留在当前屏幕可见区域。

粘贴前会保存原窗口与输入控件，等待快捷键、回车及鼠标按钮松开，将**所选文本**直接写入 Windows Unicode 剪贴板并核对，然后返回原输入位置。标准文本控件使用同步粘贴；其他软件使用 `Ctrl + V`。不能返回原输入控件或遇到权限限制时，会保留已复制文本并提示。

管理员窗口、远程桌面、游戏或特殊编辑器可能拒绝模拟输入。程序不要求管理员权限，也不会在输入焦点改变时继续向其他窗口粘贴。

## 历史与隐私

- 默认最多 300 条、普通记录 30 天过期；相同文本去重。旧版固定记录兼容保留，2.0 不提供固定操作，所有内容均按复制时间显示。
- 单条最多 20 万个 UTF-16 字符，全部历史文本最多 500 万个字符；只记录文本，忽略图片、复制的文件和空白内容。
- 仅记录本程序运行期间新复制的内容，不导入 Windows 的其他历史记录。
- 数据在 `%LOCALAPPDATA%\QingTie\history.dat`，使用 Windows DPAPI 按当前账户加密。程序不发送网络请求。加密不能隔离同一登录账户下的其他进程。
- 默认排除 KeePass、KeePassXC、1Password、Bitwarden；支持 `ExcludeClipboardContentFromMonitorProcessing`、值为 0 的 `CanIncludeInClipboardHistory` 和 `Clipboard Viewer Ignore` 标记。
- 密码、验证码或密钥不一定带排除标记，复制敏感内容前可从托盘暂停。
- 关闭保留历史后，磁盘正常历史会替换为空记录；当前记录只留在内存。清空历史不修改系统当前剪贴板。
- 保存采用临时文件、刷盘和原子替换。损坏文件会尽量保留为 `history.unreadable.dat`；主动清空历史或关闭持久保存时也会清理此备份。

## 发布与开发

支持 Windows 10 / 11 x64，需要 [.NET Desktop Runtime 10 x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)。免安装，移动时请保留整个“RY Clipboard”文件夹。开机启动默认关闭；开启后若移动程序，请重新保存开机启动设置。

使用 .NET SDK 10 编译：

```powershell
.\build.ps1
```

输出 `发布/RYClipboard/RYClipboard.exe` 和 `发布/RYClipboard-2.0.1-win-x64.zip`。自动数据与界面检查结果在 `artifacts/verification.txt`，预览在 `artifacts/RYClipboard-preview.png`。

实际桌面回归入口为 `Tests/DesktopRunner/DesktopRunner.csproj`，需要先编译 `Tests/Target`。回归测试只使用独立的测试数据目录和专用输入框，测试全局快捷键、光标左侧定位、上下选择、回车粘贴较早条目、鼠标单击粘贴中间条目、多行 Unicode 原位置插入、避免自身粘贴重排历史、排除标记和拖动。该测试需要可交互的桌面；后台终端没有前台权限时，可把“RY Clipboard · 粘贴验证靶场”激活后继续。结果在 `artifacts/desktop-verification.txt`。

详细构建、回归与隐私约定见 [AGENTS.md](AGENTS.md)。`artifacts/`、所有 `bin/obj`、本地历史与日志都被 Git 忽略。二进制包通过 Release 分发，不提交到源码仓库。

开发参数：`--background` 后台启动；`--data-dir <目录>` 使用独立数据目录；`--diagnostics` 记录启动诊断。普通使用不需要这些参数。

实现依据：[微软输入光标信息](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-guithreadinfo)、[Unicode 剪贴板发布](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setclipboarddata)、[剪贴板排除标记](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats)。
