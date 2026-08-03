# zwcad-control-mcp

## 0.3.5 selection interface

本版本将选择集拆成基础设施：

- `save_selection`：通过 `user_choice` 交互选择，或通过 `preselection` 读取用户已在 ZWCAD 中选中的实体，并保存 JSON 快照；几何和常用属性始终保存。
- `read_selection`：只读取 JSON 快照，不刷新或重新查询 CAD。
- `run_Csharp`、`run_lisp`、`capture`：通过 `selection_ref` 使用已保存选择；插件在实际操作时负责解析实体。
- `capture`：支持 `selection_ref`、`user_choice`、`window`、`crossing`，可分别请求 PDF 和 PNG。

动态 C# 程序集会保留在 ZWCAD 进程的 AppDomain 中。工具描述已提示不要创建后台线程、计时器、长期事件处理器或静态状态；长时间大量执行 C# 后应适时重启 ZWCAD。

`zwcad-control-mcp` 是一个面向本地、受信任工程自动化的 ZWCAD MCP
原型。它把 MCP 协议进程与 ZWCAD 进程内插件分离，通过当前 Windows
用户可访问的命名管道通信。

0.3.0 提供七个工具：

- `list_zwcad_instances`：发现所有已加载插件的 ZWCAD 进程。
- `list_documents`：列出某实例内打开的 DWG 和活动文档。
- `list_selection_contexts`：列出持久化选择上下文。
- `get_selection_context`：按 `selection_id` 重新加载选择及可选 PNG/PDF。
- `run_Csharp`：使用 Roslyn 编译 C# 方法体，并在 ZWCAD 命令上下文执行。
- `run_lisp`：通过 ZWCAD 原生 LISP 求值接口执行一个或多个表达式。
- `inspect_selection`：创建或更新持久化选择，返回实体参数及可选原生打印视觉上下文。

交互式函数是受支持的能力。后台监听器不会调用 CAD API；请求先进入队列，
等 ZWCAD 空闲后才进入正式命令上下文。代码调用 `GetSelection`、`ssget`、
`getpoint` 等函数时，工具异步等待工程师完成操作或按 Esc 取消。

## 目标环境与版本兼容

- Windows
- ZWCAD 2024、2025、2026
- ZWCAD 插件：.NET Framework 4.8
- MCP Server：.NET Framework 4.8
- 构建 SDK：.NET SDK 10.0.302

插件统一以 ZWCAD 2024 SDK 作为最低 API 基线，发布一个 DLL 供
ZWCAD 2024–2026 使用。`ZwManaged.dll` 和 `ZwDatabaseMgd.dll` 没有强名称，
新版 ZWCAD 会提供同名托管程序集；插件代码只调用 2024 已存在的 API。
动态 C# 则由 MCP Server 根据当前运行的 ZWCAD 安装目录选择对应引用。
ZWCAD 2023 不在当前兼容承诺内。

## 从 GitHub Release 安装（推荐）

