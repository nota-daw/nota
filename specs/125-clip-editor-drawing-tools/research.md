# Research: Clip editor drawing tools and a lighter layout

Phase 0 for [plan.md](plan.md). The spec has no open clarifications (see its Clarifications
section); this file records the design decisions the plan rests on, each checked against the
code on `develop` at 169ef20e.

## What exists today

- `ClipEditorView` (MIDI) builds a 38 px header with `ClipEditorKit.Header`: the clip cell,
  Notes | Envelopes, a two-line gesture hint, then audition, articulation colours, Fit, the
  snap chip, Scale / key / mode / Fold / Remove out of scale and the Tools toggle. Under it
  sits `ClipPropsView`, the 40 px settings strip (Clip, Quantize, Transpose, Selection). The
  Tools toggle docks `MidiToolsView` (272 px, Generate / Transform) on the right.
- `AudioClipEditorView` (2,087 lines) puts an inspector (Clip, Playback, Warp) left of the
  waveform through `ClipEditorKit.Inspector`.
- Both side panels lay out through `ColumnFlow` / `SectionColumns` (`ClipPanelColumns.cs`) and
  the pure `PanelColumns` (`ClipEditor/PanelColumns.cs`, specs/055): one column, two columns,
  then scrolling. The smoke test covers `PanelColumns` (`ClipEditorTests.cs`).
- `PianoRollView` is 4,081 lines (6,607 with its partials). The grid's pointer handling is
  one `Mode` switch in the nested `NoteGrid` (`Mode { None, Move, Duplicate, Velocity, Resize,
  ResizeLeft, Stretch, Pan, Marquee, PlayheadPending, Scrub, Place }`); double-click placement
  and replace-on-land go through `NotePlacementDrag`, `NoteOverwrite` and `_placementPending`.
- Controller lanes draw strokes through `ControllerStroke` (specs/063) and shaped segments
  through `AutomationCurve`.
- The note already carries a mute flag end to end: `NotaNoteData.muted` in the C ABI,
  `NotaNote.Muted` in managed code, drawn by `MutedNoteFill()`. A mute toggle already exists
  (`PianoRollView.Articulations.cs`: "mute all if any is unmuted, else unmute all").
- Shortcuts: `KeyActionCatalog` declares every key; scopes include `PianoRoll` and
  `AudioEditor`. No bare digit is bound in either scope; the snap chip uses ⌘3 / ⌘4. The
  numbers beside the generators in an old mockup were never bound.
- Settings: `Settings.cs` already persists `PianoRollAudition` and `QuantizeStep`.
- Icons: `GlyphKind` has `Select`, `Edit`, `Split`, `Scissors`, `Cut`, `Speaker`,
  `SpeakerMute`, `SpeakerHigh`; there is no pencil-as-draw, brush, eraser, line, lasso,
  rail-section or panel-side glyph yet.

## Decisions

### R1 — Tool logic lives in pure code, the views only route pointers

- **Decision**: Add `Nota.Application/Editing/EditTools/` with an `EditTool` enum, per-tool
  option records, and pure stroke functions: Paint steps along a drag, Line sampling and
  shapes, nearest-scale-note snapping, chord building, erase/mute/split hit sets. The piano
  roll gets a new partial `PianoRollView.Tools.cs` that maps the current tool onto the
  existing `Mode` switch and calls these functions; the audio editor gets the same through a
  small `AudioClipEditorView.Tools.cs`.
- **Rationale**: `PianoRollView.cs` is already over the size the project tolerates; the
  constitution (IX, applied in spirit to managed code) and `ARCHITECTURE.md` prefer focused
  files. Pure functions are what the smoke test can drive without a window (as it does
  `NoteOverwrite`, `ControllerStroke`, `PanelColumns`).
- **Alternatives**: a tool class hierarchy inside the view (rejected: hides logic from the
  smoke test, grows the monolith); one tool per view subclass (rejected: the roll's
  coordinate, scroll and overwrite machinery would be duplicated).

### R2 — Draw, Erase and Select reuse today's gestures

- **Decision**: Select is today's behaviour with no change. Draw is a single-press variant
  of the existing double-click placement (`NotePlacementDrag` + `_placementPending`
  overwrite), so replace-on-land, audition and one-gesture undo come for free. Erase
  collects the notes the pointer path crosses and removes them in one `Commit`. Right-click
  delete, the secondary-tool hold (R13) and Esc are tool-independent and handled before the
  tool switch. Today's modifiers keep their meaning: Ctrl/⌘ duplicates (and sets velocity
  while placing), Shift sets length while placing, Alt turns snapping off.
- **Rationale**: Keeps #554's semantics and the specs/007 overwrite rule; the gesture code
  is already tested.
- **Alternatives**: a fresh placement path (rejected: two overwrite rules would drift).

### R3 — Lanes and the audio envelope use the existing stroke code

