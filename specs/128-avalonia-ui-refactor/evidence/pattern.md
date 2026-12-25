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
