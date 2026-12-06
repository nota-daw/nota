# Research: Pattern step sequencer for every MIDI track

## R1 — Where row metadata lives

- **Decision**: In a new bundle sidecar, `pattern-rows.json`. It is keyed by track **index**, like `track-view.json` (`ArrangementView.Sizing.cs`). In the session it is held by track **id**. It is saved and loaded from `MainWindow.Files.cs` next to the other sidecars.
- **Rationale**: Row names, row pitches and resolutions are view settings, so they need no engine state and no change to the C ABI (constitution II). The sidecar pattern already exists, is versioned, and never fails a save. Track ids only last one session, which is why every sidecar keys by index.
- **Alternatives**: Storing the data in the engine's project file was rejected: it needs a new C ABI and a format bump for view-only data. Storing it in `Settings` was rejected: it is per project, not per user.

## R2 — Per-clip resolution without a clip id

- **Decision**: Remember a resolution per (track, row pitch). When a clip opens, a row keeps the remembered resolution if all of its notes in this clip sit on it (within the detection tolerance). Otherwise it uses the detected one (R3). An empty row uses the remembered value, or else the last resolution picked anywhere (default 1/16).
- **Rationale**: `NotaClipInfo` has no lasting id. Clip indices shift when clips are moved, split or deleted, so a per-clip key would attach the setting to the wrong clip. Checking the remembered value against the notes gives per-clip behaviour where it matters: a triplet fill in one clip and a straight groove in the next both show correctly.
- **Alternatives**: Keying by (track index, clip index) was rejected: it is wrong after any move. A new engine clip-id ABI was rejected: out of scope and not needed for this.

## R3 — Resolution detection

- **Decision**: Candidates run from coarse to fine: 1/4, 1/4T, 1/8, 1/8T, 1/16, 1/16T, 1/32, 1/32T. Pick the first resolution on which every note start of the row is within ±1/64 beat of a step boundary. If none fits, use 1/16 and draw the stray notes as off-grid. The time tolerance is the same at every resolution.
- **Rationale**: "Coarsest that fits" matches what the issue describes (a 1/8 snare shows 8 steps, not 16 with gaps). Putting each triplet right after its straight neighbour gives a stable order. A note on beat 1 alone fits 1/4, which is the expected answer for a four-on-the-floor kick.
- **Edge**: Notes that fit both 1/8 and 1/4T (only possible when every note is on a whole beat or a 2-beat multiple) resolve to 1/4 first, which is coarser and therefore correct.

## R4 — Grid rendering and the drag-to-paint failure

- **Decision**: Replace the per-cell `Border` grid with one custom-drawn `PatternLane` control per row group. It renders the steps in `Render`, hit-tests by position, and owns pointer capture for the whole gesture. Paint, Shift-velocity and the velocity brush are handled in `OnPointerPressed` / `Moved` / `Released` on that control.
- **Rationale**: Steps are now placed by time, so rows at 1/8T and 1/16 no longer share columns, which a `Grid` of `Border`s cannot express without nested layouts. In the current view a press on a cell lets Avalonia capture the pointer to that cell, so `PointerEntered` never fires on its neighbours. That is the root of the drag-to-paint failure (#655). One control with explicit capture and position hit-testing fixes it by construction. Custom rendering also keeps 16 rows × 64 steps cheap: no thousand-element visual tree, and the playhead and velocity are redrawn with `InvalidateVisual`.
- **Alternatives**: Keeping `Border` cells and adding manual hit-testing on the parent was rejected: it keeps the layout problem, and the visual tree is large.

## R5 — Where the logic sits (testability)

- **Decision**: Pure logic goes in `Nota.Presentation/Pattern/`. That covers resolutions and step math, detection, row building (Drum Rack pads, saved rows, seeded from notes, the GM starter set), the note-list edits (toggle, paint, velocity, re-pitch, remove row, clear) and the sidecar DTO. `Nota.App` keeps only the Avalonia views. The smoke test already references `Nota.Presentation`, so the logic is tested there.
- **Rationale**: This matches how `DrumPads` and `PianoRowMap` are shared and tested today. It also keeps the view file under control, because today's `DrumPatternView` is 676 lines with no tests.

## R6 — Undo semantics for row edits

- **Decision**: Note changes (re-pitch, remove a row with notes, painting, velocity) go through the existing `set` (checkpoint) and `setLive` (continuing a drag) writers, so each gesture is one undo step. Row metadata (name, pitch, resolution) is not undone. After undoing a re-pitch, the notes return to the old pitch, which no longer has a row. They then show in the "N notes on other pitches · Add rows" readout, which restores the row in one click.
- **Rationale**: Nota's undo is engine-side and covers notes only. Mixing view metadata into it would need a new mechanism, and the readout makes the outcome visible and recoverable.

## R7 — Visibility of the Pattern tab

- **Decision**: Show the Pattern tab when the context track can hold MIDI clips: an instrument track, any MIDI-capable track type the Clip tab accepts. Enable it when `PatternTarget` finds a MIDI clip or Session MIDI slot. Remove `IsDrumRackTrack` from the gate. Keep it only to choose the row source.
- **Rationale**: This follows FR-001 and keeps today's rule that the tab follows the Clip tab's target.

## R8 — Starter rows and pitch naming

- **Decision**: The GM starter set matches spec scenario US1-3: C2 Kick, D2 Snare, D#2 Clap, F#2 Closed hat, A2 Low tom, A#2 Open hat, C#3 Crash, D#3 Ride (8 rows, MIDI 36/38/39/42/45/46/49/51), ordered by pitch, low on top, as on the pad grid. Note names use the same convention as the piano roll (C4 = MIDI 60, so the GM kick 36 is C2). Default names come from `en.json` (`pattern.gm.kick`, …). A user-set name overrides them.
