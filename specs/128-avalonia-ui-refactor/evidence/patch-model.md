# The Patch editor's model · 068

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/068-patch-model/spec.md) · [Plan](../slices/068-patch-model/plan.md) · [Tasks](../slices/068-patch-model/tasks.md)

PatchModel holds the patch and decides. PatchEditor draws it, in 306 lines instead of 418.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| The patch, Undo, Redo and saving | PatchModel | PatchModelTests, ScriptsPanelChecks |
| A draft: looking at it, allowing or discarding it | PatchModel | PatchModelTests |
| Errors of each box, and where the last run stopped | PatchModel | PatchModelTests |
| The question before a run destroys something | ScriptQuestion | PatchModelTests |

## Results

Run on Windows on 2026-12-30, with develop at 2162f95e merged in.

| Check | Result |
|---|---|
| `--scripts-panel` on a real window, 6 new checks of the Patch editor | 26 passed |
| `--external-refresh` | 46 passed |
| `--device-patch` | 37 passed |
| `--scripting` | 622 passed. In two earlier runs the time limit for 20 beat listeners failed, as it does now and then without these changes |
| Unit tests, 6 new | 858 passed |
| Architecture baseline | 896 → 895 entries, none added. Package 067 closed the other 114 entries of this package |

Dragging a box from the browser with a pointer was not checked. The full smoke test was not run locally.
