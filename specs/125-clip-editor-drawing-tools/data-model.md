# Data model: Clip editor drawing tools and a lighter layout

No project-file or engine data changes: notes, controller points, envelopes and warp markers
keep their current shapes (`NotaNoteData` already has `muted`). The new data is UI state,
app settings and pure value types the smoke test can drive.

## EditTool

`enum EditTool { Select, Draw, Paint, Line, Erase, Split, Mute }`

| Field | Rule |
|---|---|
| Palette order | as listed; key `1`–`7` in that order |
| Offered by the MIDI editor | all seven |
| Offered by the audio editor | Select, Draw, Line, Erase, Split |
| Hint | one localised line per tool and editor kind, shown in the status line |

**State**: `PrimaryTool` — session-wide, starts as `Select`. `SecondaryTool` — persisted, default
`Draw`. `SecondaryHeld` — true while the secondary-tool key (default Tab) is down.
`ActiveTool` = `SecondaryHeld ? SecondaryTool : PrimaryTool`, re-evaluated when a gesture starts
(a hold that begins mid-drag does not switch the running gesture). Tab released with no
pointer gesture during the hold → the detail panel's tab cycles as today. Esc → the primary
tool (when nothing else consumes Esc). Picking a
tool the current editor does not offer leaves the editor on `Select` and keeps the pick for
the other editor kind.

## Tool options (persisted, one record per tool)

| Tool | Options | Defaults |
|---|---|---|
| Select | `Shape`: Marquee \| Lasso | Marquee |
| Draw | `Length`: LastUsed \| a `GridStep`; `Velocity` 1–127; `Chord`: Off \| a chord id | LastUsed; 100; Off |
| Paint | `Step`: a `GridStep`; `Pattern`: Repeat \| Up \| Down \| Random; `Velocity` 1–127 | 1/16; Repeat; 100 |
| Line | `Shape`: Line \| Curve \| Steps; `Step`: a `GridStep` | Line; 1/16 |
| Erase | `Target`: Notes \| Lane \| Both | Notes |
| Split | `CutAt`: Grid \| Pointer; `AllUnderCut`: bool | Grid; false |
| Mute | — | — |

Validation: velocity clamps to 1–127; a `GridStep` must be one the snap chip offers; an
unknown chord id reads as Off.

## Chord

Pitch offsets from the clicked pitch. Initial set: Off, major, minor, diminished, augmented,
sus2, sus4, major 7, minor 7, dominant 7. With **Keep in scale** on, each chord tone moves
to the nearest scale note (FR-025), so a "minor" in a major key may come out diatonic.

## Stroke inputs and results (pure)

- **PaintStroke**(start beat, pointer path in (beat, pitch), step, pattern, velocity, scale?)
  → notes, one per step; Up/Down step through the scale (chromatic with the scale off);
  Random uses a seeded generator so a stroke is reproducible in tests.
- **LineStroke**(from (beat, value), to (beat, value), shape, step) → in the grid: notes at
  each step (at least both ends); in a lane: a replacement segment handed to
  `ControllerStroke`; on audio from a clip edge: a fade length.
- **HitSet**(pointer path, notes, row height) → indices touched; used by Erase, Mute and
  Split (with Shift: every note crossing the cut time).
- **ScaleSnap**(pitch, root, mode) → nearest in-scale pitch (ties go down).

Each stroke result becomes one `Commit` → one undo step named after the tool.

## ClipStripLayout (pure)

- In: bars (track, clip index, start, end, is-reference, name), edited track id, shown
  reference tracks in arrangement order, max rows (3).
- Out: per bar its row and layer (0 = top); per overlap its count; the overflow tracks
  (shown behind "+N"); row count ≤ max rows.
- Rule: one row per track; within a row a later start is a higher layer; the edited track is
  row 0. `Pick(row, beat, lastPick)` → the top bar there, or the next one down when the same
  spot is clicked again.

## SegmentBend (pure)

- `Hit(points, pointer, tolerance)` → the segment index under the pointer, not within the
  point tolerance, or none.
- `Bend(a, b, pointerValue)` → curve value via `AutomationCurve.FromMidpoint`, fraction
  clamped to 0.01–0.99; 0 when `a.Value == b.Value`.
- Double-click on a segment → curve 0. Moving an end point keeps the curve.

## Panel layout preference (persisted)

| Setting | Values | Default |
|---|---|---|
| `ClipPanelSide` | Left \| Right | Left |
| `ClipSecondaryTool` | any `EditTool` | Draw |
| `ClipPanelShown` (per kind: MIDI, audio) | bool | true |
| `ClipPanelSection` (per kind) | MIDI: Clip \| Notes \| Scale \| Display \| Generate; audio: Clip \| Playback \| Warp \| Display | MIDI: Notes; audio: Clip |

## PanelSections plan (pure)

Input: measured section heights (Generate excluded from stacking), the content height, the
picked section, each section's secondary-row heights.

Output (one of):

- **Stack** — the picked section and the run of neighbours that fit around it (`First`…`Last`
  in rail order: the ones after it first, then the ones before; Generate never joins); the
  picked one is marked as focused. A tall editor stacks them all.
- **Single** — only the picked section shows.
- **SingleWithOverflow** — the picked section is taller than the space; its secondary rows
  go to a "More" menu so the rest fits.

Generate picked → always Single (or SingleWithOverflow). Invariant: the chosen plan never
needs a scroll bar at 240 px or more.

## Scale guard

`KeepInScale` (persisted, bool, default off). Meaningful only while the clip's scale is on;
shown unavailable otherwise. Constrains placing (Draw, Paint, Line, chord tones), never
moving or resizing.
