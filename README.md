# NeedMeYet?

A small Windows panel that shows when an AI coding session needs your attention. A bear types or pushes boxes during work. Requests and unread results take priority. The menus are primarily in Simplified Chinese.

Get **v0.38.8** from **Releases** · [简体中文](#简体中文) · [Release notes](RELEASE.md) · [MIT license](LICENSE)

## Start on Windows

1. Use a Windows 11 x64 desktop with .NET Framework 4.8.1, Windows UI Automation, system SQLite and Chinese font support. This build is unsigned. Check the ZIP with `Get-FileHash .\NeedMeYet-v0.38.8-windows-x64.zip -Algorithm SHA256` against the release checksum before extracting.
2. Extract the entire ZIP into a **private, writable local folder**. Keep it separate from any existing installation and out of shared or synced folders. No administrator privileges, installer or account login in this app are required.
3. For a synthetic preview without live discovery, run `.\NeedMeYet.exe --render-ui sample.png 0 1 0` in PowerShell from that folder. Use a fresh output filename. Open the PNG to see a sample card.
4. Double-click `NeedMeYet.exe` for LIVE mode. Press **M** and choose **连接状态诊断** to inspect available signals. Standby is expected without compatible local evidence.

| Key | Action |
| --- | --- |
| M / right-click | Themes, animation, diagnostics and reminders |
| S / P | Switch 240 or 320 px / toggle always on top |
| Space or → | Browse the next card |
| H / Enter | Toggle history / action bar |
| Esc | Exit |

Click a verified title or status heading to request navigation in the installed Codex client. Click the artwork to browse. A route can be refused when identity or freshness is uncertain. Hiding an alert affects the panel only. The app cannot approve a tool call or answer a question.

## What works without a host

- The clock, standby scenes, optional break reminders and sample renderer run locally. Break timers estimate active computer use from Windows idle, lock and power signals.
- LIVE can observe eligible, named local sessions on compatible Windows Codex desktop builds. This depends on client-specific local metadata and accessibility controls. Layout, package and schema changes can break detection. An empty panel does not establish that all work has finished.
- The public package does **not** include a hook installer, event writer, authenticated directory publisher or cloud credentials. It does not configure Codex. Existing compatible event files can augment detection. Events alone cannot validate a title. Some approvals, questions, results and navigation targets may never appear.
- Host-created sessions and remote lists can require an authorized external Dot integration. It is not a public real-time API. Some deployments refresh lists on a five-minute cycle, so changes can arrive late. This build does not schedule those refreshes. Remote navigation rejects stale lists. No Claude or general cross-provider support is claimed.

## Data and removal

LIVE reads local session names and metadata from the current Codex home, including the session index and SQLite databases. It can observe accessible desktop status controls, scan newly appended client notification log data and read matching event files under `%LOCALAPPDATA%\AgentGlance\events` or `AGENTGLANCE_EVENT_DIR`. Use only trusted local event sources. Real session titles may be visible to anyone viewing the screen.

The panel stores reminder preferences, local result and read markers, and reliability counters beside the executable. Some identifiers are hashed and still linkable. It can consume existing user-protected directory files. It does not ship those files or use a hosted telemetry service. Opening a conversation hands a link to the client, which may sync its own read state. Do not share your running folder or real screenshots.

To update, close the panel and extract into a new directory. To remove it, close it and delete only its dedicated folder after saving any settings you want. External hooks, client files and event directories are separate. Never delete the Codex home to uninstall this program.

## Build from source

From a clean checkout on Windows 11 x64 with the 64-bit .NET Framework compiler and Windows metadata installed, run these commands in PowerShell.

```powershell
.\build.cmd
if ($LASTEXITCODE) { throw "Build failed" }
$p = Start-Process .\bin\NeedMeYet.exe -ArgumentList '--selftest' -Wait -PassThru
if ($p.ExitCode) { throw "Self-test failed" }
.\bin\NeedMeYet.exe --render-ui sample.png 0 1 3
```

No package restore, SDK download, privileged host or API key is used by the build. The legacy compiler may vary timestamps and module IDs between builds. Verify a downloaded package with its published hash. Never commit the contents of a working installation.

## 简体中文

NeedMeYet? 是 Windows 桌面状态小屏。工作时小熊打字或推箱子，有审批、提问或未读结果时优先显示提醒。请在原客户端中处理请求。

1. 下载并核对发行页的 SHA-256，将 ZIP 解压到独立、可写、非同步的本机目录。程序未签名，无需管理员权限。
2. 双击 `NeedMeYet.exe`。按 **M → 连接状态诊断** 查看信号。按 **S** 切换大小，**P** 置顶，**H** 查看历史，**→** 翻卡，**Esc** 退出。
3. 没有兼容数据时会显示待机画面。可在程序目录用 PowerShell 执行 `.\NeedMeYet.exe --render-ui sample.png 0 1 0` 生成合成示例。这个命令不接入真实会话。
4. 公开包不安装 Hook，不包含 Dot 授权名单发布器或个人配置。部分本机会话、云端会话、审批和跳转依赖额外来源，可能延迟或不可用。已有宿主的名单同步可能间隔五分钟，独立程序不提供这项同步。
5. LIVE 会读取本机客户端元数据、辅助功能控件、通知日志和兼容事件。真实标题可能显示在屏幕上。提醒设置、结果标记和稳定性统计会写到程序旁，请勿分享运行目录。退出后删除单独解压的文件夹即可卸载，勿删除客户端数据。
