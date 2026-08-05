# Manual test checklist for 0.4.1

1. Load `Zwcad.ControlMcp.Plugin.dll` with `NETLOAD` in each ZWCAD instance and run `ZWMCPSTATUS`.
2. Call `get_zwcad_context`. Verify each returned context has exactly `instance_id`, `document_id`, `document_path`, and `cad_version`.
3. If multiple contexts are returned, choose one with the user and use both identifiers in every following call.
4. Call `select_entities` with `selection_mode=preselection` after preselecting entities. Verify `selection_id`, `selection_path`, `summary`, `entities`, and `truncated`.
5. Call `capture` with `source=selection_id` and `dpi=300`. Verify the response contains MCP `image` content and no PDF resource.
6. Call `capture` with `source=window` and verify the user can define the window in ZWCAD.
7. Call `run_csharp` with a small read-only script and verify that it runs as a wrapped method body with `System.Numerics` available.
8. Call `run_lisp` with a read-only expression and verify its result.

Expected safety behavior:

- Missing `instance_id` or `document_id` is rejected by every tool except `get_zwcad_context`.
- A selection from another document is rejected rather than silently reused.
- `selection_id` is opaque and must be passed unchanged.
