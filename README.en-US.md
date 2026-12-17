<p align="center"><img src="assets/icon-128.png" width="88" alt="LocalRDP MCP"></p>
<h1 align="center">LocalRDP MCP</h1>

<p align="center"><strong>Let an agent use Windows without taking your mouse.</strong></p>
<p align="center"><a href="README.md">简体中文</a> · English · <a href="https://github.com/Flyvhidbwo/LocalRDP-MCP/releases/latest">Download for Windows x64</a></p>

You switch to your editor while an agent fills out a form. The pointer jumps back to the browser. If you start typing, your text might go into the wrong window.

LocalRDP MCP gives the agent a **separate Windows child session** on the same computer. It has its own pointer, keyboard focus and windows. You keep using your main desktop and can open a read-only preview from the tray. Both sessions share the same user's files.

| Feature | What it does |
| --- | --- |
| Local RDP | The tray maintains one loopback child session across MCP client restarts. |
| Shared control | Independent clients take turns with a FIFO queue and an idle timeout. |
| Text and vision | Read UI Automation controls by window ID, or request screenshots for a vision model. |
| Input checks | The viewer stays outside the display area. Input is blocked when the preview is visible or the viewer's position cannot be verified. |

## Agent compatibility

The Windows client must be able to launch **local stdio MCP servers**. Model choice determines whether it can use screenshots.

| Agent or host | Level of verification | Setup |
| --- | --- | --- |
| [DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/mcp/mcp-client/README.md) | The CLI plugin found 18 tools and read online status. The desktop application's bundled CLI installed the GitHub tag. No full Electron chat run. | `.\Register.ps1 -Targets DSH` or the profile bundle below |
| [Codex](https://developers.openai.com/codex/mcp/) | Codex app-server discovered 18 tools. Independent MCP checks verified reuse and UI tree reads. | `.\Register.ps1 -Targets Codex` |
| [Claude Code](https://code.claude.com/docs/en/mcp) | User registration succeeded. `claude mcp get localrdp` reported Connected. No model conversation test. | `.\Register.ps1 -Targets Claude` |
| Cursor, VS Code / GitHub Copilot, Claude Desktop, Gemini CLI, Cline, OpenCode v2 | Documented local stdio support. Individual clients have not been tested with this project. | [Manual configuration](docs/compatibility.md#manual) |
| Remote HTTP/SSE-only clients, cloud sandboxes and browser-only chat | No direct transport to the Windows tray | Run the MCP host in the active Windows user session |

**Models.** Tool-capable text models can read control names and bounds with `desktop_tree`. For screenshots, the model must accept images and the host must forward MCP image content. Canvas-based apps often need vision.

**Workloads.** Suitable for forms, office workflows and GUI checks in ordinary Windows apps. The child shares disk access. Elevated windows, secure prompts and independent simultaneous desktops are outside the supported scope. See the [compatibility guide](docs/compatibility.md#english).

## Getting started

Tested on Windows 11 Pro x64 with .NET Framework 4.8. Windows Home is unsupported. Use a machine where local RDP child sessions are available and permitted. Registration scripts require PowerShell 7.

1. Download the Windows x64 ZIP from [Releases](https://github.com/Flyvhidbwo/LocalRDP-MCP/releases/latest) and extract it to a permanent directory. Source archives require a build.
2. Run `.\bin\ChildSessions.exe status` in that directory. If disabled, an administrator can run `.\bin\ChildSessions.exe enable` once. This changes a machine-wide setting.
3. Back in a regular PowerShell session, run `.\Register.ps1 -Targets DSH`, `.\Register.ps1 -Targets Codex,Claude` or `.\Register.ps1 -All`. Use `-Remove` to undo a registration. Other clients can launch the absolute path to `bin\LocalRdpMcp.exe` with `--stdio`. All clients must use the same installation and active Windows user session as the tray.
4. Open `bin\LocalRdpDesk.exe` once without elevation. Handle any Windows authentication prompt yourself. Restart your MCP client if needed.

Start with a read-only inspection of the test form.

> Use only localrdp desktop tools. Check desktop_status and request desktop_acquire. After it is granted, launch testpad in the child and use desktop_tree to report the input field and button names. Do not click or type. Keep the preview hidden and release the lease with desktop_release even on failure. Leave the child running. Do not fall back to built-in computer use or window tools.

Check for `connected=true`, `viewerOffScreen=true` and `previewVisible=false`. If Windows denies focus, pass the desired window ID from `windows` to `desktop_tree`. A background tree frame only permits a focus attempt. Observe the foreground again before input.

## DeepSeek Harness bundle

Use **one** integration method. The registration script adds an entry to the DSH home overlay. For a single profile, install this repository's [Cordis bundle](cordis.patch.yml) instead. First extract the runtime so `%LOCALAPPDATA%\LocalRDP-MCP\bin\LocalRdpMcp.exe` exists or set `LOCALRDP_MCP_EXE` to the absolute path before starting DSH.

```powershell
dsh plugin --profile web add github:Flyvhidbwo/LocalRDP-MCP#v1.2.0
```

The bundle configures DSH's MCP client. It does not download or start a Windows login. Check `mcp__localrdp__desktop_status` after launching the tray. No npm account or install scripts are needed.

## Boundaries and controls

- Only `localrdp` child tools target the child session. Built-in computer use and the legacy `window_*` tools can affect the main desktop. Single-instance applications can reuse windows in another session. Verify where the app opened.
- Disk files and account permissions are shared. Unsaved edits do not sync. Avoid concurrent writes. This is not a security sandbox. Connect only trusted clients. Screenshots, titles and accessibility text can reach the selected model.
- Use `desktop_acquire` before work and `desktop_release` on exit. If queued, poll again within 30 seconds. The default idle timeout is 90 seconds. Clients sharing a single MCP process must serialize their own tasks.
- Right-click the tray icon to pause or sign out. Save work before signing out. Closing a live preview normally hides it. Relaunch the tray after a Windows restart or sign-out. There is no password store or auto-start service.
- If you notice pointer movement, pause from the tray and check display placement. See the [test results and limits](docs/verification.md). Registration does not change firewall, NLA or local account sharing policies.

## Build

Use Visual Studio 2022 with MSVC x64, ATL, CMake, the Windows SDK and Roslyn. Build in a separate folder. Run `.\Build.ps1` and then `.\tests\Test-Mcp.ps1`. Node.js is required only for the offline queue test, `node tests/test-lease.cjs`.

## License and credits

LocalRDP MCP is available under the [MIT license](LICENSE), including version 1.2.0. Retain the copyright and license notices when redistributing it.

This project adapts [charles-cty/LocalRDP](https://github.com/charles-cty/LocalRDP/tree/eb555fc9a8a2c2b0afe44f7380470d26c66443c0) under its [MIT license](vendor/LocalRDP/LICENSE). See also [Windows child sessions](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions) and [Anode's report on pointer reflection](https://github.com/skulitom/Anode/blob/main/bugreports/2026-09-18-viewer-moves-the-real-pointer.md).
