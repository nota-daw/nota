# Pattern step edits · 045

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/045-pattern/spec.md) · [Plan](../slices/045-pattern/plan.md) · [Tasks](../slices/045-pattern/tasks.md)

The Pattern tab draws one clip as rows of steps. Its notes can change under the pointer: a take is
recorded, an undo runs, an agent edits the clip, pads come and go.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| The clip's notes, and whether another edit has changed them | PatternClip | PatternTests, PatternEditChecks |
| Edits of a step or a row, new notes on a silenced row, what un-solo puts back | PatternClip over PatternNoteEdits | PatternTests, PatternGridTests |
| Whether a reload ends a gesture, lets it go on, or rebuilds the rows | PatternView.Reload | PatternEditChecks |
| Which row a header edits | the row's pitch, PatternRowHeader | PatternEditChecks |
| Pointer, wheel, drawing | PatternLane | PatternEditChecks |
| Step sizes and detection, stored rows | StepResolution, ResolutionDetector, PatternRowStore | PatternGridTests |

PatternEditChecks (`--pattern-edits`) is a new route in the three build scripts. It drives the real
grid on an engine clip. PatternGridTests runs in the smoke test.

## Cases

1. **A resolution change preserves intended step timing.** All eight step sizes read the same notes and
   write nothing. A step painted on a 1/8T grid keeps its start and length on a 1/4 one. The page now
   keeps the beat it was picked at, so a coarser size no longer shows other bars.
2. **An empty slot disables edits to the former pattern.** A write goes through the window's check of the
   clip or slot, and closes the grid when it is gone. A clip that is removed, or a slot that no longer
   holds MIDI, now also drops the grid when the editors are checked, and leaves the floating window.

## Defects

17 of the first 37 cases failed on the base, not counting one that asked too much of Undo. Two more
fail in DetailSelectionChecks without the window's part of the fix.

- The grid did not read the clip during a gesture. The next step wrote the old notes back: recorded
  notes were lost, and an undo or an agent's edit was overwritten. When the button went up nothing
  read the clip either, so a take or a new length stayed unseen.
- Undo during a stroke was followed by writes that belonged to no undo step.
- After a recorded note landed, a stroke that first crossed an empty step took no undo step for what it
  cleared next. Undo then removed the recorded note too. Found in review.
- Wheel notches count as one undo step for 400 ms, also when another edit came in between. Undo then
  took that edit back too.
- A row name being typed was lost when the pads or the clip's length changed. It is now kept, as it is
  when the field loses focus.
- A name field closed without a change stored the note's or pad's own name as a custom one.
- A coarser step size could put other bars on screen.
- The floating window kept the grid of a removed clip, and the next floating window showed it again.
  Its writes went by clip index, which another clip may have by then.

## Behaviour to know

- A recorded note lets a gesture go on over the new notes. The next write takes its own undo step, so
  the first Undo does not take the recorded note away. Any other change ends the gesture.
- Undo of an edit made before a recorded note landed also takes that note back. This is how the engine's
  history treats every edit during recording, and it stays.
- A Session slot has no write without an undo step, so each step painted there is one of its own. This
  was so before, and stays.

## Timing

A 1300×520 grid over a 16-beat clip, 30 s warm-up and 60 s measured per run. Every 120 frames repeat 60
frames that paint a row and 60 that brush velocities. Base is package 044.

| Pair | Base p50/p95/p99, ms | Candidate p50/p95/p99, ms | p95 | Bytes base / candidate | Xruns |
|---|---|---|---:|---:|---:|
| stop 1 | 57.218/59.919/69.085 | 57.333/59.454/63.467 | -0.8% | 160767024 / 160646008 | 0 / 0 |
| stop 2 | 57.557/60.713/80.009 | 57.159/60.311/78.040 | -0.7% | 160824920 / 160644464 | 0 / 0 |
| stop 3 | 57.077/59.539/68.987 | 57.377/60.003/76.375 | +0.8% | 160776824 / 160670608 | 0 / 0 |
| play 1 | 65.912/76.902/84.405 | 67.883/83.612/112.452 | +8.7% | 347440592 / 347464368 | 0 / 0 |
| play 2 | 66.129/68.986/75.881 | 66.203/69.391/74.901 | +0.6% | 347489976 / 347372600 | 0 / 0 |
| play 3 | 66.502/78.954/86.178 | 66.002/68.355/71.743 | -13.4% | 347599664 / 347355032 | 0 / 0 |

No pair passes 10% and the allocations are level. The first version read the clip back from the engine
after each write. It allocated 18% more stopped and 8% more playing, and two of its six pairs were 17%
and 19% slower at p95. That read was removed, and the table shows the code after it. The two merges
from develop that followed do not touch the grid.

## Verification

Local Windows build on top of 044. 623 unit tests, the 29 headless routes of scripts/build-win.ps1,
now with --pattern-edits, and the localization check passed. The changed-file architecture check
reports 8 keys, 0 above candidate limits. The ceiling of PatternView falls from 653 to 597 lines. MainWindow falls from 8645 to 8641. The
full smoke run was not repeated locally, because it runs out of memory on this 8 GB machine. The pull
request's CI runs the platform builds with it, and the package merges only after they pass.

No file-format change. No new dependencies or native edits.
