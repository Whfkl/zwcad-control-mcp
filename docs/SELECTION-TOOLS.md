# Selection and capture tools (0.4.0)

## Context first

Call `get_zwcad_context` before any document operation. It returns the currently available pairs of ZWCAD instance and document:

```json
{
  "contexts": [
    {
      "instance_id": "zwcad_123_...",
      "document_id": "doc_...",
      "document_path": "C:\\work\\drawing.dwg",
      "cad_version": "2025"
    }
  ]
}
```

When more than one context is returned, ask the user which document is the target. Every subsequent tool call must include both identifiers.

## `select_entities`

`select_entities` creates a persistent selection snapshot. Use `selection_mode=user_choice` to let the user select entities, or `selection_mode=preselection` to save the entities already selected in ZWCAD.

The result contains `selection_id`, `selection_path`, `entity_count`, `summary`, `entities`, and `truncated`. The server returns entity details for at most 500 entities. When more entities exist, `truncated` is `true`; the JSON file remains the complete agent-readable snapshot.

Pass `selection_id` unchanged to `run_csharp`, `run_lisp`, or `capture`.

## `capture`

`capture` accepts `source=selection_id` or `source=window`, and returns a PNG as MCP image content in memory. It does not expose a PDF or entity details. `dpi` defaults to 150 and is limited to 72–600.
