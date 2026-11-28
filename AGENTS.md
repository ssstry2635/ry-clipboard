# Working on RY Clipboard

RY Clipboardis a native Windows text clipboard picker. Read `README.md` for the product and `docs/AGENT_INSTALL.md` to install or operate an existing release. This file guides agents modifying the repository.

## Product contract

- Keep the popup small (about 300 device-independent pixels wide), black with white text. No logo, illustration, search bar, multi-select, merge UI, or paste queue in the popup.
- Open through a registered global hotkey, default `Ctrl + Alt + V`. Detect conflicts; never silently take a shortcut already registered by another app.
- Place the popup to the left of the INPUT CARET, not the screen center. Clamp to the active monitor; use the right side when the left side has no room. If the target exposes no caret, use a bounded accessibility attempt, then mouse placement.
- Newest copy first. Up/Down selects; Enter or a SINGLE mouse click pastes that exact item at the original input position. Esc dismisses. The header is draggable.
- Do not reorder rows underneath an open picker. Do not re-record self-pastes or move an old item to the top merely because it was pasted.
- Keep full text, whitespace, Unicode, and newlines for actual pasting; only truncate the preview.

## Stack and structure

Windows 10/11 x64; .NET SDK 10 for building, .NET Desktop Runtime 10 for running. WPF UI, WinForms tray icon, direct Win32 clipboard and input APIs. There are no third-party NuGet dependencies.

- `MainWindow.xaml` / `.cs`: popup, selection, focus restoration and paste dispatch.
- `Core/ClipboardService.cs`: clipboard listener, privacy exclusions, bounded retry, synchronous Unicode publication and verification.
- `Core/CaretLocator.cs`: native caret, bounded accessibility fallback, monitor placement.
- `Core/Native.cs`: Win32 interop. Keep INPUT structures correct on x64.
- `Core/Models.cs`: deduplication, retention and size limits; old pinned records remain compatible.
- `Core/EncryptedStore.cs`: current-user DPAPI, serialized snapshots and atomic disk writes.
- `App.xaml.cs`: single instance, startup and shutdown.
- `SettingsWindow.*`: tray-accessible settings.
- `Tests/`: executable checks without a test framework package; dedicated editor fixtures for desktop regression.

## Build and non-interactive checks

From the repository root in PowerShell:

```powershell
.\build.ps1
```

The script puts .NET's CLI home in `.buildhome`, runs data/storage and offscreen WPF checks, publishes to `发布/RYClipboard`, and creates the ZIP. Results and a synthetic UI preview go to `artifacts/`. The working directory must remain the repository root for test output paths.

If execution policy blocks local scripts, use a process-scoped invocation rather than changing machine policy:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

For a compile-only iteration:

```powershell
$env:DOTNET_CLI_HOME = Join-Path (Get-Location) '.buildhome'
$env:MSBuildEnableWorkloadResolver = 'false'
dotnet build .\RYClipboard.csproj -c Release -p:NuGetAudit=false
```

Use a separate process for each WPF test mode. WPF permits only one Application instance per AppDomain. Offscreen layout tests do not prove cross-process paste behavior.

## Required checks for input/paste changes

Build and run the dedicated desktop regression on an unlocked, interactive Windows desktop:

```powershell
$env:DOTNET_CLI_HOME = Join-Path (Get-Location) '.buildhome'
$env:MSBuildEnableWorkloadResolver = 'false'
dotnet build .\Tests\Target\RYClipboard.Target.csproj -c Release -p:NuGetAudit=false
dotnet build .\Tests\DesktopRunner\DesktopRunner.csproj -c Release -p:NuGetAudit=false
Start-Process .\Tests\DesktopRunner\bin\Release\net10.0-windows\RYClipboard.Tests.exe
```

If Windows refuses foreground activation, activate only the fixture window titled `RY Clipboard · 粘贴验证靶场`. The runner will continue. Read `artifacts/desktop-verification.txt`; require the final `RESULT: PASS`. Launch success, exit code zero, a changed clipboard, or a nonzero SendInput return value alone are not sufficient.

The current runner tests generic Ctrl+V injection with a RichTextBox. It verifies copies A/B/C, actual older/middle item insertion, global shortcut, caret placement, original-position multiline Unicode insertion, self-paste exclusions, privacy flag and header dragging. When changing the standard-edit WM_PASTE path, also run the fixture without `--generic` (adjust the fixture launch arguments in the test when necessary). Restore the intended test mode afterward.

Testing changes the system clipboard and temporarily uses foreground keyboard/mouse input. Use only fixture text and fixture windows. Close the dedicated fixtures when done. Do not interact with a user's chat, document, password manager, or active form as a test target. Do not change global security settings to bypass an automation or input restriction.

## Correctness and privacy

- Freeze the selected text before async work. Never substitute `Clipboard.GetText()` for the selected history item.
- Publish concrete `CF_UNICODETEXT` memory, transfer ownership only on successful SetClipboardData, and verify the resulting text. Release every failed HGLOBAL allocation and every clipboard lock.
- Wait for modifiers, Enter and mouse confirmation to be released. Restore and check the original window/focus; stop if the user changes focus. Do not elevate the app to force pastes.
- Respect clipboard privacy formats and excluded process names. No network requests from the app.
- Keep current-user DPAPI, atomic replacement, serialized saves, history/character caps, bounded accessibility and clipboard retries.
- Never read or upload `%LOCALAPPDATA%\QingTie`, clipboard history, diagnostic logs or user text for ordinary development. Use `--data-dir` for isolated runs. Production single-instance coordination remains per user, even with this option; use the fixture runner for parallel testing.
- The history directory, mutex/event names and autostart value key intentionally retain legacy identifiers so upgrading the product name preserves existing history/settings and prevents parallel old/new instances. Do not rename those persistence identifiers without an explicit migration plan.
- Never commit `artifacts/`, `发布/`, `.buildhome/`, any `bin/obj`, credentials, `.env`, `*.dat` or logs. The only screenshot committed under `docs/images/` uses synthetic example text.

## Release

Keep `RYClipboard.csproj`, `build.ps1`, installer defaults and documented version/asset names in sync. Run the relevant checks, publish the entire framework-dependent folder as `RYClipboard-<version>-win-x64.zip`, and upload `SHA256SUMS.txt` beside it on the GitHub Release. Do not claim the ZIP includes .NET or is a self-contained executable. Do not silently stop running production instances or overwrite an installed version during an unrelated development task.
