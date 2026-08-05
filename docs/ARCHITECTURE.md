# 架构说明

## 目标

0.3.0 将“当前 ZWCAD/当前图纸/刚刚选中的对象”全部改为显式上下文，并将
MCP Server 迁移到 .NET Framework 4.8：

```text
instance_id → document_id → selection_id
```

因此 MCP 客户端可以稳定地区分多个 ZWCAD 进程、同一进程中的多个 DWG，
并在后续多轮对话和多次工具调用中重新使用同一个选择集。

## 进程边界

```text
MCP Client
    │ stdio / JSON-RPC
    ▼
Zwcad.ControlMcp.Server (.NET Framework 4.8, Windows)
    ├─ MCP tool router
    ├─ ZWCAD instance discovery
    ├─ Roslyn compiler
    ├─ native PDF → PNG renderer
    └─ named-pipe client
             │ per-process pipe / framed UTF-8 JSON
             ▼
Zwcad.ControlMcp.Plugin (.NET Framework 4.8)
    ├─ background pipe listener
    ├─ FIFO request queue
    ├─ UI command dispatcher
    ├─ document registry
    ├─ persistent selection registry
    ├─ C# / LISP executor
    ├─ selection inspector
    └─ native PDF window plotter
             │ ZWCAD command context
             ▼
ZWCAD Document / Database / Editor
```

MCP Server 不引用正在运行的 CAD 对象，插件的管道线程也不调用 ZWCAD API。
请求先进入 FIFO 队列；ZWCAD 的原生 `Application.Idle` 事件确认 GUI 空闲后，
再通过隐藏命令 `ZWMCPDISPATCH` 投递到 ZWCAD 的命令流。
这样插件可长期后台运行，而所有数据库、编辑器和交互 API 都在合法的 GUI 命令
上下文中串行执行。

## 请求状态与 GUI 协作

```text
received
  → queued
  → waiting_for_cad_command_context
  → running
  → awaiting_cad_user (optional)
  → capturing_context (inspect only)
  → completed | cancelled_by_user | runtime_error
```

插件使用 FIFO 队列和原子调度标记，任意时刻只允许一个 MCP 请求进入 CAD。
如果 ZWCAD 正在执行用户命令，请求留在命令流中等待；插件不切换文档、不抢占
当前命令，也不在后台线程并发修改图形。

交互式 C#、LISP 和 inspect 在正常 ZWCAD 命令上下文中等待用户选择、点取或
输入。等待期间其余 MCP 请求继续排队。

## 多实例与 IPC

每个插件进程启动时向当前用户的本地应用数据目录写入一个短生命周期实例登记，
内容包含 `instance_id`、进程号、进程启动时间、CAD 版本、安装目录和管道名。
MCP Server 读取登记时会验证进程仍然存活，并忽略陈旧记录。

每个进程使用独立管道：

```text
zwcad-control-mcp-v4-<process-id>
```

每个连接传输一个请求和一个响应：

```text
4-byte little-endian payload length
UTF-8 JSON payload
```

最大消息大小为 64 MiB。管道只允许当前 Windows 用户访问。当仅运行一个已登记
实例时可省略 `instance_id`；存在多个实例时必须显式指定。

## 文档注册与路由

插件枚举当前进程的 `DocumentManager` 并返回 `document_id`、文件名、完整路径、
数据库指纹、保存状态和是否为活动文档。

已保存图纸的 ID 由数据库指纹稳定生成；未保存图纸只保证在当前 ZWCAD 会话中
稳定。执行工具可携带 `document_id`。初版不会为了 MCP 请求自动切换活动文档：
若目标文档不是活动文档，会返回 `document_not_active`，避免命令落入错误图纸。

## 持久选择上下文

`inspect_selection` 将选择结果保存为由句柄组成的记录，并返回 `selection_id`。
记录包含所属文档、标签、修订号和时间戳，保存在当前用户的本地应用数据目录。

后续调用可以：

- 用 `list_selection_contexts` 查找已保存选择；
- 用 `get_selection_context` 重新取得实体参数和原生 PDF；
- 把 `selection_id` 传给 `run_Csharp` 或 `run_lisp`；
- 再次调用 `inspect_selection` 更新同一个选择上下文，修订号随之增加。

插件每次使用时都将持久化句柄重新解析为当前数据库的 `ObjectId`。已删除或失效
的实体进入 `missing_handles`，不会误指向其他对象。

C# 通过 `Cad.Selection` 访问解析后的选择。LISP 中预置
`*zwmcp-selection*` 选择集。

