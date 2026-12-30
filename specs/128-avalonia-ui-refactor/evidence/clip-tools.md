# Clip editor tools and references · 046

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/046-clip-tools/spec.md) · [Plan](../slices/046-clip-tools/plan.md) · [Tasks](../slices/046-clip-tools/tasks.md)

The clip editor shares one tool state between its editors, and its panel works on the active clip. The
clip clipboard refers to a Session slot instead of copying it.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Which clip a cut or copied slot is, and when it is gone | SlotClipboard | ClipToolsTests, ClipToolChecks |
| Which view's clipboard a paste takes | ClipTransfer | ClipToolChecks |
| Primary, secondary and held tool | ToolState | ClipToolsTests, EditToolTests, ClipToolChecks |
| Which clip's envelope is shown, and of which kind | ClipEditorView | ClipToolChecks |
| Which clip a Generate tool works on | MidiToolsView | ClipToolChecks |
| When a drag of Start, Length or Loop ends | ClipBeatField | ClipToolChecks |
| Faint reference notes: selected clips that are not open | ClipEditorView.References | --midi-editor |
| Panel stacking, ruler labels, plug-in window keys | PanelSections, RulerLabels, EditorKeyCodes | ClipEditorTests, Milestone0602Tests |

ClipToolChecks (`--clip-tools`) is a new route in the three build scripts. The other files draw or hold
settings and stay as they were.

## Cases

1. **Switching tools retains the active clip.** Every tool, the secondary-tool key and both tabs leave the
   active clip and the notes as they were.
2. **Replacing a referenced clip clears the old target.** A slot that is deleted, or deleted and filled
   again, leaves nothing to paste. So does deleting its scene.

## Defects

19 of the first 37 cases failed on the base.

- The slot clipboard kept a track and a scene number. After a scene was inserted, moved or deleted, or
  another clip was put in the slot, a paste took that other clip, and a cut moved it. It also outlived
  the project. The reference now follows its clip, also when Undo or an agent moved the rows.
- Every reload of the clip built the envelope overlay again and set it back to Velocity. During a
  recording that happened on each refresh. The same clip now keeps its overlay, and another clip shows
  the kind that was picked.
- A Generate tool without a selection went on in the clip that had been active before.
- A drag of Start, Length or Loop wrote its value to the clip that had become active meanwhile, or over a
  value that another edit had set.

## Behaviour to know

- A result that is pending in Generate stays in its clip when another becomes active, and Apply keeps it,
  because it is what was heard. The next change of the tool drops it and runs in the active clip.
- An edit of a cut or copied slot before the paste is pasted with it, as before.
- If something other than the grid replaces the clip in a filled slot, with no empty slot in between, the
  clipboard takes it for an edit of the same clip.
- Not examined here: a recording refresh while a tool's result is pending in the recorded clip.

## Local results

Windows, Release, on top of package 045: 635 unit tests, the full headless run, every headless route of
`scripts/build-win.ps1` and `--localization` passed. `--clip-tools` runs 52 cases. The full smoke run
needs more memory than this machine has, so CI covers it. The plan asks for no timing here. During a
recording the envelope view is now read again instead of built again.

## Review follow-up

Five points came up in review. Four were defects of this change:

- With a copy of the clip in the same column, an edit or a deletion of the original made the clipboard
  take the copy. It now remembers what the whole column held, so only slots that changed can have
  moved, been edited or gone.
- When the Session clip on the clipboard was gone, the timeline pasted what had been copied there
  before it. Now it has nothing to paste.
- A copied slot pasted onto itself emptied the clipboard.
- A check in PatternEditChecks passed over an exception. It fails on one now.

ClipTransfer took the whole engine. It now takes the Session, track and mixer capabilities.

Later in review: after Undo of a scene move or a drag, the clipboard could take an identical clip instead of
its own. Among the rows that changed it now follows a clip only when there is no copy of it, and otherwise
has nothing to paste.

When something other than the grid deletes one of several identical clips, it cannot be told which one went.
The clipboard then has nothing to paste, so a cut never moves the copy that is left.
