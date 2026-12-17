<p align="center"><img src="assets/icon-128.png" width="88" alt="LocalRDP MCP"></p>
<h1 align="center">LocalRDP MCP</h1>

<p align="center"><strong>AI 在后台点它的，你在 Windows 主桌面用自己的鼠标。</strong></p>
<p align="center"><a href="README.en-US.md">English</a> · 简体中文 · <a href="https://github.com/Flyvhidbwo/LocalRDP-MCP/releases/latest">下载 Windows x64 版</a> · <a href="docs/guide.zh-CN.md">使用手册</a></p>

让 AI 在浏览器里填表，你刚切回编辑器，它又把鼠标移了过去。更麻烦的是，如果你们在同一个桌面打字，文字可能落在另一个窗口里。

**LocalRDP MCP 给 AI 一张单独的 Windows 桌面。** 它通过本机回环 RDP 创建同一用户的子会话。AI 在里面看窗口、点按钮、输入和保存文件。你继续使用主桌面，想看进度时从系统托盘打开只读预览。

| 你在主桌面 | AI 在子桌面 |
| --- | --- |
| 继续编辑文档、用鼠标、切换窗口 | 在另一套窗口中操作应用，有自己的指针和输入焦点 |
| 打开 AI 刚保存的文件 | 写入同一用户有权访问的本机目录 |
| 双击托盘图标查看进度 | 预览显示时暂停自动输入，隐藏后重新观察 |
| 从 DSH 换到 Codex 或 Claude Code | 保留已经打开的应用，各 MCP 进程排队使用 |

这项隔离只覆盖经 `localrdp` 的 `desktop_*` 工具执行的操作。**内置 Computer Use 仍可能占用主桌面。** Windows 任务视图里的“新建桌面”也不会创建这种独立登录会话。

## 适配哪些 Agent

接入点是 **Agent 客户端的本地 MCP 功能**。同一个模型换到不同客户端，能调用的工具也会不同。这里的“已验证”只覆盖表中列出的步骤。

