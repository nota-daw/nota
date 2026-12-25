# Session launch state and grid · 047

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/047-session/spec.md) · [Plan](../slices/047-session/plan.md) · [Tasks](../slices/047-session/tasks.md)

What a key or a pointer button holds down in the Session is kept apart from the cells that draw it. The
grid may be built again, folded or have its rows moved while the button is down.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Which clips a held key or button releases, also after rows moved | HeldLaunches | SessionTests, SessionGridChecks |
| What a launch key does with a slot | SessionLaunchKey | CommandsChecks |
| When a clip or scene drag ends | SlotCell, SceneCell | SessionGridChecks |
| Which slot is selected and which clip is open | SessionView selection, SelectionCoordinator | SessionGridChecks, `--detail-selection` |
| Key-binding listener per shown view | SessionView | SessionGridChecks |

SessionGridChecks (`--session-grid`) is a new route in the three build scripts.

## Cases

1. **Launching and selecting a slot update distinct state once.** A click on the launch button launches
   and does not open another clip. A click on the body selects once. An empty slot does neither twice.
2. **Empty slots and repeated detach do not duplicate polling.** Three detaches leave one key-binding
   listener, and polling with nothing selected raises nothing. D1 and D2 pass in `--detail-selection`.

## Defects

- **A held Gate or Repeat clip kept playing.** Each cell held its own press. When the grid was built
  again, the slot edited, a scene inserted or the view hidden during the press, the cell was gone and
  nothing released the clip. The view now takes the pointer, and HeldLaunches follows the rows.
- **The drop target stayed lit.** A clip or scene drag that lost its cell never ended. It now ends when
  the pointer is taken away, and nothing is moved.
- **A group's launch button never released Gate clips.** Return on the same cell did. Both now do.

## Behaviour to know

- A scene's launch button still does not release its clips when it goes up, and neither does Return on a
  scene, as before.
- Deleting the scene of a held clip leaves the release without a target, so the scene that takes its
  place is not touched.

## Timing

A temporary harness, not committed, shows a grid of 8 tracks and 8 scenes with 56 clips of 32 notes. It
clicks a cell every 10 frames, the launch buttons while playing and the clip bodies while stopped, and
builds the grid again every 60 frames. 30 s warm-up and 60 s measured, base and candidate alternating.
Interval is the time from frame to frame, p50/p95/p99 in ms.

| Pair | Base | Candidate | p95 | Bytes base / candidate | Xruns |
|---|---|---|---:|---:|---:|
| stop 1 | 53.477/87.250/104.826 | 53.409/87.583/106.758 | +0.4% | 1175218936 / 1175176712 | 0 / 0 |
| stop 2 | 53.436/87.659/105.257 | 53.418/87.062/103.507 | -0.7% | 1174871160 / 1174828400 | 0 / 0 |
| stop 3 | 53.396/86.607/104.793 | 53.452/87.557/105.238 | +1.1% | 1174876616 / 1174591280 | 0 / 0 |
| play 1 | 61.211/70.638/108.124 | 61.358/71.758/107.524 | +1.6% | 506357744 / 516839480 | 0 / 0 |
| play 2 | 61.739/71.552/112.341 | 61.189/71.424/106.829 | -0.2% | 506303048 / 517076064 | 0 / 0 |
| play 3 | 60.994/70.521/107.071 | 61.487/71.686/109.006 | +1.7% | 506005920 / 516876384 | 0 / 0 |

No pair passes 10%. While playing, allocations rise by 2.1%, because the grid is repainted when a
launch button goes up. Every run counted the same 270 launches or selections.

## Verification

Local Windows build on top of 046: 666 unit tests, every headless route of `scripts/build-win.ps1` and
`--localization` passed, and `--session-grid` runs 23 cases. The changed-file architecture check reports
0 above candidate limits. The full smoke run was not repeated locally, because it runs out of memory on
this 8 GB machine. CI covers it.

No file-format change. No new dependencies or native edits.

## Review follow-up

macOS can take the pointer away just before the button-up. The clip and scene drags ended at once, so the
release landed nothing. They now wait for the next dispatcher pass. Two new cases in `--session-grid`, 23 in
all, replay that order by raising the events. It was not tried on a Mac. The timing above was taken before
this change, which does not run while a frame is drawn.
