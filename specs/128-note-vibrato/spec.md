# Natural note vibrato

Issue #1240

As a MIDI editor user, I can select solo notes and generate vibrato from the Notes inspector. Short notes stay straight. Sustained notes have a delayed onset, fade, and gently varied rate. I can pick pitch expression or a MIDI CC that a solo instrument uses for vibrato depth.

- Expose depth, nominal rate, onset and fade in the Inspector.
- Write editable expression to the note and preserve other expression dimensions.
- Protect authored bends and controller data. Use channel CC only for a monophonic active clip.
- Keep generated data through undo and project save using existing note/CC edits.

## LILT user scenarios and requirements

1. P1. Select a phrase and generate local LILT pitch. Sustained notes develop adjustable vibrato and deviations with attack and release. Retake vibrato or expression independently. Preserve authored bends and unselected notes.
2. P1. Draw pitch directly on notes. Moving, transposing, duplicating, splitting and stretching keep expression aligned. Undo and reopening preserve the audible result without inference.
3. P1. Choose MPE for simultaneous notes or a channel, bend range and optional continuous CC for a solo plug-in. Reject conflicting shared-channel selections. Save the route with the note.

## Success criteria and assumptions

Two overlapping MPE notes can bend independently. A retake changes only the chosen layer on selected notes. Failed inference changes zero notes. A conventional receiver gets centered 14-bit bend or a mapped bipolar CC and returns to neutral after release. The receiver must match the selected range and mapping. Model files are user supplied.

## Note duration and copies (#1240)

Shortening a generated note keeps the same vibrato rate and moves its fade and release
to the new end. Extending continues the oscillation. Duplicating creates a distinct
vibrato performance without changing the source, expression routing or the other takes.
A normal move keeps the original performance. Each gesture remains one undo step.

Every committed change to a generated note's length automatically retakes vibrato at
its chosen nominal frequency. Preserve the other seeds and recalculate envelopes.

## Live parameter editing

A user can remove and regenerate pitch on the same selected notes. An explicit generation
requests a fresh take. Adjusting a control previews the change on existing LILT notes
without rerolling seeds, replacing unrelated settings or accumulating pitch. One gesture
is one undoable edit.
