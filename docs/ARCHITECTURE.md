# 架构说明

## 进程边界

```text
MCP Client
    │ stdio / JSON-RPC
    ▼
Zwcad.ControlMcp.Server (.NET 8)
    ├─ MCP tool router
    ├─ Roslyn compiler
    └─ named-pipe client
             │ framed UTF-8 JSON
             ▼
Zwcad.ControlMcp.Plugin (.NET Framework 4.8)
    ├─ background pipe listener
    ├─ FIFO request queue
    ├─ idle dispatcher
    ├─ C# executor
    ├─ LISP executor
    └─ selection inspector
             │ command context only
             ▼
ZWCAD Document / Database / Editor
```

MCP Server 不引用正在运行的 CAD 对象。插件的管道线程也不调用 ZWCAD API。
所有 API 调用最终都经过主线程空闲事件和
`DocumentManager.ExecuteInCommandContextAsync`。

## 请求状态

```text
received
  → queued
  → waiting_for_cad_idle
  → running
  → awaiting_cad_user (optional)
  → capturing_context (inspect only)
  → completed | cancelled_by_user | runtime_error
```

插件使用一个 FIFO 队列和一个 `_dispatchPending` 原子标记，保证任意时刻只有
一个 MCP 请求进入 CAD 命令上下文。

当 C# 或 LISP 调用交互 API 时，执行线程停留在当前 ZWCAD 命令上下文，
等待用户选择、输入或取消。此时没有后台线程并发修改图形，其他 MCP 请求继续
留在队列中。

## IPC

命名管道名称：

```text
zwcad-control-mcp-v1
```

每个连接传输一个请求和一个响应：

```text
4-byte little-endian payload length
UTF-8 JSON payload
```

最大消息大小为 64 MiB，以容纳 Roslyn 程序集和 PNG。服务端管道 ACL 只授予
当前 Windows 用户读写和创建实例权限。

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
编译内存 DLL。插件收到字节后使用 `Assembly.Load` 加载并执行入口。

编译发生在 MCP 进程，不阻塞 ZWCAD GUI；入口执行发生在 CAD 命令上下文。

## LISP 执行

插件不模拟命令行输入。执行流程为：

1. 将源码包装为 `(progn ...)`；
2. `Application.Invoke` 调用 LISP `read`；
3. 将读取出的表达式传给 LISP `eval`；
4. 把返回的 `ResultBuffer` 转换为结构化值列表。

因此 `ssget`、`entsel`、`getpoint` 等交互函数会表现为正常 ZWCAD 交互。

## inspect_selection

选择完成后执行两条输出路径。

视觉路径：

1. 聚合全部选择实体的 WCS 包围盒；
2. 使用 `Editor.PointToScreen` 投影八个包围盒角点；
3. 在当前可见屏幕中增加边距并截取 PNG；
4. 截图失败时使用 `Document.CapturePreviewImage`。

语义路径：

1. 在只读事务中遍历选择集；
2. 聚合全部实体的范围；
3. 按 `max_entities` 限制详细序列化数量；
4. 输出公共属性和常见类型的几何参数。

MCP 返回同时包含 `ImageContent` 和 `structuredContent`，使多模态模型可以交叉
理解视觉布局与精确 CAD 参数。

