<p align="center"><img src="assets/icon-128.png" width="68" alt="LocalRDP MCP"></p>
<h1 align="center">LocalRDP MCP</h1>

<p align="center"><strong>让 AI 在后台操作 Windows，不跟你抢鼠标和键盘。</strong></p>
<p align="center">简体中文 · <a href="README.en-US.md">English</a> · <a href="#install">交给 AI 安装</a> · <a href="#agents">支持的 Agent</a> · <a href="docs/guide.zh-CN.md">使用手册</a></p>

![你在主桌面编辑文档，AI 在独立的子桌面填写表单。两边都有自己的指针和输入焦点，都能读取已保存的文件。](assets/desktop-isolation.zh-CN.svg)

<a id="install"></a>

## 请把以下指令粘贴给你所使用的 AI

点击代码框右上角的复制按钮，发给能联网、能在本机执行命令的 AI。**DSH、Codex、Claude Code** 都有配套注册脚本。

```text
请按下面的指南，在这台 Windows 电脑上安装并启动 LocalRDP MCP，只配置当前客户端。
https://raw.githubusercontent.com/Flyvhidbwo/LocalRDP-MCP/main/docs/install-agent.md
已有安装请复用。启用系统功能前先征得我同意。最后只检查连接状态，不操作主桌面。
```

AI 会检查电脑环境、校验下载包、配置当前客户端，再确认后台连接。首次启用可能需要你确认管理员提示或在 Windows 窗口登录。**不要把密码或 PIN 发给 AI。** 如果当前对话还看不到新工具，重新打开客户端或新建对话即可。

[查看 AI 安装指引](docs/install-agent.md) · [查看系统要求](docs/compatibility.md#windows-适用范围) · [下载 Windows x64 版](https://github.com/Flyvhidbwo/LocalRDP-MCP/releases/latest)

## 装好以后怎么用

把下面这段发给 AI，先让它在子桌面里找出测试窗口的两个控件。整个任务无需移动鼠标或输入文字。

```text
只用 localrdp 的 desktop_* 工具，保持预览隐藏。先查 desktop_status，再调用 desktop_acquire。
获准后用 desktop_launch 打开 testpad（autoCloseTest=true），用 desktop_tree 读出输入框和按钮名称。
不要点击、打字或使用内置 CUA。结束或失败时都调用 desktop_release，保留后台连接。
```

如果 AI 读到了 `Test input` 和 `Verify input`，说明它可以读取子桌面里的控件。空白测试窗会在约 15 秒后关闭。双击托盘里的蓝绿双窗口图标可以查看进度，显示预览时会暂停自动输入。

**日常派任务时，记得说“只用 localrdp 的 `desktop_*` 工具”。** 内置 Computer Use 和旧版 `window_*` 工具仍可能操作主桌面。LocalRDP MCP 通过本机 RDP 建立同一账户的独立子会话。任务视图里的“新建桌面”仍然共用鼠标。

<a id="agents"></a>

## 适配哪些 Agent

关键在于客户端能否在本机启动 **stdio MCP 服务**。同一台电脑上的多个客户端可以排队复用一个子桌面，切换 Agent 时能接着用已打开的应用。

| Agent / 客户端 | 验证到哪一步 |
| --- | --- |
| [DeepSeek Harness（DSH）](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/mcp/mcp-client/README.md) | CLI 客户端插件发现 18 个工具并读取在线状态。桌面版自带 CLI 通过 GitHub 标签安装了插件，未在 Electron 聊天中跑完整任务 |
| [OpenAI Codex](https://developers.openai.com/codex/mcp/) | Codex app-server 发现 18 个工具。独立 MCP 测试验证了子桌面复用和读取控件 |
| [Claude Code](https://code.claude.com/docs/en/mcp) | 用户级注册成功，`claude mcp get localrdp` 返回 Connected。未测试模型对话 |
| Cursor、VS Code / GitHub Copilot、Claude Desktop | 官方支持本地 stdio，尚未逐一实测 |
| Gemini CLI、Cline、OpenCode v2 | 官方支持本地 stdio，尚未逐一实测 |
| 只支持远程 HTTP/SSE 的平台、云端沙箱、纯网页聊天 | 当前版本无法直接连接 Windows 托盘 |

**哪些模型能用？** 能调用工具的纯文本模型可以用 `desktop_tree` 读窗口、按钮和输入框。视觉模型还需要客户端能传递图片，才能用 `desktop_observe` 看截图。画布、游戏和远程画面可能没有可读控件，优先用视觉模式。

**哪些项目适合？** 适合有 Windows 图形界面的表单、办公工具、桌面软件和 GUI 测试。打开项目文件后可以在子桌面操作，主桌面从磁盘读取保存结果。仅支持同机同账户的活动主会话。需要 UAC、安全桌面、管理员窗口或多个 Agent 同时独占不同桌面的工作不适用。

[查看客户端示例、系统版本、项目适配边界和排障指南 →](docs/compatibility.md)

## 其他安装方式

<details>
<summary>手动安装和注册 Windows 客户端</summary>

在支持 RDP 子会话的 Windows x64 电脑上使用。已在 Windows 11 专业版验证。请先确认系统版本和组织策略允许本机子会话。需要 .NET Framework 4.8，注册脚本需要 PowerShell 7。Windows 家庭版不在支持范围内。

1. 下载 [Release 的 Windows x64 压缩包](https://github.com/Flyvhidbwo/LocalRDP-MCP/releases/latest)，解压到固定目录。GitHub 的 Source code 压缩包需要自行编译。
2. 在解压目录运行 `.\bin\ChildSessions.exe status`。如果显示 `False`，先确认这台电脑允许开启此功能，再在管理员终端运行一次 `.\bin\ChildSessions.exe enable`。这是整机设置。
3. 回到**普通权限**的 PowerShell，运行 `.\Register.ps1 -Targets DSH`、`.\Register.ps1 -Targets Codex` 或 `.\Register.ps1 -Targets Claude`。要配置所有检测到的客户端，双击 `Register-All.cmd`。
4. 双击 `bin\LocalRdpDesk.exe`。看到托盘里的蓝绿双窗口图标后，重新打开客户端或新建对话。首次登录由 Windows 处理，不要把密码或 PIN 发给 AI。

其他支持本地 stdio 的客户端可用 `.\Register.ps1 -ExportOnly .\new-config` 导出配置示例，再按[客户端说明](docs/compatibility.md#manual)合并。客户端和托盘必须指向同一目录。

</details>

<details>
<summary>DeepSeek Harness 插件和配置档</summary>

两种方式选一种，重复注册会造成同名工具冲突。客户端和托盘必须使用**同一个安装目录**。

- **用户级注册**　`.\Register.ps1 -Targets DSH` 在 DSH 用户层加入一段带标记的 MCP 配置，适用于使用同一 DSH_HOME 的桌面版和 CLI。移除时加 `-Remove`。
- **按配置档安装 DSH 插件**　仓库根目录包含 [dsh.bundle](package.json) 和 [Cordis 配置](cordis.patch.yml)。先把 Release 里的运行时放在 `%LOCALAPPDATA%\LocalRDP-MCP`，确保 `bin\LocalRdpMcp.exe` 在这个目录内。也可以在启动 DSH 前把 `LOCALRDP_MCP_EXE` 指向实际 EXE 的绝对路径。再用以下命令为 web 配置档加载插件。插件本身不下载 EXE，也不改 Windows 设置。

```powershell
dsh plugin --profile web add github:Flyvhidbwo/LocalRDP-MCP#v1.2.0
```

在 DSH 里可通过 `mcp__localrdp__desktop_status` 检查连接。

</details>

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