- **Decision**: Draw in a controller lane is the existing freehand stroke (`ControllerStroke`);
  Line produces a two-point (Line), shaped (Curve, `AutomationCurve`) or stepped segment and
  commits it through the same stroke replacement; velocity lane Draw/Line set the bars under
  the pointer. On audio, Draw and Erase act on envelope points and warp markers through the
  editor's current point editing; Line from a clip edge writes the fade the clip already has;
  Split calls the existing arrangement clip split.
- **Rationale**: no new persistence and no engine change; the open bug #1185 (CC redraw
  leaving old points) is in the same code and should be fixed first or alongside step 2.
- **Alternatives**: a new lane edit model (rejected: duplicates specs/063).

### R4 — Mute uses the note's existing flag and toggle rule

- **Decision**: The Mute tool gathers the notes touched in one gesture and applies the
  existing rule from `PianoRollView.Articulations.cs` (mute all if any is unmuted, else
  unmute all), committed once.
- **Rationale**: `NotaNoteData.muted` already exists in the ABI; FR-023 matches the existing
  rule exactly. No engine or ABI change.

### R5 — One side panel, a section rail, never a scroll bar

- **Decision**: Replace `ColumnFlow` / `SectionColumns` / the two-column `PanelColumns` with
  a `ClipSidePanel` control (rail + content) and a pure `PanelSections` layout function in
  `ClipEditor/`: given each section's measured height, the available height and the picked
  section, it answers **Stack** (all non-Generate sections fit), **Single** (only the picked
  one shows), or **Single with overflow** (the picked one is taller than the space: its rows
  marked as secondary move to a "More" menu). Generate is always Single. Section heights are
  measured, not hard-coded, so text size changes (+2 pt) are handled.
- **Rationale**: FR-005/006 and the chosen variant B. Measuring keeps "never scrolls" true at
  every text size; the threshold (~420 px at default size) falls out of the measurement.
- **Alternatives**: keep two columns as a middle step (rejected in design review: takes
  width from the grid when the editor is already small); accordion (variant A, rejected:
  the panel jumps).
- **Consequence**: `PanelColumns` tests are rewritten for `PanelSections`; the header no
  longer needs to reserve the inspector's width (`ClipEditorKit.Header`'s `cellW`/`flow`
  arguments go).

### R6 — Panel side and remembered state

- **Decision**: New settings `ClipPanelSide` (Left default / Right), and per editor kind
  (MIDI, audio) `ClipPanelShown` and `ClipPanelSection`. Preferences › Editing gets a
  Left / Right segment next to the other editor behaviour options; the panel subscribes to
  the setting and re-docks live. The rail always sits on the panel's outer edge.
- **Rationale**: FR-007/008; Editing is where behaviour of the editors lives (specs/088).

### R7 — Tool persistence

- **Decision**: The picked tool is app state for the session (a static on the editor host,
  shared by docked, detached and multi-clip editors), reset to Select at start-up. Tool
  options persist in `Settings` (one record per tool).
- **Rationale**: Clarification Q2 (answer C).

### R8 — Shortcuts

- **Decision**: Seven catalog entries `clip.tool.select` … `clip.tool.mute`, bare `1`–`7`,
  bound in both `KeyScope.PianoRoll` and `KeyScope.AudioEditor` (the audio editor ignores
  Paint and Mute), plus Shift + `1`–`7` for the secondary tool and the hold binding of R13; Esc
  falls back to Select only when nothing else in the roll consumes it (marquee cancel and
  placement cancel keep priority).
- **Rationale**: Clarification Q1 (answer A); the nota-shortcuts skill requires every key to
  be a catalog binding and every gesture to be listed.
- **Check**: the `KeyBindingTests` conflict test must stay green; the computer-keyboard note
  map uses letters only, so digits do not collide with it.

### R9 — Scale display and out-of-scale marks

- **Decision**: Draw in-scale, out-of-scale and root rows as three shades derived from the
  existing grid slots with `NotaPalette.Wash` / `Derived` inside `Render` (no snapshot of a
  colour). The keyboard names scale notes and marks the root with a 3 px ink-1 edge.
  Out-of-scale notes get a hatch drawn over the track fill, no red edge (clarification Q3).
  A new token is added only if a theme fails the readability bar; then it goes into every
  theme file and `DESIGN.md`.
- **Rationale**: DESIGN.md non-negotiables (no literals, nothing snapshots a colour; orange
  only for its three jobs, so no orange in the scale display).

### R10 — Hear as a labelled toggle

- **Decision**: The existing audition chip becomes a chip with the speaker glyph and a label
  ("Hear" on / "Silent" off is the mockup; final copy through the label checks), picked look
  when on.
- **Rationale**: FR-009; DESIGN.md's "picked" strength (soft tint + orange ink) is exactly a
  tool that is on.

### R11 — Design-guide exception and docs

