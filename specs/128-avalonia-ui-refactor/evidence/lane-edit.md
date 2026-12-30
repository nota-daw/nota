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

## Matched performance runs

Temporary headless capture of 1e584e8a and of the change on top of it, never committed. 900
warm-up frames, then 1,800 measured frames with 30 undone trims of four linked clips and 30
cancelled take swipes. Work is the time of one frame on the UI thread. Frames take about 51 ms on
both revisions, so neither meets the 33 ms target in this fixture. No physical output was used.

| Run | Base work p50/p95/p99 ms | Candidate work p50/p95/p99 ms | p95 change | Bytes base / candidate | Xruns |
|---|---|---|---:|---|---|
| stop 1 | 50.865/54.616/84.833 | 50.816/54.792/84.586 | +0.3% | 399669840 / 399608504 | 0 / 0 |
| stop 2 | 51.135/55.179/82.735 | 51.138/54.603/82.578 | -1.0% | 399672464 / 399726176 | 0 / 0 |
| stop 3 | 50.817/54.684/84.574 | 51.214/54.727/86.813 | +0.1% | 399657720 / 399632640 | 0 / 0 |
| play 1 | 51.619/55.201/87.658 | 51.184/58.603/83.875 | +6.2% | 399640576 / 399723800 | 0 / 0 |
| play 2 | 51.477/63.124/110.181 | 51.658/62.782/99.311 | -0.5% | 399719200 / 399762720 | 0 / 0 |
| play 3 | 51.651/60.098/88.264 | 51.980/78.235/174.805 | +30.2% | 399750504 / 399766560 | 0 / 0 |
| play 4 | 51.568/58.662/90.385 | 51.703/63.520/94.268 | +8.3% | 399840000 / 401265856 | 0 / 0 |
| play 5 | 51.430/55.573/87.244 | 51.376/55.182/87.363 | -0.7% | 399642192 / 399628136 | 0 / 0 |

Play 3 rose by more than 10% in p95 and doubled p99, so two more playing pairs followed. The rise
did not repeat in either. The runs were checked for compiler work only, and other tests may have
overlapped play 3.

## Verification

Local Windows build of the branch merged with develop at c57edde1. 552 unit tests, the 28 headless
routes of scripts/build-win.ps1 and the localization check passed. The changed-file architecture
check reports 15 keys, 0 above candidate limits. The full smoke run was not repeated locally,
because it runs out of memory on this 8 GB machine. The pull request's CI runs the platform builds
with it, and the package merges only after they pass.

No user-visible or file-format change. No new dependencies or native edits.
