<img src="../assets/LocalRDP.png" width="72" alt="LocalRDP 双窗口图标">

# LocalRDP MCP 1.2

让 Codex、DeepSeek Harness（DSH）、Claude Code 等本机客户端轮流使用同一个 Windows 后台子桌面。托盘负责维持登录，MCP 客户端通过 stdio 复用它。关闭一个聊天不会注销子桌面。

初次安装时，先把[首页的安装指令](../README.md#install)复制给可以在本机执行命令的 AI。已有安装可以直接试试[第一个任务](../README.md#装好以后怎么用)。

## 开始使用

1. 将整个目录保存到固定位置。登录程序和所有客户端必须使用同一目录、同一 Windows 用户、同一个活动的主会话及普通用户权限。不要只移动 bin 里的某个文件。
2. 在 Windows x64 上使用 .NET Framework 4.8 或更高版本。可在项目目录运行 `.\bin\ChildSessions.exe status` 检查子会话开关。需要开启时由本机管理员确认后运行 `.\bin\ChildSessions.exe enable`。首次连接可能需要本人在 Windows 窗口中验证。不要把密码提供给模型。
3. 使用 PowerShell 7。双击 `Register-All.cmd` 给检测到的三个客户端注册，也可以只选需要的客户端。已注册的机器不用重复安装。注册不改变 Windows 网络策略。
4. 双击 `bin\LocalRdpDesk.exe` 一次。右下角任务栏的 ∧ 里会出现蓝绿双窗口图标。托盘已运行时，再次打开不会创建新登录。重新打开需要使用 MCP 的客户端或新建会话，先查 `desktop_status`。
5. Windows 注销或重启后需再次打开托盘程序。没有设置开机启动，不保存用户密码。主会话断开时停止接受自动操作。连接故障也可能结束子桌面。

**可复制给模型的任务说明**

> 只使用 localrdp 的 desktop_* 工具，先检查 desktop_status，调用 desktop_acquire，获准后再开始任务。用 desktop_tree 读取窗口和控件，需要图片且支持视觉时才用 desktop_observe。每次操作前核对窗口和最新 frame。不要调用内置 CUA、window_* 或 desktop_stop，不要显示预览，不操作登录和安全提示。任务结束或失败时调用 desktop_release，保留后台连接。

将具体任务附在后面。DSH 和 Claude Code 中显示的工具名可能带 `mcp__localrdp__` 前缀。内置 CUA 仍可能操作用户的主桌面。客户端自身的权限提示仍然有效。

## 托盘与预览

- 双击托盘图标或右键选择“显示只读预览”。预览显示时自动输入会被阻止。正常连接时点预览窗口的 × 会隐藏预览，也可从托盘选“隐藏预览”。托盘异常退出后显示的英文故障恢复窗口例外，按其提示先保存工作。
- 右键可看占用进程和排队数量，打开安装目录或暂停。暂停会清空队列和旧帧。恢复后客户端应重新申请并观察。空闲时的状态通常为 `connected=true`、`viewerOffScreen=true`、`inputReady=true`、`previewVisible=false`。
- 要彻底退出，先保存工作，再从托盘选择“注销子桌面并退出”。所有共用此桌面的程序都会关闭。

## 注册、导出和移除

在项目目录打开 PowerShell 7，按需运行其中一条。安装使用当前目录的绝对路径。

```powershell
.\Register.ps1 -All
.\Register.ps1 -Targets Codex,DSH
.\Register.ps1 -Targets Claude
.\Register.ps1 -ExportOnly .\new-config
.\Register.ps1 -Targets DSH -Remove
.\Register.ps1 -All -Remove
```

| 客户端 | 写入范围 |
| --- | --- |
| Codex | 通过 codex.exe 检查用户配置里的 mcp_servers.localrdp。默认单独运行 Register.ps1 只注册 Codex。 |
| DSH | 在 DSH_HOME 或用户 .dsh 下的 cordis.patch.yml 追加一段有标记的 @deepseek-ai/dsh-mcp-client 配置。使用该用户层的配置档共享这条注册。 |
| Claude Code | 通过 claude.cmd 的 user 作用域注册，所有项目可见。 |
| 其他支持 MCP stdio 的客户端 | 使用导出目录的 mcp.json 作为参考。命令为本目录下 bin\LocalRdpMcp.exe 的绝对路径，参数为 --stdio。 |

`-All` 跳过缺少所需命令或未初始化的客户端，并分别报告错误。导出只生成片段，不写入客户端配置。已有的同名不同路径条目会被保护。切换目录前，先在旧目录移除原注册，保存工作、退出托盘，再从新目录注册和登录。移除注册不会退出已连接的子桌面或改变 Windows 设置。已启动的客户端可能要重启才能加载新路径。CLI 与桌面版使用不同用户目录时请分别检查 DSH_HOME。

## 调度与输入

控制权属于一个 MCP 进程。不同进程按申请顺序排队。同一客户端若让多个对话共用一个 MCP 进程，仍要避免它们同时操作。状态检查和复用连接不会抢占控制权。旧客户端首次观察或启动应用时会尝试自动申请，若其他客户端正在使用则返回错误。

1. `desktop_acquire` 可传 `waitMs`（0～10000）和 `ttlSeconds`（10～300，默认 90）。只有 `granted=true` 才能开始。排队时 `position` 从 1 开始，30 秒内再次调用此工具可保留位置。未获准时不会把输入排队后自动重放。
2. 每次有效操作会延长占用。客户端退出、主动释放或空闲超时会让出控制权。异常退出后在下次检查时回收。状态中的 `lease` 给出占用和排队信息，`canControl` 同时检查预览保护与占用情况。
3. 输入前用 `desktop_tree` 或 `desktop_observe` 获取新的 `frame`，每帧仅能使用一次，最长 120 秒。控制权失效后旧帧同时失效。焦点变化、超时或结果不确定时先重新观察，不要直接重复提交。
4. 结束时用 `desktop_release` 释放或取消排队。不要在普通任务结束时注销。

## 18 个工具

| 工具 | 用法 |
| --- | --- |
| desktop_status / desktop_start | 查询状态或复用已登录桌面。两者都不会发起新登录。 |
| desktop_acquire / desktop_release | 申请、续期、取消排队或释放控制权。 |
| desktop_launch | 用 app 启动 apps.json 清单内应用。内置 testpad、notepad、calculator、paint，实际以 status 返回为准。 |
| desktop_tree | 返回纯文本 JSON。默认读取前台，同一子会话中可传 window 指定可见窗口 ID。limit 为 1～200，默认 100。 |
| desktop_observe | 返回子桌面截图、窗口列表、焦点、鼠标和 frame。两种观察工具都支持 waitMs。 |
| desktop_focus | 传 frame 与 window。Windows 可能拒绝切换，重新检查前台后再输入。 |
| desktop_pointer | 传 frame、action、x、y。支持 click、double、right、move、drag、scroll。拖动需 endX/endY，滚动需非零 ticks。 |
| desktop_type / desktop_key | 传 frame 与 text 或 keys。先确认输入焦点。 |
| desktop_view | visible 控制只读预览。仅在本人要求时使用。 |
| desktop_stop | 传匹配的 sessionId 和 confirm=true 会注销整个共享子桌面。 |
| window_open / window_pick / window_observe / window_action / window_release | 保留的主桌面可见窗口工具。只在本人明确要求、没有后台托盘或子会话时使用，可能影响主桌面。 |

**纯文本模型**可先查 `windows`，再用 `desktop_tree` 传入目标窗口的 `window`。`tree.nodes` 返回父子关系、角色、可访问名称、焦点和屏幕边界。密码节点隐藏详情，不请求 ValuePattern 或 TextPattern。界面名称与窗口标题仍可能包含敏感信息。`focusOnly=true` 时该帧只允许尝试切换窗口。操作前重新查前台，控件可能被遮挡。跨进程控件、浏览器画布或无障碍支持有限的软件可能只返回部分内容。UIA 只读，不提供通过节点 ID 直接点击的接口。

**共享与隐私**。磁盘文件及部分账户设置共用，打开的应用是否自动刷新取决于应用本身，未保存的内容不会自动同步。不要同时编辑同一文件。应用可能是单实例，启动后请核对其所在桌面。关闭了剪贴板与驱动器重定向。截图和控件文本可随工具结果发送给使用的模型。只向可信客户端开放，不要在子桌面运行不可信程序。此工具不提供网络监听端口。

## 验证和构建

```powershell
# 协议及输入参数校验
.\tests\Test-Mcp.ps1
# 已登录桌面，三次只读连接
.\tests\Test-Reuse.ps1
# 获准后用于空闲子桌面。启动两张空白测试窗，读取控件后自动关闭，无键鼠输入
.\tests\Test-Mcp.ps1 -Tree
# 单独的离线副本中运行，需 Node.js，使用诊断进程验证排队
node .\tests\test-lease.cjs
```

`-PointerOnly` 会在子桌面移动一次指针，`-Live` 会点击和键入，只在明确允许的测试中使用。重新编译之前先退出托盘及 MCP 客户端。需要 Visual Studio 2022、MSVC x64、ATL、CMake、Windows SDK 和 Roslyn，执行 `.\Build.ps1`。更换图标时从 `assets\LocalRDP.png` 执行 `.\assets\Export-Icon.ps1` 生成 ICO 后重新构建。日志位于 `%LOCALAPPDATA%\LocalRDP`。

本项目基于 [LocalRDP 固定提交](https://github.com/charles-cty/LocalRDP/tree/eb555fc9a8a2c2b0afe44f7380470d26c66443c0)，保留 [上游 MIT 许可证](../vendor/LocalRDP/LICENSE)。使用 [Windows 子会话](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions) 和 [RunEx](https://learn.microsoft.com/en-us/windows/win32/api/taskschd/nf-taskschd-iregisteredtask-runex) 在同账户子会话内启动代理。无触发器的临时任务在握手后删除。预览停放和输入保护参考了 [Anode 的指针问题记录](https://github.com/skulitom/Anode/blob/main/bugreports/2026-09-18-viewer-moves-the-real-pointer.md)。详见[验证记录](verification.md)。