| Agent / 客户端 | 验证到哪一步 | 如何接入 |
| --- | --- | --- |
| [DeepSeek Harness（DSH）](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/mcp/mcp-client/README.md) | CLI 客户端插件发现 18 个工具并读取在线状态。桌面版自带 CLI 通过 GitHub 标签安装了插件，未在 Electron 聊天中跑完整任务 | `.\Register.ps1 -Targets DSH` 或下文的单配置档插件 |
| [OpenAI Codex](https://developers.openai.com/codex/mcp/) | Codex app-server 发现 18 个工具。独立 MCP 测试验证了子桌面复用和读取控件 | `.\Register.ps1 -Targets Codex` |
| [Claude Code](https://code.claude.com/docs/en/mcp) | 用户级注册成功，`claude mcp get localrdp` 返回 Connected。未测试模型对话 | `.\Register.ps1 -Targets Claude` |
| Cursor、VS Code / GitHub Copilot、Claude Desktop | 官方支持本地 stdio，尚未逐一实测 | [按客户端配置](docs/compatibility.md#manual) |
| Gemini CLI、Cline、OpenCode v2 | 官方支持本地 stdio，尚未逐一实测 | [按客户端配置](docs/compatibility.md#manual) |
| 只支持远程 HTTP/SSE 的平台、云端沙箱、纯网页聊天 | 当前版本无法直接连接 Windows 托盘 | 需要在这台 Windows 电脑上运行支持本地工具的客户端 |

**选模型时看两件事。** 能调用工具的纯文本模型可以用 `desktop_tree` 读窗口、按钮和输入框。视觉模型还需要客户端能传递图片，才能用 `desktop_observe` 看截图。画布、游戏和远程画面可能没有可读控件，优先用视觉模式。

**选项目时看程序在哪里运行。** 适合有 Windows 图形界面的表单、办公工具、桌面软件和 GUI 测试。打开项目文件后可以在子桌面操作，主桌面从磁盘读取保存结果。仅支持同机同账户的活动主会话。需要 UAC、安全桌面、管理员窗口或多个 Agent 同时独占不同桌面的工作不适用。

[查看客户端示例、系统版本、项目适配边界和排障指南 →](docs/compatibility.md)

## 快速上手

在支持 RDP 子会话的 Windows x64 电脑上使用。已在 Windows 11 专业版验证。请先确认系统版本和组织策略允许本机子会话。需要 .NET Framework 4.8，注册脚本需要 PowerShell 7。Windows 家庭版不在支持范围内。

1. 下载 [Release 的 Windows x64 压缩包](https://github.com/Flyvhidbwo/LocalRDP-MCP/releases/latest)，解压到固定目录。GitHub 的 Source code 压缩包需要自行编译。
2. 在解压目录运行 `.\bin\ChildSessions.exe status`。如果显示 `False`，先确认这台电脑允许开启此功能，再在管理员终端运行一次 `.\bin\ChildSessions.exe enable`。这是整机设置。
3. 回到**普通权限**的 PowerShell，选择你要用的客户端注册。只使用 DSH 时执行 `.\Register.ps1 -Targets DSH` 即可。安装多个客户端时可以双击 `Register-All.cmd`。
4. 双击 `bin\LocalRdpDesk.exe`。看到托盘里的蓝绿双窗口图标后，重新打开客户端或新建对话。首次登录由 Windows 处理，不要把密码或 PIN 发给 AI。
5. 发出第一个任务。

> 只用 localrdp MCP，先检查 desktop_status，再调用 desktop_acquire。获准后在子桌面启动 testpad，用 desktop_tree 找到输入框和验证按钮。只报告它们的名称和位置，不点击、不打字。完成或失败后都调用 desktop_release，保持预览隐藏，保留连接。不要使用内置 CUA 或 window_*。

**判断是否成功**　工具返回 `connected=true`、`viewerOffScreen=true` 和 `previewVisible=false`，测试窗里能读到 `Test input` 和 `Verify input`。如果 Windows 拒绝切换焦点，可以把窗口 ID 传给 `desktop_tree`。纯文本模型通过 UI Automation 读控件，无需接收截图。

## 接入 DeepSeek Harness

两种方式选一种，重复注册会造成同名工具冲突。客户端和托盘必须使用**同一个安装目录**。

- **用户级注册**　`.\Register.ps1 -Targets DSH` 在 DSH 用户层加入一段带标记的 MCP 配置，适用于使用同一 DSH_HOME 的桌面版和 CLI。移除时加 `-Remove`。
- **按配置档安装 DSH 插件**　仓库根目录包含 [dsh.bundle](package.json) 和 [Cordis 配置](cordis.patch.yml)。先把 Release 里的运行时放在 `%LOCALAPPDATA%\LocalRDP-MCP`，确保 `bin\LocalRdpMcp.exe` 在这个目录内。也可以在启动 DSH 前把 `LOCALRDP_MCP_EXE` 指向实际 EXE 的绝对路径。再用以下命令为 web 配置档加载插件。插件本身不下载 EXE，也不改 Windows 设置。

```powershell
dsh plugin --profile web add github:Flyvhidbwo/LocalRDP-MCP#v1.2.0
```

在 DSH 里可通过 `mcp__localrdp__desktop_status` 检查连接。若要给 Codex 或 Claude Code 注册，在解压目录运行 `.\Register.ps1 -Targets Codex,Claude`。其他支持本地 stdio 的客户端可使用 `.\Register.ps1 -ExportOnly .\new-config` 导出配置示例。

## 使用边界

- **共用文件，窗口独立。** 保存后另一边可读取磁盘文件。已打开的应用能否实时刷新取决于软件本身。避免两边同时写同一文件。部分单实例应用可能打开在主桌面，输入前应核对目标。
- **同一账户拥有相同的文件权限。** 子会话不能隔离不可信代码。只连接可信客户端。截图、窗口标题和控件文本可能发送给模型。不要让模型操作凭据或安全提示。旧版 `window_*` 可见窗口工具会涉及主桌面。
- **托盘控制连接。** 右键可以暂停、查看排队、隐藏预览或注销。正常连接时点预览的 × 会隐藏窗口。先保存再注销，注销会关闭所有客户端共用的应用。重启或注销 Windows 后需要重新启动托盘。
- **指针保护。** 预览即使隐藏，也可能影响主指针。程序把 RDP 控件放到显示范围之外，并在发送输入前核对实际位置。遇到鼠标跳动，先在托盘暂停，再检查显示器布局和状态。[实测范围和局限](docs/verification.md)包含一次 640 像素的指针移动对照。
- **登录问题。** Windows 登录方式、共享模型或本机策略可能影响回环登录。程序不保存密码，不修改防火墙、NLA 或共享策略。遇到失败先看 `%LOCALAPPDATA%\LocalRDP\desk.log`，不要反复重试或关闭验证。

## 从源码构建

需要 Visual Studio 2022 的 MSVC x64、ATL、CMake、Windows SDK 和 Roslyn。请在单独的源码目录构建，避免覆盖运行中的程序。

```powershell
.\Build.ps1
.\tests\Test-Mcp.ps1
node .\tests\test-lease.cjs
```

[完整工具说明](docs/guide.zh-CN.md) · [验证方法](docs/verification.md) · [微软子会话文档](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions)

## 许可和致谢

LocalRDP MCP 采用 [MIT 许可证](LICENSE)，包含 v1.2.0 版本。分发时请保留版权声明和许可文本。

基于 [charles-cty/LocalRDP](https://github.com/charles-cty/LocalRDP/tree/eb555fc9a8a2c2b0afe44f7380470d26c66443c0) 修改，保留[上游 MIT 许可证](vendor/LocalRDP/LICENSE)。感谢 [Anode 的指针问题记录](https://github.com/skulitom/Anode/blob/main/bugreports/2026-09-18-viewer-moves-the-real-pointer.md) 对隐藏预览仍会影响主指针的分析。
