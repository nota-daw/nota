# 040 · Stable automation targets

Base 7ae38265 (039 on c57edde1). Windows 10 Pro 19045 x64, 4 logical processors, 8 GB, .NET SDK
10.0.404, Release, disposable headless fixtures. Local runs use a native engine built from
7fa18370. The native changes merged since then are covered by CI only.

## SC-001 and SC-002 · cases and ownership

LaneHold owns which lane a gesture was pressed on and whether it has written yet. Point drags,
curve bends and range moves all ask it before they write. Before, only the range move remembered
its lane, in a field of its own, and the first-write flag sat in AutoEditor.

- A point edit changes only the selected lane. AutomationLaneChecks drags a point and bends a
  curve in the real view with a second track's lane shown. Only the pressed lane changes, and one
  undo restores it.
- Changing tracks mid-gesture cannot retarget the old edit. The same checks select another track,
  switch the row to another parameter before the first move and during the drag, and let two
  devices trade places. EnvelopeEditingChecks keeps the case for range moves (#264).

## Defect

At 7ae38265 a point drag or a curve bend went on after its row had switched to another lane. It
added a lane for the new parameter and left two undo steps. After two devices traded places, the
release added a third lane for the wrong device. The five new cases fail on the base and pass with
the fix. The gesture now ends when its lane is no longer shown. What it wrote stays, as a range
move already did.

The review found one more path: a point that is only held, never moved, still wrote on release
through the replaced row after the devices traded places. Its case failed before the correction and
passes now. The release asks the track's current row. It does not ask for the same row, because a
point just added by a double-click must survive a rebuild of the rows. That has a case too.

A second review finding: a Tempo drag holds the time axis at its old map, and only a release or a
cancel in the footer let it go. A drag that ended early and was released elsewhere left clips and
ruler on the old tempo. A moved Tempo range did the same. Both failed in AutomationLaneChecks, and
the axis is now let go wherever an edit ends.

## Retained

Lane lookup and target menus in ArrangementView.Automation, the automation markers, menus and
navigation were already covered by AutomationDiscoverabilityChecks. The controller bank marks, send
row, tempo field, meter grid drawing and SingleRun hold no lane target of a gesture.

## Timing

A temporary harness, not committed, redraws the arrangement with four automated tracks while a
point is dragged for 40 of every 60 frames and each drag is undone. 30 s warm-up and 60 s measured,
30 frames a second requested, base and candidate alternating. Interval is the time from frame to
frame, p50/p95/p99 in ms. A frame takes about 59 ms on this machine, so neither version reaches
30 frames a second. Bytes are allocated on the UI thread.

| Pair | Base | Candidate | p95 | Bytes base / candidate | Xruns |
|---|---|---|---:|---:|---:|
| stop 1 | 58.479/61.619/67.499 | 59.399/70.137/73.963 | +13.8% | 235220224 / 235277040 | 0 / 0 |
| stop 2 | 59.640/71.403/74.775 | 59.195/69.883/75.239 | -2.1% | 235249512 / 235165024 | 0 / 0 |
| stop 3 | 58.899/68.945/72.444 | 59.281/68.680/74.045 | -0.4% | 235243880 / 235187944 | 0 / 0 |
| play 1 | 58.996/61.620/68.898 | 58.466/61.130/67.579 | -0.8% | 235223704 / 235187144 | 0 / 0 |
| play 2 | 59.011/61.825/68.401 | 58.575/67.345/70.000 | +8.9% | 235080200 / 235169392 | 0 / 0 |
| play 3 | 59.411/69.838/73.779 | 59.655/71.097/75.541 | +1.8% | 235280360 / 235250976 | 0 / 0 |

One stopped pair of three passes 10%, no playing pair does, and the p95 of either version falls
near 61 or near 70 ms from run to run. That is noise by the protocol. A first run of stop 1 was
set aside because a compiler was working beside it: base 64.721/140.239/258.736, candidate
60.695/75.137/100.883.

## Verification

Local Windows build on top of 039 merged with develop at fa362fa8, before the review correction. 564
unit tests, the 28 headless routes of scripts/build-win.ps1 and the localization check passed. After
it: 564 unit tests and the two routes that edit envelopes. The changed-file architecture
check reports 2 keys, 0 above candidate limits, and no ceiling could be lowered. The full smoke run
was not repeated locally, because it runs out of memory on this 8 GB machine. The pull request's CI
runs the platform builds with it, and the package merges only after they pass.

The fix is user-visible and has a changelog entry. No file-format change, new dependencies or
native edits. The user documentation does not describe the old behavior.
