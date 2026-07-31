# zwcad-control-mcp

`zwcad-control-mcp` 是一个面向本地、受信任工程自动化的 ZWCAD MCP
原型。它把 MCP 协议进程与 ZWCAD 进程内插件分离，通过当前 Windows
用户可访问的命名管道通信。

初版提供三个工具：

- `run_Csharp`：使用 Roslyn 编译 C# 方法体，并在 ZWCAD 命令上下文执行。
- `run_lisp`：通过 ZWCAD 原生 LISP 求值接口执行一个或多个表达式。
- `inspect_selection`：邀请工程师在 ZWCAD 中选择区域或实体，同时返回
  PNG 截图和结构化实体参数。

交互式函数是受支持的能力。后台监听器不会调用 CAD API；请求先进入队列，
等 ZWCAD 空闲后才进入正式命令上下文。代码调用 `GetSelection`、`ssget`、
`getpoint` 等函数时，工具异步等待工程师完成操作或按 Esc 取消。

## 目标环境与版本兼容

- Windows
- ZWCAD 2023、2024、2025、2026（插件必须针对对应主版本构建）
- ZWCAD 插件：.NET Framework 4.8
- MCP Server：.NET 8
- 构建 SDK：.NET SDK 10.0.302

ZWCAD 托管程序集的版本号随主版本变化，因此不承诺用同一份插件 DLL
跨主版本加载。构建脚本会探测本机已安装的 2023–2026 版本，并为每个版本
生成独立插件。本项目已使用本机 ZWCAD 2024 和 2026 SDK 完成编译验证；
2023 需要在安装了 ZWCAD 2023 的机器上执行同一构建脚本后验证。

## 构建

所有项目命令应从 PowerShell 7 运行：

```powershell
pwsh.exe -NoProfile -File .\scripts\build.ps1
```

指定其他 ZWCAD 安装目录：

```powershell
pwsh.exe -NoProfile -File .\scripts\build.ps1 `
  -ZwcadDir 'C:\Program Files\ZWSOFT\ZWCAD 2026'
```

为未安装在标准目录中的版本生成兼容插件：

```powershell
pwsh.exe -NoProfile -File .\scripts\build.ps1 `
  -ZwcadDir 'C:\Program Files\ZWSOFT\ZWCAD 2026' `
  -CompatibilityZwcadDirs @(
    'C:\Program Files\ZWSOFT\ZWCAD 2023',
    'C:\Program Files\ZWSOFT\ZWCAD 2024'
  )
```

构建成功后主要文件位于：

```text
artifacts/server-0.1.4/zwcad-control-mcp.dll
artifacts/server-0.1.4/plugin/Zwcad.ControlMcp.Plugin.dll
artifacts/server-0.1.4/plugin-2024/Zwcad.ControlMcp.Plugin.dll
artifacts/server-0.1.4/plugin-2026/Zwcad.ControlMcp.Plugin.dll
```

## 在 ZWCAD 中加载

1. 启动 ZWCAD 并打开一个图纸。
2. 执行 `NETLOAD`。
3. 选择与 ZWCAD 主版本一致的插件，例如
   `artifacts\server-0.1.4\plugin-2024\Zwcad.ControlMcp.Plugin.dll`。
4. 命令行应显示插件已启动。
5. 执行 `ZWMCPSTATUS` 可查看监听状态和排队数量。

插件加载后会一直运行，直到 ZWCAD 关闭或插件终止。命名管道监听运行在后台，
不会占用命令行；真正的 CAD 操作只会在空闲时被调度。

## 配置 MCP 客户端

参考 [examples/mcp-config.example.json](examples/mcp-config.example.json)，将
服务器路径改成绝对路径：

```json
{
  "mcpServers": {
    "zwcad-control": {
      "command": "dotnet",
      "args": [
        "C:\\work\\zwcad-control-mcp\\artifacts\\server-0.1.4\\zwcad-control-mcp.dll"
      ]
    }
  }
}
```

MCP Server 使用 stdio。标准输出只写 JSON-RPC 消息。

## 工具示例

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
LISP 求值入口执行，并返回 `ResultBuffer` 的结构化快照。

### inspect_selection

```json
{
  "prompt": "请选择需要 AI 理解的设备布置区域",
  "selection_mode": "user_choice",
  "screenshot": true,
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

返回结果包含：

- 一个 PNG 图像内容块；
- PNG 的本地后备路径和字节数，便于 MCP 客户端不显示图像块时再次读取；
- 选择数量、WCS 包围盒和图形单位；
- 实体句柄、DXF 类型、图层、颜色、线型、可见性；
- 常见直线、圆、圆弧、多段线、文字和块参照的几何参数。

截图优先使用实体包围盒映射到当前屏幕坐标的可见区域，因此不会临时缩放
或改变用户视口。屏幕截取不可用时回退到 `CapturePreviewImage`。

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

- 已在 ZWCAD 2026 完成 C#、LISP、绘图和实体检查端到端验证；ZWCAD 2024
  已完成针对其 SDK 的独立编译，仍需执行 GUI 端到端验证；2023 尚未实机验证。
- C# 超时只能停止 MCP 等待，不能安全中止已经进入 CAD 的代码。
- 每份不同的 C# 源码会生成一个新程序集；长时间大量运行会增加内存占用。
- `inspect_selection` 初版只序列化常见实体类型，其余实体仍返回公共属性和包围盒。
- 图像来自当前可见视口；完全位于屏幕外的几何会使用整视口预览回退。

更详细的线程和状态设计见
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)。
