# Data model: Pattern step sequencer

All of this is managed-side view state. The clip's notes (`NotaNote[]` through the existing clip / Session note calls) stay the only musical data. Nothing here crosses the C ABI.

## StepResolution (value)

| Field | Meaning |
|---|---|
| `Id` | `"1/4"`, `"1/8"`, `"1/16"`, `"1/32"`, `"1/4T"`, `"1/8T"`, `"1/16T"`, `"1/32T"` (also the sidecar value) |
| `Beats` | step length in beats: 1, 1/2, 1/4, 1/8, 2/3, 1/3, 1/6, 1/12 |

Derived, for a clip of length `L` beats:

- `StepCount = ceil(L / Beats − ε)`. The last step is partial when `L / Beats` is not whole.
- `StepOf(beat) = floor(beat / Beats + ε)` is the step a note **falls in** (for drawing).
- `OnGrid(beat) = |beat − round(beat / Beats) · Beats| ≤ 1/64` is the test used for detection and the off-grid mark.
- `BeatOf(step) = step · Beats`. A note placed by the grid has length `min(Beats, L − BeatOf(step))`.

Detection order (research R3): 1/4, 1/4T, 1/8, 1/8T, 1/16, 1/16T, 1/32, 1/32T. The fallback is 1/16.

## PatternRow (value, built per view)

| Field | Meaning |
|---|---|
| `Pitch` | MIDI note, 0–127, unique among the rows |
| `DefaultName` | pad name (Drum Rack), GM name (starter set) or note name |
| `CustomName` | optional user name. Empty means `DefaultName` |
| `Hue` | track-colour slot index: the pad chain on a Drum Rack, the track's own colour otherwise |
| `FromPad` | true on a Drum Rack. Then add, remove and re-pitch are not offered |
| `Resolution` | the resolution in effect for **this clip** (R2) |

Order: on a Drum Rack, lowest pitch on top (today's order). On other tracks, the stored order, where a new row is appended.

## TrackPatternState (per track, in session by track id)

| Field | Meaning |
|---|---|
| `Rows` | ordered list of `{ Pitch, Name? }` for non-Drum-Rack tracks. `null` until first built |
| `Names` | `Pitch → custom name` (used on Drum Rack rows. Non-rack rows carry `Name` inline) |
| `Resolutions` | `Pitch → StepResolution` remembered per row |

Building the rows when the view opens:

1. On a Drum Rack, use `DrumPads.Scan` and collapse shared notes into one row, applying `Names`.
2. Otherwise, use `Rows` if it is set.
3. Otherwise, if the clip has notes, create one row per distinct pitch (ascending), named by note name, and store them in `Rows`.
4. Otherwise, use the GM starter set, stored in `Rows`.

Resolution per row for the opened clip (R2): if the row has notes and every note start is `OnGrid` for the remembered resolution, use the remembered one. If it has notes and they do not fit, use `Detect(notes)`. If it is empty, use the remembered one, or else `LastPicked`, or else 1/16. Picking a resolution sets `Resolutions[pitch]` and `LastPicked`.

Validation: pitches are unique, and a duplicate add or re-pitch is refused. A name is trimmed, and an empty name clears the custom name. A name is capped at 48 characters.

## Sidecar `pattern-rows.json` (bundle, versioned)

```json
{
  "version": 1,
  "tracks": [
    { "index": 3,
      "rows": [ { "pitch": 36, "name": "Kick" }, { "pitch": 38 } ],
      "names": { "42": "Hat" },
      "resolutions": { "36": "1/8", "42": "1/8T" } }
  ]
}
```

Rules, same as `track-view.json`: the file is absent when it would be empty. A load ignores a file it cannot read or one with a newer version. An index out of range is skipped. Writing it never fails a save.

## Preference

`Settings.PatternRowHeight`: `Compact` (14) · `Normal` (18, the default: with the 3 px row gap, 8 rows fit the default 260 px docked panel) · `Tall` (34) px of step height.

## Note edits (pure functions over `List<NotaNote>`)

| Edit | Effect | Undo |
|---|---|---|
| `Toggle(row, step)` | On: add `{pitch, BeatOf(step), len, 0.78}`. Off: remove every note of the pitch falling in the step | one step |
| `Paint(row, step, on)` | as `Toggle`, but idempotent for a stroke | one step per stroke (`setLive` after the first) |
| `SetVelocity(row, step, v)` | sets the velocity of the notes in the step, or adds one at `v` if the step is empty | one step per gesture |
| `Accent(row, step)` | toggles between 0.78 and 1.0 (today's Shift-click) | one step |
| `Repitch(from, to)` | moves every note of `from` to `to`. Refused if `to` is a row | one step |
| `RemoveRow(pitch)` | deletes every note of `pitch` | one step (only when notes existed) |
| `Clear()` | deletes notes whose pitch is a row | one step |
| `Unmapped()` | counts notes whose pitch has no row (for "N notes on other pitches") | — |
