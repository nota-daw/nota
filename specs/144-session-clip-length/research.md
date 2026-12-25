# Research: Session clip length

## R1 · Is a slot-length change already undoable and saved?

- **Decision**: reuse `Session.SetSlotLength` as is.
- **Rationale**: `SessionOps::setSessionSlotLength` republishes the track through
  `EngineRuntime::republishWithTrack`, which calls `pushUndo()` first — one undo step per
  call. `ProjectService` saves `LengthBeats` per slot and restores it on load.
- **Alternatives**: a new engine command — unnecessary.

## R2 · How should the clip editor drag the end?

- **Decision**: reuse the ruler's edge-trim gesture (`RulerLane`, specs/125) with a new
  end-only hook, `CommitEndTrim`.
- **Rationale**: arrangement clips already get the grab zone, ↔ cursor, snap / Alt-free,
  Escape-cancel, live length read-out and one commit on release; a Session slot should feel
  the same. Setting `CommitBoundaryTrim` directly would also turn on `CanAutoExpand` (the
  "auto-expand MIDI clip" preference) for Session slots, a behaviour change outside the
  issues, and would offer a start edge a slot does not have.
- **Alternatives**: a handle in the roll's clip-end line — a second gesture for the same
  thing; rejected.

## R3 · How does the inspector take a typed length?

- **Decision**: the clip editor's `ClipBeatField` (drag / double-click to type,
  `BeatText.ParseDuration`) plus a ▾ chip for the presets.
- **Rationale**: same reading of text (bars.beats.16ths from 0, project meter) and the same
  gestures as the clip editor's Length field, so the two places agree.
- **Alternatives**: a "Custom…" item in the preset menu opening a prompt — one more dialog;
  a TextBox inside the flyout — no precedent in the inspector.

## R4 · What do Double / Halve do to notes?

- **Decision**: length only.
- **Rationale**: the issue asks for *Double length / Halve length*; the ×2 / ÷2 buttons of
  other DAWs change the loop only, and duplicating content is a separate command.
  `setSessionSlotLength` keeps the slot's notes, so halving does not delete notes past the
  new end — they come back when the length grows.

## R5 · Upper bound

- **Decision**: 256 bars, lower bound ¼ beat.
- **Rationale**: the clip editor's Length field already uses ¼ beat as its minimum; the
  take-length bound is 64 bars, and 256 leaves room above the new 64-bar preset while keeping
  a typo like `9999` out.

## R6 · #461: envelopes or hide?

- **Decision**: hide the switch on Session slots.
- **Rationale**: envelopes on Session slots need engine storage, playback and project format
  work — a feature of its own. The issue accepts hiding as the alternative; it removes a
  control that does nothing today.
