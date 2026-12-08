# Quickstart: validating the clip editor redesign

How to prove each step works end to end. Data shapes: [data-model.md](data-model.md);
behaviour promised to users: [contracts/ui-contract.md](contracts/ui-contract.md).

## Prerequisites

- A build of the branch for the step under test.
- Windows: `scripts/build-win.ps1`; macOS: `scripts/build.sh`; Linux: `scripts/build-linux.sh`.
  Each builds native + managed and runs the smoke test; it must exit green.

## Automated (smoke test)

The pure parts are driven by `tests/Nota.SmokeTest`:

- `PanelSections`: Stack / Single / SingleWithOverflow for tall, short and very short
  heights, and at text size +2 pt; never a plan that needs scrolling at ≥ 240 px.
- Tool strokes: Paint (Repeat / Up / Down / seeded Random, scale on and off), Line (Line /
  Curve / Steps, both ends always placed), ScaleSnap, chords, HitSet for Erase / Mute /
  Split, Mute's all-or-none rule.
- Catalog: `clip.tool.*` bound to `1`–`7` in both editor scopes, no conflicts
  (`KeyBindingTests`).
- Design checks: `DesignTokenCheck` (no literals, labels in sentence case, every icon a
  glyph) stays green.

## Manual scenarios

Run the app, open a project with one MIDI clip and one audio clip.

### Step 1 — Layout

1. Open the MIDI clip: one header row; the second row and the Tools column are gone; every
   row of FR-030 is found in its new home (tick them off).
2. Drag the detail panel's top edge from tallest to shortest: the side panel stacks every
   section, then fewer around the picked one, then one at a time; no scroll bar at any height ≥ 240 px. Repeat at Text size +2.
3. Preferences › Editing › Clip panel → Right: panel and rail move at once; restart: still
   right. Back to Left.
4. Toggle Hear: label and look change. Turn the scale on: three row shades, keyboard names
   only scale notes, an out-of-scale note is hatched. Check all four themes.
5. Open the audio clip: Clip, Playback, Warp in the panel; the waveform is wider than before
   at the same window size (SC-005).
6. Track mode on a track with 30 clips (two overlapping) and five reference tracks shown:
   the strip is three rows, overlaps layered with a count, "+3" lists the rest; the clip menu
   reaches every clip; clicking an overlap twice steps to the clip below (SC-008).

### Step 2 — Select, Draw, Erase

1. Press `2`; click eight cells: eight notes (SC-001); Hear plays each.
2. Drag right from a click: length follows the snap grid. Press on a note and drag: it moves.
3. Right-click a note: deleted. Press `5`, drag across four notes: deleted; ⌘Z once restores
   all four.
4. Primary Select, secondary Draw (the defaults): hold Tab and click → a note is drawn;
   release Tab → Select again. Tap Tab without clicking → the detail tabs cycle as before.
   Shift+`5` → Erase becomes secondary (palette marks it); hold Tab and drag → erases.
   Ctrl/⌘-drag a note in Select still duplicates; Alt-drag still ignores the grid. Esc → primary.
5. Velocity lane with Draw: drag across bars, each takes the value under the pointer.
6. Audio envelope with Draw: click adds a point, drag moves it.
7. CC lane: two points, drag the segment between them → it bends and plays bent; double-click
   → straight (SC-009). Same gesture on the audio envelope and arrangement automation.
8. MPE note, Bend lane: Draw drags a curve inside the note, clamped to the range; Erase
   wipes points; Select moves a box of points; ⌥-drag, double-click and Clear work as before.

### Step 3 — Paint, Line, Split, Mute, chords, keep in scale

1. `3`, Step 1/16, Repeat: one drag over a bar → 16 notes (SC-002).
2. `4` in the velocity lane: drag first → last note → a straight ramp; Curve and Steps.
3. `4` on the audio envelope from the clip start: a fade-in.
4. `6` with Shift across a held chord: every note split at the cut.
5. `7`: drag across notes → muted; again → unmuted.
6. Draw with Chord = minor: one click → three notes; ⌘Z removes all three.
7. MPE Pressure lane: Line › Curve from note start to end → a bent ramp of points; Paint
   Step 1/16 → one value per step.
8. Scale C minor, Keep in scale on, Paint Up across an octave: every note in C minor; moving
   an existing out-of-scale note is not constrained.

## Done

All three steps pass, `/speckit-converge` reports Converged, CHANGELOG / FEATURES / manual /
Shortcuts screen updated for the step in its PR.
