# Selection tools

## 0.3.5

Selection snapshots are JSON files identified by `selection_ref`.

`save_selection` supports two modes:

- `user_choice`: show a prompt and let the engineer select entities;
- `preselection`: save the entities already selected in ZWCAD without showing a new prompt.

`user_choice` remains the default. `preselection` is intended for the interaction where
the user selects entities first and then asks the AI to modify them.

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
