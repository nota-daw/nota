# Follow selection without losing the active editor

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · 005 · [Program](../../spec.md) · [Design](plan.md) · [Tasks](tasks.md)

## User story 1 · P1

I want to select another clip without losing my current editor layout.

## Acceptance scenarios

1. Given docked Devices, when a filled Session slot is selected, then Devices stays visible and opening Clip shows the new slot.
2. Given docked Clip, when an empty Session slot is selected, then the previous editor is cleared and Pattern cannot edit the previous clip.
3. Given docked Pattern, when selection changes to an audio clip, then Clip opens for that audio clip.
4. Given a visible multi-clip editor, when track selection follows an existing multiple MIDI selection, then the editor keeps its selection and the usual track arming rule still runs.
5. Given a floating editor, when an unrelated track without a selected clip replaces its target, then the top pane clears and the device pane follows the new track.
6. Given docked Clip in Track mode, when another track has MIDI clips but no explicit selection or existing editor, then its first eligible MIDI clip opens.

## Functional requirements

- **FR-001** — Follow selection without losing the active editor. Give the affected decision one owner and verify it independently of rendering wherever it changes editing state.
- **FR-002** — Preserve existing editing behavior, UI labels, saved data, focus, engine boundaries and undo semantics. A confirmed defect requires a reproducer and its own fix commit with a regression test.

## Success criteria

- **SC-001** — Each of the 6 listed cases has an observed outcome, with evidence for the stated edge conditions. Record case IDs and the source revision.
- **SC-002** — Each affected decision has a recorded owner and independent verification. Existing behavior differences have an isolated, tested correction or are reverted.

Parent traceability only · FR-001, FR-006 / SC-001, SC-006. The local cases define this change. Other packages remain outside its acceptance scope.
