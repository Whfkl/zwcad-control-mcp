# Selection tools

## 0.3.2

Selection snapshots are JSON files identified by `selection_ref`.

`save_selection` uses `user_choice`: show a prompt and let the engineer select entities.
It deliberately does not consume ZWCAD's transient pre-existing selection, because a
preceding AI command can replace that selection before the tool runs.

Geometry and common entity properties are always captured in the JSON snapshot. `read_selection` only reads that JSON; it does not provide live-state or stale-entity handling in this version.

The saved reference is infrastructure shared by the execution tools:

```json
{
  "selection_ref": "sel_001"
}
```

Pass it directly to `run_Csharp`, `run_lisp`, or `capture`. The plugin resolves the handles at the point of use and injects the result into `Cad.Selection` or `*zwmcp-selection*`.

`capture` does not save a snapshot. Its `source` can be `selection_ref`, `user_choice`, `window`, or `crossing`; `include_pdf` and `include_png` select the returned visual outputs.

The C# tool description intentionally warns against background threads, timers, long-lived event handlers, and static state. Dynamically loaded script assemblies remain loaded until ZWCAD exits.
