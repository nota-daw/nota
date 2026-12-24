# 039 · Reversible clip edits and takes

Base 1e584e8a. Windows 10 Pro 19045 x64, 4 logical processors, 8 GB, .NET SDK 10.0.404,
Release, disposable headless fixtures. Local runs use a native engine built from 7fa18370.
The native changes merged since then are covered by CI only.

## SC-001 and SC-002 · cases and ownership

| Decision | Before | Owner now |
|---|---|---|
| Edges of each trimmed clip and the order they commit in | TrimTarget and ClipResize, each with its own copy | ClipTrim |
| Range of a take swipe, and whether it was only a click | three fields of LaneControl | TakeSwipe |
| Which selected clips were picked, came from a Link or were picked alone | three sets of ArrangementView, cleared separately | ClipSelection |

- G1 · Trim preview equals commit and one Undo restores linked edits. LaneEditTests checks both
  edges, the minimum length and the commit order. LaneEditChecks drags a linked trim in the real
  view, compares the preview with the stored clips and undoes once, also with the partner on a
  folded group's hidden row.
- G2 · Focus loss cancels an active take gesture. LaneEditTests checks clicks, empty ranges and
  cancelled swipes. LaneEditChecks records two takes, loses focus during a swipe, releases and
  finds the comp unchanged with nothing to undo. A finished swipe comps its own take, and one
  Undo restores the comp.

LaneEditChecks also covers arrow-key nudges with a partner, a clip picked alone, the marquee and
an audio clip dropped on a sampler. No behavior difference was found and no defect was confirmed.

Retained in the view: pointer routing, drawing, the group move, row hierarchy, take view models,
StereoWaveforms and ClipTitleBand. They draw or route and hold no edit decision of this package.

## Existing tests

| Case | Decision | Now |
|---|---|---|
| --arrangement-trim-preview scenario inline in Nota.ModularUiTest/Program.cs | moved, same switch | LaneEditChecks |
| LoopResizeTests, ArrangementMovesTests, ClipShapeChecks | kept | unchanged |

ArrangementView size fell from 6554 to 6511 and its LaneControl from 2200 to 2186.
