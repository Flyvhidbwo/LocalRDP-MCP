# 兼容性指南 · LocalRDP MCP 1.2

[English summary](#english) · [客户端配置](#manual) · [安装指南](../README.md) · [验证记录](verification.md)

能否接入取决于三个条件。客户端能在本机运行 MCP 程序，Windows 能建立独立的子会话，模型能读懂目标应用提供的界面信息。只要其中一项缺失，就可能出现“能列出工具，却不能操作”的情况。

## 已经验证的组合

| 组件 | 环境 | 结果和限制 |
| --- | --- | --- |
| Windows | Windows 11 Pro x64，主会话通过远程桌面登录 | 本机回环登录、隐藏预览、跨连接复用均通过。没有覆盖所有系统版本和显示器组合。 |
| DSH CLI | 0.2.1-rc.2 | 使用该版本的 MCP 客户端插件，在独立的工具注册环境发现 18 个工具，读到已连接的子会话。 |
| DSH 桌面版附带 CLI | 0.3.0-rc.2 桌面安装包 | 在独立 DSH_HOME 中从 GitHub 安装 v1.2.0，web 配置合成后有且只有一个 localrdp 条目。没有在 Electron 的 desktop 配置档里执行模型任务。 |
| Codex CLI | 0.178.0-alpha.5 | app-server 提供的服务器列表中可见全部 18 个工具。不同对话是否共用 MCP 进程由客户端决定。 |
| Claude Code | 2.1.311 | 用户级 stdio 注册完成并显示 Connected。未验证模型能否在每个权限模式下执行任务。 |
| MCP stdio | 2024-11-05、2025-03-26、2025-06-18、2025-11-25 | 每个版本均单独完成 initialize、ping、tools/list 和 desktop_status。版本握手通过不代表客户端支持所有图片、权限或交互功能。 |

`Register-All.cmd` 尝试注册三类客户端。脚本查找 PATH 中的 `codex.exe` 和 `claude.cmd`，通过 DSH_HOME 或 `%USERPROFILE%\.dsh` 查找 DSH 用户配置。若你只有别的启动文件名，可以按下表手动配置。插件安装和 DSH 用户级注册只需选一种。

<a id="manual"></a>

## 手动接入 · Manual setup

下面是基于各客户端官方文档的配置示例。除上表中的客户端外，其余均未完成实机验证。先解压 Windows 运行时，再启动 `bin\LocalRdpDesk.exe`。把示例里的 `C:/Tools/LocalRDP-MCP` 换成你的实际目录。只合并 localrdp 条目，保留已有服务器配置。

| 客户端与官方说明 | 建议配置 |
| --- | --- |
| [Cursor](https://cursor.com/docs/context/mcp) | 在用户目录的 `.cursor/mcp.json` 中加入 [stdio 条目](../examples/mcp-stdio.json)。使用本地 Agent。 |
| [VS Code / GitHub Copilot](https://code.visualstudio.com/docs/copilot/customization/mcp-servers) | 命令面板运行 `MCP: Add Server`，选择本机命令 stdio，名称填 `localrdp`。用下方命令与参数。请在 Windows 端运行。 |
| [Gemini CLI](https://geminicli.com/docs/tools/mcp-server/) | 在用户目录的 `.gemini/settings.json` 中合并 [mcpServers 条目](../examples/mcp-servers.json)。 |
| [Claude Desktop](https://modelcontextprotocol.io/docs/develop/connect-local-servers) | 使用 `%APPDATA%\Claude\claude_desktop_config.json` 的 [mcpServers 配置](../examples/mcp-servers.json)。Claude Code 的注册与桌面版分开。 |
| [Cline](https://docs.cline.bot/mcp/configuring-mcp-servers) | 在 MCP Servers 设置打开 JSON，合并 [mcpServers 条目](../examples/mcp-servers.json)。 |
| [OpenCode v2](https://opencode.ai/docs/mcp-servers/) | 在 `opencode.jsonc` 使用 [mcp.servers 配置](../examples/opencode-v2.json)。命令和参数同在一个数组中，旧版请核对所用版本的配置格式。 |
| 其他本地 Agent 或自研 Harness | 用标准输入输出启动 MCP 进程，保持进程贯穿任务。消费工具返回的 text，支持视觉时也处理 image。 |

| 字段 | 值 |
| --- | --- |
| 名称 / Name | `localrdp` |
| 传输 / Transport | `stdio` |
| 可执行文件 / Command | `C:/Tools/LocalRDP-MCP/bin/LocalRdpMcp.exe` |
| 参数 / Arguments | `["--stdio"]` |
| 运行身份 / Context | 与托盘相同的普通用户、相同 Windows 会话和安装目录 |

`LocalRdpDesk.exe` 由用户启动以维持登录，`LocalRdpMcp.exe` 由各客户端按需启动。如果把后者放在另一份项目副本中，会出现工具正常列出但连接状态为 offline 的情况。

## 哪些项目适合

| 工作负载 | 推荐做法 | 主要限制 |
| --- | --- | --- |
| 表单、安装前检查、内部管理系统 | 用 desktop_tree 读取按钮、文本框和坐标。操作后重新核对 | 控件必须由应用通过 Windows UI Automation 暴露。不会直接按节点 ID 执行操作 |
| 浏览器、Electron、Office、IDE | 先在子桌面启动和核对窗口，必要时用截图 | 单实例程序可能复用主桌面进程，浏览器配置和文档可能被锁定 |
| 图片编辑、图形设计、画布、自绘控件 | 使用支持图片输入的模型与 desktop_observe | 截图无法保证读到硬件加速、受保护内容或游戏画面 |
| 本地代码和文件 | 共享有权访问的工作目录，保存后从另一会话读取 | 应用缓存与未保存的内容不共享，两个进程同时写可能覆盖文件 |
| 多 Agent 接力 | 先 acquire，确认 granted=true，工作结束 release | 多个 MCP 进程轮流控制同一桌面。一个进程内部的并发任务要由客户端串行处理 |
| 登录、UAC、管理员窗口、系统安全提示 | 由本人处理 | 不支持自动化这些界面。不要让模型接触密码或 PIN |
| 云端、WSL、Docker、远程开发机、macOS、Linux | 让实际启动 MCP 服务端的进程位于本机 Windows 用户会话 | 当前没有网络网关。只支持远程 HTTP 或 SSE 的宿主无法直接连接 |

应用启动清单允许对 `apps.json` 添加可信程序的绝对 EXE 路径，例如 `{"myapp":"C:\\Tools\\MyApp\\MyApp.exe"}`。先保存子桌面工作，再退出托盘并重新打开托盘和客户端。工具不提供任意命令行。清单只约束启动工具，不会隔离共享账户下已有的窗口或文件。

## Windows 适用范围

[上游要求](https://github.com/charles-cty/LocalRDP#requirements)列出 Windows 10 1903 及以上的专业版、企业版、教育版，Windows 11 相应版本和 Windows Server。以上是上游给出的候选范围。本项目提供 x64 版，已验证 Windows 11 Pro x64。其他版本、ARM64 和特殊企业策略环境需要自行验证。家庭版不在支持范围内。

启用子会话是整机操作。先验证组织策略和本机功能。脚本不自动修改密码、来宾共享方式、凭据委派、防火墙或 NLA。不要为了连接而降低验证要求。参阅 [Windows 子会话](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions)。

## 连接后怎么判断适配成功

1. 在新对话中只调用 `desktop_status`。`connected=true`、`owned=true` 表示该托盘和子会话已连接。`viewerOffScreen=true`、`previewVisible=false` 表示预览已移出可见范围。
2. 调用 `desktop_acquire`，看到 `granted=true` 后再开始。`position` 大于零表示正在排队，30 秒内再次申请保留位置。
3. 在空闲测试环境用 `desktop_launch` 启动 `testpad`，传 `autoCloseTest=true`。空白测试窗 15 秒后自动关闭。不要输入真实数据。
4. 调用 `desktop_tree`，确认节点中有 Test input 和 Verify input。若目标没有成为前台窗口，传该窗口的 ID 再读。`focusOnly=true` 的帧只能用于尝试切换焦点。
5. 如果要测试视觉能力，只在已获授权且不含敏感内容的测试桌面调用 `desktop_observe`，确认客户端和模型收到图像。无法接收图片时继续用控件树。
6. 结束时调用 `desktop_release`，保留运行中的子桌面。如果主鼠标意外移动，先暂停托盘，再确认客户端没有调用内置 CUA、可见窗口工具或其他桌面插件。

<a id="english"></a>

## English summary

The first table records the exact Windows and client builds checked. The [manual setup table](#manual) links to the official configuration references. Cursor, VS Code with Copilot, Gemini CLI, Claude Desktop, Cline and OpenCode v2 are candidates based on documented stdio support. They have not been individually tested with LocalRDP MCP.

Replace the example path with your own installation and merge only the localrdp entry. Launch the tray manually. The client starts LocalRdpMcp.exe with --stdio under the same non-elevated Windows account, user session and installation path. Keep the MCP process alive through the task. A different installation directory will discover tools but cannot use the running tray.

Windows 11 Pro x64 was tested. Other editions supported by the upstream RDP host are candidates only. A Linux container, remote workspace or HTTP-only service cannot directly own this Windows desktop. Text-only models need tool calling and UI Automation support in the target app. Visual tasks additionally require a model and client that handle image results.

Use desktop_status, acquire a lease, open an empty TestPad with autoCloseTest=true, inspect it using desktop_tree and release control. Only inspect a screenshot when permitted. Shared files, single-instance applications and inherited account permissions still matter. Keep credentials, elevated windows and consent prompts outside automated workflows.
