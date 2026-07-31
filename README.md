# zwcad-control-mcp

`zwcad-control-mcp` 是一个面向本地、受信任工程自动化的 ZWCAD MCP
原型。它把 MCP 协议进程与 ZWCAD 进程内插件分离，通过当前 Windows
用户可访问的命名管道通信。

0.2.3 提供七个工具：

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
- MCP Server：.NET 8
- 构建 SDK：.NET SDK 10.0.302

插件统一以 ZWCAD 2024 SDK 作为最低 API 基线，发布一个 DLL 供
ZWCAD 2024–2026 使用。`ZwManaged.dll` 和 `ZwDatabaseMgd.dll` 没有强名称，
新版 ZWCAD 会提供同名托管程序集；插件代码只调用 2024 已存在的 API。
动态 C# 则由 MCP Server 根据当前运行的 ZWCAD 安装目录选择对应引用。
ZWCAD 2023 不在当前兼容承诺内。

## 构建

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
artifacts/server-0.2.3/zwcad-control-mcp.dll
artifacts/server-0.2.3/plugin/Zwcad.ControlMcp.Plugin.dll
```

## 在 ZWCAD 中加载

1. 启动 ZWCAD 并打开一个图纸。
2. 执行 `NETLOAD`。
3. 选择
   `artifacts\server-0.2.3\plugin\Zwcad.ControlMcp.Plugin.dll`。
4. 命令行应显示插件已启动及可清理的中间产物目录。
5. 执行 `ZWMCPSTATUS` 可查看监听状态和排队数量。

插件加载后会一直运行，直到 ZWCAD 关闭或插件终止。命名管道监听运行在后台，
不会占用命令行；真正的 CAD 操作只会在空闲时被调度。

选择视觉文件保存在
`%LOCALAPPDATA%\ZwcadControlMcp\captures`。该目录中的 PDF/PNG 均为可重新
生成的中间产物，可以在不再需要时清理。`selections` 目录保存持久选择上下文，
不属于中间产物，清理它会使已有 `selection_id` 丢失。

## 配置 MCP 客户端

参考 [examples/mcp-config.example.json](examples/mcp-config.example.json)，将
服务器路径改成绝对路径：

```json
{
  "mcpServers": {
    "zwcad-control": {
      "command": "dotnet",
      "args": [
        "C:\\work\\zwcad-control-mcp\\artifacts\\server-0.2.3\\zwcad-control-mcp.dll"
      ]
    }
  }
}
```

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

- `user_choice` / `objects`：标准 ZWCAD 选择流程；
- `window`：用户指定两个角点，窗口选择；
- `crossing`：用户指定两个角点，交叉窗口选择；
- `implied`：只读取预选实体；没有预选时立即返回失败，不会意外打开选择提示。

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

- 0.2.3 仍需在 ZWCAD 2026 完成多实例、多文档和 PNG/PDF 的
  GUI 冒烟测试。
- C# 超时只能停止 MCP 等待，不能安全中止已经进入 CAD 的代码。
- 每份不同的 C# 源码会生成一个新程序集；长时间大量运行会增加内存占用。
- `inspect_selection` 初版只序列化常见实体类型，其余实体仍返回公共属性和包围盒。
- PNG/PDF 依赖本机可用的 ZWCAD PDF PC5 设备；PNG 转换使用 MCP Server
  随附的 PDFium，打印窗口按当前视图方向转换到 DCS。
- 同一 ZWCAD 进程仍串行执行 CAD 命令，以遵守主线程和命令上下文约束。

更详细的线程和状态设计见
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)。
