# 给 AI agent 的安装与使用指南

RY Clipboard是 Windows 桌面程序，不是 MCP 服务、浏览器扩展或无界面粘贴 API。Agent 可以帮助用户安装、启动和验证它；日常交互由全局快捷键和小浮框完成。

仓库：<https://github.com/ssstry2635/ry-clipboard>

## 用户可以直接复制给 agent 的任务

> 请从 https://github.com/ssstry2635/ry-clipboard 安装RY Clipboard v2.0.1。先阅读 README 和 docs/AGENT_INSTALL.md，检查 Windows x64 和 .NET Desktop Runtime 10；下载对应 Release 并校验 SHA-256，安装到当前用户目录后后台启动。保留已有剪贴板历史，不开启开机启动、不更改系统安全设置。告诉我实际快捷键和退出方法。若要测试，只使用专用测试文本和测试输入框。

## 1. 检查环境

```powershell
[Environment]::Is64BitOperatingSystem
dotnet --list-runtimes
```

支持 Windows 10/11 x64；运行时列表应包含 `Microsoft.WindowsDesktop.App 10.x.x`。只有 `Microsoft.NETCore.App` 或 ASP.NET 运行时还不够。普通安装不需要 .NET SDK。

缺少运行时，请使用 [微软 .NET 10 下载页面](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0) 中的 **Windows Desktop Runtime x64**，并按当前用户授权及环境权限安装。仓库安装脚本不会代为安装运行时。

无可交互桌面时可以下载和解压，但不能承诺快捷键、输入光标定位或自动粘贴已验证。Linux、macOS、容器、锁屏状态不能完成本程序的桌面验收。

## 2. 安装已发布版本

普通用户从 [Release](https://github.com/ssstry2635/ry-clipboard/releases/tag/v2.0.1) 下载：

- `RYClipboard-2.0.1-win-x64.zip`
- `SHA256SUMS.txt`

安装脚本不需要 SDK。先获取并审阅脚本，再运行，不要把下载的内容直接管道给 `Invoke-Expression`：

```powershell
git clone https://github.com/ssstry2635/ry-clipboard.git
powershell -NoProfile -ExecutionPolicy Bypass -File .\ry-clipboard\tools\Install-RYClipboard.ps1 -Version v2.0.1 -Launch
```

默认目录为 `%LOCALAPPDATA%\Programs\RYClipboard`。需要改路径时传 `-InstallDirectory 'D:\Apps\RYClipboard'`。不带 `-Launch` 只安装，不启动。执行策略参数只影响当前进程。

脚本会下载固定版本、核对 Release 中提供的 SHA-256、检查压缩包路径和必需文件，再复制应用文件。校验用于发现损坏或与同一 Release 校验文件不一致的下载；不是代码签名或独立来源的信任证明。现有程序运行时脚本会停止安装并提示先从托盘退出，不会强杀进程或删除历史。

也可以手动解压，把整个包含 `RYClipboard.exe`、`RYClipboard.dll`、`RYClipboard.deps.json`、`RYClipboard.runtimeconfig.json` 的文件夹放到固定位置。不要只复制 EXE。

## 3. 启动与日常使用

```powershell
$ryClipboardExe = Join-Path $env:LOCALAPPDATA 'Programs\RYClipboard\RYClipboard.exe'
Start-Process -FilePath $ryClipboardExe -ArgumentList '--background' -WindowStyle Hidden
```

1. 程序启动后，复制不同的文本 A、B、C。
2. 在目标输入框放好输入光标，按默认 **Ctrl + Alt + V**。
3. 小框优先出现在输入光标左侧。按 **↑ / ↓** 选择；按 **Enter** 或单击某一行，粘贴该行的完整文本。
4. **Esc** 收起；拖动顶部移动小框；滚轮浏览更早记录。
5. 托盘图标右键可打开设置、暂停记录、清空历史或退出。

快捷键被占用时会尝试备用组合，实际快捷键在托盘提示中。不要未经检查就告诉用户一定是默认组合。可以在设置中修改呼出快捷键。旧版本的 `Ctrl + Alt + B` 队列功能已移除。

程序不能公开读取输入光标时会退到鼠标位置；屏幕左侧空间不足时放右侧。管理员应用和特殊编辑器可能拒绝自动粘贴，此时可使用已写入的选中文本手动 `Ctrl + V`。不要通过提升RY Clipboard权限或修改 Windows 安全设置来自动规避限制。

## 4. 验收要看真正的输入结果

在专用空白测试输入框中验收：

- 连续复制 A、B、C 后，三个条目都存在。
- 选择较早的 A 并回车，输入框得到 A，而不是最后复制的 C。
- 单击 B，输入框得到 B；不需要双击。
- 在两段文字中间设置光标，选择多行中文/emoji，验证插入位置、换行和内容。
- 验证顶部拖动、Esc 收起、失焦收起，以及快捷键重复呼出。

仅检测到进程、剪贴板改变或 SendInput 返回成功，不算完成粘贴验收。不要向用户正在编辑的文档、聊天框、密码框或在线表单注入测试文字；测试会修改系统剪贴板，应先明确它属于用户已授权的工作范围。源码里的专用回归窗口和运行方法见 [AGENTS.md](../AGENTS.md)。

## 5. 更新、卸载与数据

从改名前的版本升级时，先退出旧的 `QingTie.exe`，再启动新的 `RYClipboard.exe`。历史目录及单实例标识保留兼容；如果曾开启开机启动，更新后在设置里重新保存一次，以更新启动路径。

- 更新前从托盘选择退出；用新版本的完整文件夹替换应用文件。不要删除 `%LOCALAPPDATA%\QingTie`，它是历史目录。
- 开机启动默认关闭。仅在用户要求时开启；移动路径后重新保存开机启动设置。
- 卸载时先在设置里关闭开机启动，再退出程序，移除安装目录。保留历史，除非用户要求一起删除。
- `%LOCALAPPDATA%\QingTie\history.dat` 使用当前 Windows 账户 DPAPI 加密，不适合作为跨用户可移植数据。不要上传到 GitHub、云盘或诊断服务。
- 复制敏感数据前暂停记录。排除标记和默认密码管理器名单不能识别所有秘密。

## 6. 从源码构建

仅需改代码或不使用 Release 时安装 .NET SDK 10，并在仓库根目录运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

输出在 `发布\RYClipboard`。先读根目录 [AGENTS.md](../AGENTS.md)，遵循小框交互、焦点恢复、实际粘贴回归及隐私约定。
