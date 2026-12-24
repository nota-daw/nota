# 041 · Track projection and viewport

Base 8a3d5550 (040 on 039). Windows 10 Pro 19045 x64, 4 logical processors, 8 GB, .NET SDK
10.0.404, Release, disposable headless fixtures. Local runs use a native engine built from
7fa18370. The native changes merged since then are covered by CI only.

## SC-001 and SC-002 · cases and ownership

| Decision | Before | Owner |
|---|---|---|
| Zoom, scroll and their limits, also on a tempo-mapped axis | two fields changed in seven places of the view | TimelineViewport |
| Which row is at a y, for tracks and for the footer | two tables, five loops | RowLayout |
| Group order, depth, folded rows and the tracks inside a group | one shared step and three walks | TrackOutline |
| Which clip of a run carries the name | a loop over the view models | ClipRuns |

- Zoom and scroll preserve selection and beat alignment. TimelineChecks zooms the real view about
  a beat, at one tempo and across a tempo change, and measures that beat on screen. It moves by
  less than 0.001 px. Zooming in and back restores the scroll, scrolling stops with the project's
  end at the right edge, and the selected clips stay selected with nothing to undo.
- A track removal invalidates old row mappings. RowLayout replaces its whole table. TimelineChecks
  folds and unfolds a group, then removes a track while a clip is held on the row below it. The old
  place of that row is empty, and the clip is not dropped on the row that took its place.

No defect was found. One internal difference: the Mixer's order used to stop 32 groups deep and the
arrangement's did not. Both now use the same walk without that stop. Parents form a tree, because a
track that belongs to a loop of groups is never reached from the top.

## Retained

Drawing, pointer routing, the tempo conversion and its live preview, row height storage and
animation, sections, imports, the snap chip and the fold state stay in the view. They hold no row
number or scroll of their own. GroupTrayLayout already had its own tests.

## Timing

A temporary harness, not committed, runs four groups of four tracks with eight clips each. Every 60
frames it scrolls for 20, zooms for 20 and folds and unfolds two groups. 30 s warm-up and 60 s
measured, 30 frames a second requested, base and candidate alternating. Interval is the time from
frame to frame, p50/p95/p99 in ms. A frame takes about 52 ms on this machine, so neither version
reaches 30 frames a second.

| Pair | Base | Candidate | p95 | Bytes base / candidate | Xruns |
|---|---|---|---:|---:|---:|
| stop 1 | 52.641/60.447/88.527 | 52.401/60.973/87.225 | +0.9% | 704191880 / 704432040 | 0 / 0 |
| stop 2 | 52.261/60.261/87.581 | 52.233/61.128/87.150 | +1.4% | 704075464 / 704720280 | 0 / 0 |
| stop 3 | 52.298/60.860/85.935 | 52.528/60.581/88.424 | -0.5% | 704004320 / 704482992 | 0 / 0 |
| play 1 | 52.439/60.291/87.012 | 52.431/60.660/86.814 | +0.6% | 704090496 / 704622144 | 0 / 0 |
| play 2 | 52.444/60.356/87.562 | 52.651/60.802/88.795 | +0.7% | 704159152 / 704576096 | 0 / 0 |
| play 3 | 52.682/59.896/87.567 | 52.472/59.985/86.024 | +0.1% | 704102616 / 704519600 | 0 / 0 |

No pair passes 10%, and allocations rise by about 0.1%.

## Verification

Local Windows build on top of 040, merged with develop at 780e98d0. 574 unit tests, the 28 headless
routes of scripts/build-win.ps1 and the localization check passed. The changed-file architecture
check reports 9 keys, 0 above candidate limits, and the ceiling of ArrangementView falls from 6511
to 6388 lines. The full smoke run was not repeated locally, because it runs out of memory on this
8 GB machine. The pull request's CI runs the platform builds with it, and the package merges only
after they pass.

No user-visible or file-format change. No new dependencies or native edits.
