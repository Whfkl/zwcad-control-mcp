# zwcad-control-mcp

面向 ZWCAD 的本地 MCP 控制服务，当前版本为 **0.4.0**。服务端通过标准输入输出提供 MCP JSON-RPC 接口，ZWCAD 插件在进程内执行 CAD 操作，二者通过本地命名管道通信。

## 当前工具

### `get_zwcad_context`

列出当前可用的 ZWCAD 实例和图纸上下文。返回字段为：

- `instance_id`
- `document_id`
- `document_path`
- `cad_version`

如果返回多个上下文，Agent 必须先向用户确认目标图纸。除本工具外，所有工具都必须传入确认后的 `instance_id` 和 `document_id`。

### `select_entities`

保存一个选择集并返回：

- `selection_id`：不透明标识符，后续原样传入其他工具；
- `selection_path`：完整选择集 JSON 文件路径；
- `entity_count`：选择集中的实体数量；
- `summary`：实体类型、图层和 WCS 范围摘要；
- `entities`：实体数量不超过 500 时返回实体详情；
- `truncated`：实体数量超过 500 时为 `true`。

支持两种模式：

- `user_choice`：提示用户在 ZWCAD 中选择实体；
- `preselection`：保存当前已经预选的实体。

### `run_csharp`

在指定活动图纸的 ZWCAD 命令上下文中编译并执行受信任的 C# 代码。`code` 是方法体，不是完整程序，服务端会将其包装为：

```csharp
public object Execute(ZwcadScriptContext Cad)
{
    // submitted code
}
```

代码默认导入 `System`、集合、LINQ、`System.Numerics`、线程库、ZWCAD API 和插件命名空间。可使用 `Cad.Document`、`Cad.Database`、`Cad.Editor`、`Cad.Selection`、`Cad.WriteLine(value)` 和取消检查方法。

代码同步运行在活动 ZWCAD 命令上下文中，不自动开启数据库事务。不要创建后台线程、定时器、长期事件处理器或持久静态状态。

### `run_lisp`

在指定活动图纸中执行一个或多个 ZWCAD LISP 表达式。代码会被包装在 `(progn ...)` 中；如果传入 `selection_id`，对应选择集会通过 `*zwmcp-selection*` 提供给 LISP。交互函数可能等待用户在 ZWCAD 中输入或选择。

### `capture`

根据以下来源生成 PNG：

- `source=selection_id`：捕获已保存选择集的范围；
- `source=window`：让用户在 ZWCAD 中指定矩形窗口。

PNG 以 MCP image content 直接返回，不返回 PDF，也不返回实体明细。`dpi` 范围为 72–600，默认值为 150。

## 安装与加载

1. 准备 ZWCAD 2024 或兼容版本，并确保安装 .NET Framework 4.8。
2. 将发布目录中的 `plugin/Zwcad.ControlMcp.Plugin.dll` 通过 ZWCAD `NETLOAD` 加载。
3. 在 ZWCAD 中执行 `ZWMCPSTATUS`，确认插件已启动。
4. 将 MCP Server 的可执行文件配置到 Agent 客户端。

发布目录需要保持完整，至少包含：

```text
server-0.4.0/
├─ zwcad-control-mcp.exe
├─ zwcad-control-mcp.json
└─ plugin/
   └─ Zwcad.ControlMcp.Plugin.dll
```

## Codex 配置

在 `%USERPROFILE%\.codex\config.toml` 中添加或更新：

```toml
[mcp_servers.zwcad_control_mcp]
enabled = true
startup_timeout_sec = 60
tool_timeout_sec = 900
command = 'C:\\Path\\To\\server-0.4.0\\zwcad-control-mcp.exe'
args = []
cwd = 'C:\\Path\\To\\server-0.4.0'

[mcp_servers.zwcad_control_mcp.env]
ZWCAD_DIR = 'C:\\Program Files\\ZWSOFT\\ZWCAD 2024'
```

修改配置后重启 Codex 或重新加载 MCP 服务。

其他 MCP 客户端可以参考 [`examples/mcp-config.example.json`](examples/mcp-config.example.json)。

## 从源码构建

所有命令使用 PowerShell 7：

```powershell
pwsh.exe -NoProfile -File .\scripts\build.ps1 `
  -Configuration Release `
  -ZwcadDir 'C:\Program Files\ZWSOFT\ZWCAD 2024'
```

构建会执行测试并生成：

```text
artifacts/server-0.4.0/zwcad-control-mcp.exe
artifacts/server-0.4.0/plugin/Zwcad.ControlMcp.Plugin.dll
```

仅运行测试：

```powershell
dotnet test
```

## 运行数据

默认运行数据位于服务端目录下的 `data` 子目录，可通过同目录的 `zwcad-control-mcp.json` 或 `ZWCAD_CONTROL_DATA_DIR` 环境变量调整。数据目录包括：

- `selections`：持久化选择集 JSON；
- `captures`：截图生成过程使用的文件；
- `instances`：插件实例登记；
- `logs`：插件运行日志。

选择集 JSON 可以由 Agent 根据 `selection_path` 自行读取。删除对应文件后，原 `selection_id` 将失效。

更多手工测试步骤见 [`docs/MANUAL-TEST.md`](docs/MANUAL-TEST.md)，选择和截图行为说明见 [`docs/SELECTION-TOOLS.md`](docs/SELECTION-TOOLS.md)。
