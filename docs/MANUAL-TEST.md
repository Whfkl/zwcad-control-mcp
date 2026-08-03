# ZWCAD 2024 手工集成测试

## 准备

1. 使用 `scripts/build.ps1` 生成 Release 产物。
2. 启动 ZWCAD 2024，并至少打开一张测试图纸。
3. 使用 `NETLOAD` 加载
   `artifacts\server-0.3.5\plugin\Zwcad.ControlMcp.Plugin.dll`。
4. 执行 `ZWMCPSTATUS`，确认状态为“运行中”。
5. NETLOAD 后应显示 Server 目录下的 `data` 本地数据目录，并说明：
   `captures` 和 `logs\plugin.log` 可按需清理；清理 `selections` 会删除保存的
   `selection_id`；`instances` 仅应在所有 ZWCAD 进程关闭后清理。
6. 将 Codex MCP 配置指向 `artifacts\server-0.3.5\zwcad-control-mcp.exe`，
   然后重启 Codex。

## 实例与文档路由

1. 调用 `list_zwcad_instances`，应返回当前 ZWCAD 进程的 `instance_id`。
2. 调用 `list_documents`，应返回每张已打开 DWG 的 `document_id`，且只有一张
   标记为活动文档。
3. 同时打开第二张 DWG，再次调用应保留第一张图的 ID，并新增第二张。
4. 对活动文档调用执行工具应成功；显式传入非活动文档 ID 应返回
   `document_not_active`，且不能在错误图纸中创建实体。
5. 如同时启动第二个 ZWCAD 进程，`list_zwcad_instances` 应返回两个实例；
   省略 `instance_id` 的 CAD 工具应要求显式选择实例。

## inspect 与选择集持久化

在图中创建直线、圆、多段线、文字和块参照，调用：

```json
{
  "instance_id": "<instance_id>",
  "document_id": "<document_id>",
  "prompt": "请选择测试区域",
  "selection_mode": "user_choice",
  "selection_label": "测试区域 A",
  "include_png": true,
  "include_pdf": false,
  "include_geometry": true,
  "include_properties": true,
  "user_interaction_timeout_ms": 60000
}
```

### 预选集模式

先在 ZWCAD 中预选实体，再调用 `save_selection`，只将 `selection_mode`
改为 `preselection`。工具应保存当前预选实体而不再次弹出选择提示，并返回可传给
`run_Csharp`、`run_lisp` 或 `capture` 的 `selection_ref`。没有预选实体时应返回
`selection_failed`。

预期：

- ZWCAD 等待用户正常框选或点选，Codex 不抢占其他 GUI 命令；
- 返回 `selection_id`、`document_id`、`revision: 1` 和实体参数；
- `live_entity_count` 等于全部存活实体数；
- `entity_counts_by_type`、`entity_counts_by_layer` 的值分别合计为
  `live_entity_count`；
- 实体不超过 500 时，`truncated: false` 且 `omitted_entity_count: 0`；
- 实体超过 500 时，`returned_entity_count: 500`、
  `omitted_entity_count` 为其余数量且 `truncated: true`；
- MCP content 返回一个由 ZWCAD 原生 PDF 栅格化的 `image/png`；
- 结构化结果包含 PNG 路径、大小、约 `2480×1753` 的像素尺寸和 150 DPI；
- `pdf_generated: true`，PDF 路径存在、以 `%PDF` 开头且文件大小大于零；
- `pdf_device`、`pdf_media` 和四值 `pdf_window_dcs` 有效；
- PNG 包含选区矩形内实际可打印的文字、标注、填充、块和线型；
- 因 `include_pdf: false`，MCP content 中不存在 PDF 资源；
- 当前视口缩放、中心和布局打印设置不发生变化；
- 用户按 Esc 时返回 `cancelled_by_user`；
- 超时会取消选择提示，GUI 与后续 MCP 请求仍可继续使用。

随后：

1. 调用 `list_selection_contexts`，应找到“测试区域 A”。
2. 调用 `get_selection_context(selection_id=..., include_png=true)`，应在不要求
   重新选择的情况下返回相同实体和新生成的 PNG。
3. 再次调用 `inspect_selection`，传入同一个 `selection_id` 并选择不同对象；
   应保留 ID，`revision` 增加为 2。
4. 删除其中一个实体后调用 `get_selection_context`，该句柄应出现在
   `missing_handles`。
5. 重启 Codex 后再次查询，选择上下文仍应存在；已保存 DWG 在重启 ZWCAD 后
   也应可按数据库指纹重新关联。

## run_Csharp

将上一步的 `selection_id` 与 `document_id` 一并传入，执行方法体：

```csharp
Cad.WriteLine($"Saved selection: {Cad.Selection.Count}");
return new
{
    Cad.Selection.SelectionId,
    Cad.Selection.Count,
    Cad.Selection.MissingHandles
};
```

预期返回保存的选择 ID、有效实体数量和缺失句柄。也可执行交互代码：

```csharp
var result = Cad.Editor.GetSelection();
return result.Status == PromptStatus.OK
    ? result.Value.Count
    : 0;
```

## run_lisp

将 `selection_id` 与 `document_id` 一并传入：

```lisp
(list (sslength *zwmcp-selection*) (getvar "DWGNAME"))
```

预期 `sslength` 与当前仍有效的保存实体数一致。再测试交互：

```lisp
(setq p (getpoint "\n请指定圆心: "))
(if p
  (progn
    (command "_.CIRCLE" p 100)
    p)
  nil)
```

用户点选后应创建圆；按 Esc 不应导致插件退出，后续 MCP 请求仍能执行。
