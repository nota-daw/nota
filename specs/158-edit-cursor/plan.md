# Implementation Plan: Edit cursor during playback

**Branch**: `feat/1560-edit-cursor` | **Date**: 2026-12-29 | **Spec**: [spec.md](spec.md)

## Summary

One small class owns the edit cursor: where it is, what a lane click does to it, and how it is
drawn. The edit commands ask it for their position instead of reading the playhead.

## Technical Context

**Language/Version**: C# / .NET 10, Avalonia. No engine or C ABI change

**Primary Dependencies**: no new ones

**Storage**: none; the cursor is not saved

**Audio-Thread Impact**: none. Placing the cursor sends nothing to the engine

**Testing**: `tests/Nota.ModularUiTest` (a new `--edit-cursor` check in the build scripts), smoke test, `tests/Nota.ArchitectureTests`

## What the code does today

- `_playheadBeats` is the position for `PasteClipboard`, `PasteAuto`, `SplitSelectedAtPlayhead` and the section commands. `PasteBouncedAsync` reads the transport itself.
- Four places handle a plain lane click (a clip, an empty lane, an automation lane, a selected automation range). Each moves the playhead only while stopped.
- Scrolling by hand during playback pauses Follow through `NoteManualScroll`. The next Play, P or the Follow key resumes it.
- The ruler draws an arrow when the playhead is out of view. The lane overlay and the footer lanes draw the playhead line.

## Approach

- **`ArrangementEditCursor`**: `Beat` (null when there is none), `At` (the cursor, else the playhead), `Click`, `Clear`, `Reveal`, and the drawing for the ruler, lanes and footer. It lives outside `ArrangementView`, which may not grow.
- **Click**: the four places call `Click`. Playing: place at the snapped beat and pause Follow through `NoteManualScroll`; Ctrl, Cmd and Shift clicks don't place. Stopped: remove the cursor and move the playhead as today.
- **Edits**: the commands of FR-007 take `At` once, when they start. The right-click menus keep passing the clicked beat.
- **Esc**: `EscapePressed` clears the cursor together with the selection, after a drag.
- **Reset**: loading or starting a project clears it.
- **Drawing**: ink (`TextPrimary`), dashed, solid on the row of the paste target; the flag and the out-of-view arrow in the ruler. It is part of the overlay that already repaints with the playhead, so the clips are not redrawn.
- **Names**: while there is a cursor, `edit.split` is titled "Split at edit cursor" in the menu and the palette. Status texts follow the same rule. `PaletteActions` takes the palette's command list out of `MainWindow` and rebuilds it when the cursor appears or goes.

## Risks

| Risk | Answer |
|---|---|
| A click handler is missed and still ignores clicks during playback | Window check clicks each of the four places while playing |
| Behaviour changes for those who don't use the cursor | Without a cursor `At` is the playhead; checked for split and paste |
| Large classes grow past their limits | New code in its own class; the click sites get shorter |

## Constitution Check

Issue #1560 exists; the mockup is agreed; no audio-thread, ABI or dependency change; verification
and docs are in the tasks. Pass.