## C# 执行

MCP Server 将提交代码包装为：

```csharp
public sealed class SubmittedScript : IZwcadScript
{
    public object Execute(ZwcadScriptContext Cad)
    {
        // submitted method body
        return null;
    }
}
```

Roslyn 使用 .NET Framework 4.8 引用程序集、目标 ZWCAD 程序集和插件程序集
编译内存 DLL。编译发生在 MCP 进程；插件收到字节后用 `Assembly.Load` 加载，
并在 CAD 命令上下文执行入口。

每次不同的 C# 提交都会生成带唯一名称的程序集，并加载到 ZWCAD 默认
AppDomain。程序集不能逐个卸载；关闭图纸、重启 MCP Server 或重新 NETLOAD
均不会释放它们，只有完整退出并重启 ZWCAD 进程才会回收这些程序集和内存。

## LISP 执行

插件将源码包装为 `(progn ...)`，先建立 `*zwmcp-selection*`，然后通过
ZWCAD 原生 `zcedEvaluateLisp` 执行并把 `ResultBuffer` 转为结构化返回值。
`ssget`、`entsel`、`getpoint` 等交互函数因此保持正常 ZWCAD 行为。

## inspect 与可选 PNG/PDF

语义路径在插件内的只读事务中完成，返回选择的 WCS 总包围盒、公共属性以及
直线、圆、圆弧和多段线等常见实体的几何参数。

视觉路径不重绘实体。插件聚合选择实体的 WCS 包围盒，将四个角点按当前视图
转换到 DCS，向四周增加 5% 边距并形成矩形 Window plot。

打印使用 ZWCAD 原生 `PlotSettings` / `PlotEngine`：

1. 优先选择 `ZWCAD PDF(High Quality Print).pc5`，其次选择
   `DWG to PDF.pc5` 或其他 PDF 设备；
2. 优先使用 A3 纸张，设置 `ScaleToFit`、居中和自动横竖向；
3. 无打印对话框地生成单页 PDF；
4. 不修改布局设置、不缩放当前视口，也不切换活动文档。

因此 PDF 保留 CAD 原生的文字、尺寸、块、填充、曲线、图层、打印样式、线宽、
遮挡顺序和代理对象显示。`include_png` 与 `include_pdf` 均为显式布尔参数且
默认关闭：

- `include_png: true` 时，插件生成原生 PDF 母版，MCP Server 使用 PDFium
  按 150 DPI 栅格化，并返回标准 MCP `image/png` 内容；
- `include_pdf: true` 时，同时把矢量 PDF 作为嵌入式资源返回；
- 两者均为 false 时不打印，适合纯文字模型。

实体扫描始终覆盖全部存活选择对象，并返回 `live_entity_count`、
`returned_entity_count`、`omitted_entity_count`、`truncated`、
`entity_counts_by_type` 与 `entity_counts_by_layer`。逐实体明细仍由
`max_entities` 限制，默认 500。

运行数据默认位于 Server 所在目录的 `data` 子目录。Server 和插件会从程序目录、
插件目录的父目录查找 `zwcad-control-mcp.json`，也可使用
`ZWCAD_CONTROL_DATA_DIR` 环境变量指定绝对路径。所有文件路径使用 Windows
Unicode API，支持中文目录：

- `captures` 保存可重新生成的 PDF/PNG，可按需清理；
- `logs\plugin.log` 是诊断日志，可按需清理并在下一次写入时自动重建；
- `selections` 保存持久选择上下文，可以清理，但已有 `selection_id` 会失效；
- `instances` 保存运行实例登记。正常退出时插件会删除自己的登记；残留文件可在
  所有 ZWCAD 进程关闭后清理，不能在插件仍运行时删除其活动登记。

插件每次 NETLOAD 后会在命令行提示数据根目录及上述清理边界。
# 0.4.1 tool surface

The public MCP surface is intentionally five tools:

- `get_zwcad_context` combines instance discovery and document listing;
- `select_entities` creates a persistent selection identified by opaque `selection_id`;
- `run_csharp` and `run_lisp` execute code in an explicitly identified active document;
- `capture` returns an in-memory PNG from a saved selection or a user-defined window.

Every operation after context discovery carries both `instance_id` and `document_id`, so an agent cannot silently act on a different open drawing. The selection JSON is persisted for agent-side reading; the MCP response includes entity details only when the selection has at most 500 entities, otherwise it returns `truncated=true`.
