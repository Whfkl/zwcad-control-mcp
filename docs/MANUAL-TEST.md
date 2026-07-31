# ZWCAD 手工集成测试

## 准备

1. 使用 `scripts/build.ps1` 生成 Release 产物。
2. 启动 ZWCAD 2026 并新建空白图纸。
3. 使用 `NETLOAD` 加载发布目录中的插件。
4. 执行 `ZWMCPSTATUS`，确认状态为“运行中”。
5. 从 MCP 客户端连接发布目录中的服务器。

## run_lisp

执行：

```lisp
(setq p (getpoint "\n请指定圆心: "))
(if p
  (progn
    (command "_.CIRCLE" p 100)
    p)
  nil)
```

预期：

- ZWCAD 请求用户指定圆心；
- 用户点选后创建半径 100 的圆；
- 工具返回 Point3d 类型结果；
- 按 Esc 时不应导致插件退出。

## run_Csharp

执行方法体：

```csharp
var result = Cad.Editor.GetSelection();
if (result.Status != PromptStatus.OK)
{
    return "cancelled";
}

Cad.WriteLine($"Selected: {result.Value.Count}");
return result.Value.Count;
```

预期：

- ZWCAD 进入标准选择流程；
- 完成选择后返回实体数量；
- 选择期间其他 MCP CAD 请求不会同时执行。

## inspect_selection

在图中创建直线、圆、多段线、文字和块参照，然后调用：

```json
{
  "prompt": "请选择测试区域",
  "selection_mode": "user_choice",
  "screenshot": true,
  "include_geometry": true,
  "include_properties": true
}
```

预期：

- 工具等待用户选择；
- 返回 PNG；
- `structuredContent.entity_count` 与选择数量一致；
- 实体包含句柄、类型、图层和包围盒；
- 当前视口缩放和中心不发生变化；
- 用户按 Esc 时返回 `cancelled_by_user`。

