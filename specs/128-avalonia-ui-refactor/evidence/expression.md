# 042 · Expression and controller editing

Base 4414d65d (041 on 040). Windows 10 Pro 19045 x64, 4 logical processors, 8 GB, .NET SDK
10.0.404, Release, disposable headless fixtures. Local runs use a native engine built from
7fa18370. The native changes merged since then are covered by CI only.

## SC-001 and SC-002 · cases and ownership

| Decision | Before | Owner |
|---|---|---|
| Which notes a stroke or an open menu edits after a reload | the indices they had at the press | HeldNotes |
| Which picked points still name what was picked | the lane | PickedPoints |
| Reading, drawing, splitting and stretching a note's curves | inside the view and its lane | ExpressionCurve |
| Dropping samples a line passes through | two copies | CurveThinning |
| Switch blocks and the stored form of a controller | inside the lane | ControllerBlocks |

- An edit reaches only the selected note or controller lane. ExpressionOwnerChecks drives the real
  Bend lane and the note menu on an engine clip. A stroke in a second controller lane writes only its
  controller, and one that is under way when the roll loads another clip writes nothing.
- Missing articulation data cannot overwrite existing expression. Choosing an articulation keeps the
  note's curve. A menu choice whose note is gone does nothing, and a note whose articulation left the
  map keeps its number until it is cleared.

## Defects, fixed in their own commit

The roll reloads its notes while a pointer is down or a menu is open: a recorded note lands, an undo
runs, an agent edits the clip. That renumbers the notes. On the unchanged code 16 of the new cases
failed:

- A stroke made with Draw, Line, Erase or Select went to the note that took the index. If the note
  was gone, another note got its curve.
- An articulation, mute or split picked from an open menu did the same.
- A stroke that lost the pointer went on with the next hover and was stored on the next release.
- A Bend stroke was stored in the lane switched to meanwhile.

The gesture and the menu now find their notes again by clip, Arrangement place and content. A note
that was changed meanwhile, its curve included, counts as gone, so an undo is not overwritten.

## Retained

Drawing, hit testing, pointer routing, the lane tabs, the controller picker, lane heights and folding
stay in the view. ControllerStroke, ExpressionStroke, BendRouting and BendLaneRange already had
their own tests. The controller lanes already ended a gesture when another clip was loaded.
ArticulationMapManager and ArticulationImportPreview address maps by id, not notes. A pitch drawn on
a note in the grid still ends when its index changes, as before.

One internal difference: thinning now compares in double precision for expression too. A sample
exactly at the tolerance can be kept or dropped differently, by less than the tolerance itself.

## Timing

A temporary harness, not committed, shows 128 notes and draws a Bend stroke of 27 moves, then a
Modulation stroke of the same length, with real pointer events. 30 s warm-up and 60 s measured,
30 frames a second requested, base and candidate alternating. Interval is the time from frame to
frame, p50/p95/p99 in ms. A frame takes about 50 ms on this machine, so neither version reaches 30
frames a second.

| Pair | Base | Candidate | p95 | Bytes base / candidate | Xruns |
|---|---|---|---:|---:|---:|
| stop 1 | 49.117/50.972/98.223 | 49.201/51.018/98.404 | +0.1% | 157712624 / 157269064 | 0 / 0 |
| stop 2 | 49.619/53.118/98.730 | 49.783/53.394/100.527 | +0.5% | 157721328 / 157216264 | 0 / 0 |
| stop 3 | 49.725/54.237/100.616 | 49.581/52.962/99.305 | -2.4% | 157657840 / 157192832 | 0 / 0 |
| play 1 | 49.869/53.789/100.827 | 49.051/50.824/98.454 | -5.5% | 157753752 / 157294192 | 0 / 0 |
| play 2 | 49.058/50.769/98.036 | 49.166/51.086/98.305 | +0.6% | 157657480 / 157261256 | 0 / 0 |
| play 3 | 49.059/50.730/98.314 | 49.063/50.833/98.005 | +0.2% | 157784456 / 157138944 | 0 / 0 |

No pair passes 10%, and allocations fall by about 0.3%.

The picked points moved to PickedPoints after this run. That code is read when a lane is drawn, but
nothing is picked during these strokes.

## Verification

Local Windows build on top of 041. 585 unit tests, the 28 headless routes of scripts/build-win.ps1
and the localization check passed. After PickedPoints moved out, the unit tests, the piano-roll
routes, --layout, --editor-regressions, --commands, --clip-shape and the default route passed again.
The changed-file architecture check reports 69 keys, 0 above candidate limits. The ceilings fall for
PianoRollView from 3056 to 2992 lines, ControllerLane from 643 to 550 and ExpressionLane from 612 to
609. The full smoke run was not repeated locally, because it runs out of memory on this 8 GB
machine. The pull request's CI runs the platform builds with it, and the package merges only after
they pass.

No file-format change. No new dependencies or native edits.

## Review follow-up

A recording that starts before the clip moves the clip's start, and all beats count from it. A curve
drawn meanwhile, in an expression or a controller lane, kept its old beats and shifted against the
note. The stroke, the shaped path and the start of a point move now shift with the clip. Five of the
six new cases in ExpressionOwnerChecks fail without the fix. The unit tests (586), the piano-roll
routes and --editor-regressions passed again on the final code. The timing was not repeated: the
change runs on a reload during a stroke, once per reload.

A recording's refresh also cleared the selection under a box around curve points, so the box picked
nothing when it was let go. The box now keeps its notes over a reload, and starts from its beat. Three
of its five new cases fail without the fix. The unit tests (586), the bend-draw, viewport, lanes and
follow routes and --editor-regressions passed again. The ExpressionLane ceiling is now 610.