1. 从
   [GitHub Releases](https://github.com/Whfkl/zwcad-control-mcp/releases)
   下载 `zwcad-control-mcp-v0.3.0-win-x64.zip`。
2. 确认 Windows 已启用 .NET Framework 4.8；Server 不再依赖 .NET 8。
3. 把压缩包完整解压到长期固定目录，例如：

   ```text
   C:\Tools\zwcad-control-mcp-v0.3.0
   ```

   不要直接在压缩包内运行，也不要只复制 EXE、主 DLL 或插件 DLL；Server、
   PDFium、Roslyn 依赖和 `plugin` 子目录必须保持在同一发布目录中。
4. 启动 ZWCAD，打开图纸并执行 `NETLOAD`，选择：

   ```text
   C:\Tools\zwcad-control-mcp-v0.3.0\plugin\Zwcad.ControlMcp.Plugin.dll
   ```

5. 按下文“配置 MCP 客户端”设置发布版 EXE 的绝对路径，然后重启 MCP 客户端。
6. 在 ZWCAD 执行 `ZWMCPSTATUS`，再由客户端调用 `list_zwcad_instances`。
   两者均正常即表示部署完成。

升级版本时，先关闭所有 ZWCAD 和 MCP 客户端进程。建议把新版本解压到新的
版本目录并更新配置路径，不要覆盖正在运行的旧发布目录。

## 从源码构建

所有项目命令应从 PowerShell 7 运行：

```powershell
pwsh.exe -NoProfile -File .\scripts\build.ps1
```

指定其他 ZWCAD 安装目录：

```powershell
pwsh.exe -NoProfile -File .\scripts\build.ps1 `
  -ZwcadDir 'C:\Program Files\ZWSOFT\ZWCAD 2024'
```

构建成功后主要文件位于：

```text
artifacts/server-0.3.0/zwcad-control-mcp.exe
artifacts/server-0.3.0/plugin/Zwcad.ControlMcp.Plugin.dll
```

## 在 ZWCAD 中加载

1. 启动 ZWCAD 并打开一个图纸。
2. 执行 `NETLOAD`。
3. Release 用户选择解压目录下的
   `plugin\Zwcad.ControlMcp.Plugin.dll`；源码构建用户选择
   `artifacts\server-0.3.0\plugin\Zwcad.ControlMcp.Plugin.dll`。
4. 命令行应显示插件已启动、本地数据目录及清理边界。
5. 执行 `ZWMCPSTATUS` 可查看监听状态和排队数量。

插件加载后会一直运行，直到 ZWCAD 关闭或插件终止。命名管道监听运行在后台，
不会占用命令行；真正的 CAD 操作只会在空闲时被调度。

## 本地数据与清理

运行数据默认位于 Server 所在目录的 `data` 子目录，也可以通过同目录或
`plugin` 父目录的 `zwcad-control-mcp.json` 中的 `data_directory` 配置：

```text
zwcad-control-mcp-v0.3.0\
├─ zwcad-control-mcp.exe
├─ zwcad-control-mcp.json
├─ plugin\Zwcad.ControlMcp.Plugin.dll
└─ data\
   ├─ captures\
   ├─ instances\
   ├─ logs\
   └─ selections\
```

也可以使用 `ZWCAD_CONTROL_DATA_DIR` 环境变量指定绝对路径。路径支持中文，
相对路径以配置文件所在目录为基准：

```json
{
  "data_directory": "data"
}
```

数据目录包含：

- `captures`：选择集的 PDF/PNG，可重新生成，随时可按需清理；
- `logs\plugin.log`：插件诊断日志，可按需清理，下一次写日志时会自动重建；
- `selections`：持久选择上下文。可以清理，但清理后已有 `selection_id`
  永久失效，后续需要重新选择；
- `instances`：正在运行或异常退出后残留的实例登记。正常退出会自动删除活动
  登记；只能在所有 ZWCAD 进程关闭后清理，运行时删除会使该实例无法被 MCP
  Server 发现，直到重新加载插件或重启 ZWCAD。

建议清理前先关闭 ZWCAD。若只需要释放截图空间，仅删除 `captures` 即可。

## 配置 MCP 客户端

参考 [examples/mcp-config.example.json](examples/mcp-config.example.json)。
Release 用户推荐直接运行解压目录中的 EXE：

```json
{
  "mcpServers": {
    "zwcad-control": {
      "command": "C:\\Tools\\zwcad-control-mcp-v0.3.0\\zwcad-control-mcp.exe",
      "args": []
    }
  }
}
```

发布版直接运行 EXE，不需要 `dotnet` 命令。上面的路径是 Release 解压目录；
只有从源码构建时才应使用 `artifacts\server-0.3.0` 路径。

MCP Server 使用 stdio。标准输出只写 JSON-RPC 消息。

## 工具示例

### 实例、文档和选择上下文

当存在多个 ZWCAD 进程时，先调用 `list_zwcad_instances` 并在后续请求中传递
`instance_id`。再调用 `list_documents`，把返回的 `document_id` 固定到每次
修改或检查请求。活动图纸变化时，插件返回 `document_not_active`，不会把请求
静默执行到另一份 DWG。

`inspect_selection` 返回稳定的 `selection_id`。后续对话可通过
`list_selection_contexts` 找回它，或使用 `get_selection_context` 重新生成
实体快照和 PDF。保存的选择使用图纸指纹与实体 Handle 校验；已删除实体会出现在
`missing_handles` 中。

### run_Csharp

提交内容是 `IZwcadScript.Execute` 的方法体。可通过 `Cad` 访问当前文档：

```csharp
var selection = Cad.Editor.GetSelection();
if (selection.Status != PromptStatus.OK)
{
    return "cancelled";
}

Cad.WriteLine($"Selected {selection.Value.Count} entities.");
return selection.Value.Count;
```

常用对象：

```text
Cad.Document
Cad.Database
Cad.Editor
Cad.CancellationToken
Cad.Selection.SelectionId
Cad.Selection.ObjectIds
Cad.Selection.MissingHandles
Cad.WriteLine(...)
```

每次不同的 C# 提交都会生成并加载一个新程序集。程序集位于 ZWCAD 默认
AppDomain，不能逐个卸载：关闭图纸、重启 MCP Server 或重新 NETLOAD 都不能
释放它们；完整退出并重启 ZWCAD 才会回收相关程序集和内存。长时间大量调用
`run_Csharp` 时，应留意 ZWCAD 内存占用并在适当时机重启。

### run_lisp

```lisp
(setq selected (ssget))
(if selected
  (sslength selected)
  nil)
```

MCP Server 会把多条表达式包裹在一个 `progn` 中，通过 ZWCAD 原生
LISP 求值入口执行，并返回 `ResultBuffer` 的结构化快照。提供 `selection_id`
时，选择集会在 LISP 中暴露为 `*zwmcp-selection*`。

### inspect_selection

```json
{
  "instance_id": "zwcad_1234_...",
  "document_id": "doc_...",
  "selection_label": "设备布置区域",
  "prompt": "请选择需要 AI 理解的设备布置区域",
  "selection_mode": "user_choice",
  "include_png": true,
  "include_pdf": false,
  "include_geometry": true,
  "include_properties": true,
  "max_entities": 500,
  "user_interaction_timeout_ms": 600000
}
```

支持的选择方式：

- `user_choice`：标准 ZWCAD 选择流程；
- `preselection`：读取调用工具前用户已在 ZWCAD 中预选的实体；
- `window`：用户指定两个角点，窗口选择；
- `crossing`：用户指定两个角点，交叉窗口选择；

`include_png` 和 `include_pdf` 默认均为 `false`。多模态模型通常设置
`include_png: true`；纯文字模型可以保持关闭，只接收结构化实体信息。需要
矢量母版时再显式设置 `include_pdf: true`。

返回结果包含：

- 可选的 150 DPI PNG 图片；它由原生打印 PDF 栅格化而来，不是 MCP 重绘实体；
- 可选的 ZWCAD 原生单页矢量 PDF；
- PDF 本地路径、文件大小、PC5 设备、纸张和 DCS 打印窗口；
- `selection_id`、`document_id`、revision 与缺失 Handle；
- 保存 Handle 数、存活实体总数、返回数、省略数和明确的 `truncated`；
- 按 DXF 类型和图层统计的全部存活实体数量；
- WCS 包围盒和图形单位；
- 实体句柄、DXF 类型、图层、颜色、线型、可见性；
- 常见直线、圆、圆弧、多段线、文字和块参照的几何参数。

插件以选择实体的总包围盒自动生成矩形打印窗口，并增加 5% 边距。PDF 由
ZWCAD 的 PC5 打印设备按当前图层、线型、线宽、打印样式、文字、标注、填充、
块和遮挡关系生成，不是 MCP 自行重绘。打印使用 `ScaleToFit` 并自动选择横竖向，
不会临时缩放或改变用户视口。请求 PNG 时，MCP Server 使用 PDFium 将该母版
按 150 DPI 栅格化，并以 MCP `image/png` 内容直接返回给多模态模型。

## 环境变量

| 名称 | 作用 |
|---|---|
| `ZWCAD_DIR` | 包含 `ZwManaged.dll` 的 ZWCAD 安装目录 |
| `NET48_REFERENCE_DIR` | .NET Framework 4.8 引用程序集目录 |
| `ZWCAD_CONTROL_PLUGIN_PATH` | Roslyn 编译时使用的插件程序集绝对路径 |

0.1.4 起，`run_Csharp` 会先向已加载插件查询实际 ZWCAD 安装目录，再选择
匹配的 Roslyn 引用；通常不再需要配置 `ZWCAD_DIR`。

## 安全边界

`run_Csharp` 和 `run_lisp` 都属于在 ZWCAD 进程中执行受信任代码：

- C# 可以访问文件系统、网络、进程和全部 ZWCAD API；
- LISP 可以执行 CAD 命令、访问图形和调用 ActiveX；
- 运行中的任意代码无法被安全强制终止；
- 动态 C# 程序集加载后不能从默认 AppDomain 单独卸载。

因此初版只允许本机当前 Windows 用户连接命名管道，不提供 TCP 监听，也不应
暴露给不受信任的模型、网页或远程调用方。

## 当前限制

- 0.3.0 仍需在 ZWCAD 2026 完成多实例、多文档和 PNG/PDF 的
  GUI 冒烟测试。
- C# 超时只能停止 MCP 等待，不能安全中止已经进入 CAD 的代码。
- 每份不同的 C# 源码会生成一个新程序集；长时间大量运行会增加内存占用。
- `inspect_selection` 初版只序列化常见实体类型，其余实体仍返回公共属性和包围盒。
- PNG/PDF 依赖本机可用的 ZWCAD PDF PC5 设备；PNG 转换使用 MCP Server
  随附的 PDFium，打印窗口按当前视图方向转换到 DCS。
- 同一 ZWCAD 进程仍串行执行 CAD 命令，以遵守主线程和命令上下文约束。

更详细的线程和状态设计见
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)。
