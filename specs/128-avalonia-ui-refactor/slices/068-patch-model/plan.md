# Plan · Edit tool patches through a presentation model

**Prerequisite**: [package 067](../067-script-panel/spec.md). It moved the script types and closed the 114 dependency entries of this package. The branches of `PatchEditor.Show` are left.

## Approach

| Part | From | To |
|---|---|---|
| The patch, Undo and Redo, saving, the draft, the last run | PatchEditor | `PatchModel` in `Nota.Presentation/Scripts` |
| Errors of each box and the message under the board | `PatchEditor.Show` | `PatchModel.Check` |
| The question before a run destroys something | ScriptsModel and PatchEditor | `ScriptQuestion` |

The board, the box browser and dragging stay in the window.

## Checks

PatchModelTests (new), the Patch editor's window in ScriptsPanelChecks (new checks), the scripting part of the smoke test, unit tests and the architecture check. No native, audio-thread or ABI edits.
