<p align="center"><img src="assets/icon-128.png" width="68" alt="LocalRDP MCP"></p>
<h1 align="center">LocalRDP MCP</h1>

<p align="center"><strong>Let an agent use Windows in the background while you keep your mouse and keyboard.</strong></p>
<p align="center"><a href="README.md">简体中文</a> · English · <a href="#install">Ask AI to install</a> · <a href="#agents">Supported agents</a> · <a href="docs/compatibility.md#english">Compatibility</a></p>

![You edit a document on the main desktop while an agent fills out a form in a child session. Each has its own pointer and keyboard focus. Both can read saved files.](assets/desktop-isolation.en.svg)

<a id="install"></a>

## Paste this into your AI client

Copy the block below into a client that can open links and run commands on this Windows PC. **DeepSeek Harness, Codex and Claude Code** have dedicated registration scripts.

```text
Use this guide to install and start LocalRDP MCP on this Windows PC for this client only.
https://raw.githubusercontent.com/Flyvhidbwo/LocalRDP-MCP/main/docs/install-agent.md
Reuse an existing install. Ask before enabling Windows features.
Verify the connection without controlling my main desktop.
```

Your agent checks the machine, verifies the download, registers the server and checks the connection. You may need to approve a Windows administrator prompt or sign in locally. **Never send a password or PIN to the agent.** If the new tools are missing, reopen the client or start a new conversation.

[Read the setup instructions](docs/install-agent.md) · [Check requirements](docs/compatibility.md#english) · [Download for Windows x64](https://github.com/Flyvhidbwo/LocalRDP-MCP/releases/latest)

## Try a first task

Send this to your agent to check that it can read a form without clicking or typing.

```text
Use only localrdp desktop_* tools. Keep the preview hidden. Check desktop_status, then
call desktop_acquire. Once granted, launch testpad with autoCloseTest=true using
desktop_launch. Read the input and button names with desktop_tree. Do not click, type
or use built-in computer use. Always call desktop_release on exit. Leave the session running.
```

Look for `Test input` and `Verify input`. The empty form closes after about 15 seconds. Double-click the blue and teal tray icon to check progress. A visible preview pauses automated input.

**Tell your agent to use only the `localrdp` server's `desktop_*` tools.** Built-in computer use and legacy `window_*` tools can still affect your main desktop. LocalRDP uses loopback RDP to create a separate child session under the same Windows account. Task View virtual desktops share a pointer.

<a id="agents"></a>

## Agent compatibility

The Windows client must be able to launch **local stdio MCP servers**. Multiple clients can take turns using the same child session and its open applications.

| Agent or host | Level of verification |
| --- | --- |
| [DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/mcp/mcp-client/README.md) | The CLI plugin found 18 tools and read online status. The desktop application's bundled CLI installed the GitHub tag. No full Electron chat run. |
| [Codex](https://developers.openai.com/codex/mcp/) | Codex app-server discovered 18 tools. Independent MCP checks verified reuse and UI tree reads. |
| [Claude Code](https://code.claude.com/docs/en/mcp) | User registration succeeded. `claude mcp get localrdp` reported Connected. No model conversation test. |
| Cursor, VS Code / GitHub Copilot, Claude Desktop, Gemini CLI, Cline, OpenCode v2 | Documented local stdio support. Individual clients have not been tested with this project. |
| Remote HTTP/SSE-only clients, cloud sandboxes and browser-only chat | No direct transport to the Windows tray |

**Models.** Tool-capable text models can read control names and bounds with `desktop_tree`. For screenshots, the model must accept images and the host must forward MCP image content. Canvas-based apps often need vision.

**Workloads.** Suitable for forms, office workflows and GUI checks in ordinary Windows apps. The child shares disk access. Elevated windows, secure prompts and independent simultaneous desktops are outside the supported scope. See the [compatibility guide](docs/compatibility.md#english).

## Alternative setup options

<details>
<summary>Manual Windows setup and client registration</summary>

Tested on Windows 11 Pro x64 with .NET Framework 4.8. Windows Home is unsupported. Use a machine where local RDP child sessions are available and permitted. Registration scripts require PowerShell 7.

1. Download the Windows x64 ZIP from [Releases](https://github.com/Flyvhidbwo/LocalRDP-MCP/releases/latest) and extract it to a permanent directory. Source archives require a build.
2. Run `.\bin\ChildSessions.exe status` in that directory. If disabled, an administrator can run `.\bin\ChildSessions.exe enable` once. This changes a machine-wide setting.
3. Back in a regular PowerShell session, run `.\Register.ps1 -Targets DSH`, `.\Register.ps1 -Targets Codex,Claude` or `.\Register.ps1 -All`. Use `-Remove` to undo a registration. Other clients can launch the absolute path to `bin\LocalRdpMcp.exe` with `--stdio`. All clients must use the same installation and active Windows user session as the tray.
4. Open `bin\LocalRdpDesk.exe` once without elevation. Handle any Windows authentication prompt yourself. Restart your MCP client if needed.

See [configuration examples for other clients](docs/compatibility.md#manual).

</details>

<details>
<summary>DeepSeek Harness profile bundle</summary>

Use **one** integration method. The registration script adds an entry to the DSH home overlay. For a single profile, install this repository's [Cordis bundle](cordis.patch.yml) instead. First extract the runtime so `%LOCALAPPDATA%\LocalRDP-MCP\bin\LocalRdpMcp.exe` exists or set `LOCALRDP_MCP_EXE` to the absolute path before starting DSH.

```powershell
dsh plugin --profile web add github:Flyvhidbwo/LocalRDP-MCP#v1.2.0
```

The bundle configures DSH's MCP client. It does not download or start a Windows login. Check `mcp__localrdp__desktop_status` after launching the tray. No npm account or install scripts are needed.

</details>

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