- **Decision**: DESIGN.md § Editor settings strip and § Audio editor are rewritten for the
  one-row header, status line and side panel; § Accepted exceptions records that #1224
  approved moving the clip-editor controls (the control map in FR-030). New glyphs
  (Pencil, Brush, Eraser, LineTool, Lasso, rail section icons, PanelLeft/PanelRight) go
  into `Glyph.cs`. CHANGELOG, FEATURES.md (nota-features), the user manual (nota-docs) and
  the Shortcuts screen (nota-shortcuts) are updated in the PR that changes them.

### R12 — Three pull requests

- **Decision**: PR 1 Layout (US1, US2, US6, US7), PR 2 Select/Draw/Erase and segment bend
  (US3, US8 part, US9), PR 3 Paint, Line, Split, Mute, chord, keep-in-scale (US4, US5, US8
  part). Each branches from `develop` after the
  previous one merges and closes or refs #1224; PR 2 also closes #554.
- **Rationale**: Constitution V; each step is usable on its own (spec § Delivery).

### R14 — Track-mode clip strip: one row per track, capped

- **Today**: `PianoRollView.ClipStrip.Relayout` groups bars by track and gives each
  overlapping clip a new row (`rowEnds`), so overlapping clips and every shown reference
  track add an 18 px row with its own eye toggle; the strip's height is `rows × RowH`.
- **Decision**: A pure `ClipStripLayout` puts each track in one row; overlapping bars in a
  row become layers (later start on top) with an overlap count; at most three rows (edited
  track first, then reference tracks in arrangement order); the rest go to a "+N" chip whose
  menu holds their eye toggles. A clip menu (all clips of the open tracks, by name and
  position) sits at the strip's left end. Clicking a layered spot picks the top bar; a
  second click on the same spot steps down.
- **Rationale**: Row count no longer grows with clip count; the grid keeps its height.
- **Alternatives**: a scrolling strip (rejected: the panel work is about removing scroll
  bars); a mini-map of the whole track (heavier, duplicates the arrangement).

### R15 — Tools in the MPE expression lanes

- **Today**: `PianoRollView.Expression.cs` handles drag = freehand on a note's span, ⌥ =
  straight line, double-click add/delete, point drag, right-click Clear; every edit stores a
  new immutable curve and repoints the note.
- **Decision**: Route the palette into the expression lanes through a new partial, reusing
  the stroke functions (Draw freehand, LineStroke with shape → points, PaintStroke → one
  value per step, HitSet for Erase/Select) clipped to the note's span and the lane's range.
  Split and Mute do not apply. Today's gestures stay as shortcuts within any tool.
- **Rationale**: One mental model for every value lane.

### R16 — Segment bend in every curve lane

- **Today**: The audio envelope (`AudioClipEditorView`), the clip envelopes
  (`ClipEditorView.EnvCanvas`) and arrangement automation (`ArrangementView.AutoEditor`) bend
  a segment by dragging it (`AutomationCurve.FromMidpoint`), each with its own hit test;
  the piano roll's controller lanes store `AutomationPoint.Curve` and draw it but cannot
  bend it.
- **Decision**: A pure `SegmentBend` (segment hit away from points, bend from the pointer's
  value, zero for equal values, double-click → 0) used by the controller lanes and adopted by
  the three existing editors so the gesture, cursor and hit area match. MPE: no curve field,
  so no bend (Line's Curve shape instead); a follow-up issue can add a curve to
  `NotaExprPoint`.
- **Alternatives**: a curvature knob in the side panel (rejected: indirect); Alt-drag to bend
  (rejected: Alt is snap-off).

### R13 — Primary and secondary tool, held on Tab

- **Decision**: The editor keeps a primary and a secondary tool (FR-014a). Holding the
  secondary-tool key — a catalog binding `clip.tool.holdSecondary`, default Tab, scoped to
  the piano roll and the audio editor — makes the secondary active for gestures that start
  while it is held. The roll handles Tab's KeyDown itself (ignoring key repeat) and decides
  on KeyUp: if a pointer gesture started during the hold, the key is consumed; if not, it
  runs `view.cycleDetailTab` as Tab does today. Tab never moves keyboard focus out of the
  roll. Defaults: primary Select (session), secondary Draw (persisted).
- **Rationale**: A community request (Select primary / Draw secondary or the reverse, one
  key away). Ctrl/⌘ was the asked-for key but already duplicates notes and sets velocity
  while placing, and Alt turns snapping off; Tab is free inside the roll apart from the
  global detail-tab cycle, which a tap keeps.
- **Alternatives**: hold Ctrl/⌘ (rejected: breaks duplicate-drag); hold Alt for Select only
  (rejected: Alt is snap-off, and it fixes the pair to Select); Space (rejected: transport).
- **Risk**: on some keyboards Tab plus a mouse button is awkward one-handed; the binding is
  re-mappable on the Shortcuts screen.
