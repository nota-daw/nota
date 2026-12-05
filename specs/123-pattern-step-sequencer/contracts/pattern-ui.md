# UI contract: Pattern tab

The visual reference is [`../mockup.html`](../mockup.html) (Studio Dark and Studio Light, Drum Rack and plug-in rows, three row heights).

## Tab availability

| Context | Pattern tab |
|---|---|
| Instrument / MIDI-capable track, MIDI clip or Session MIDI slot selected | visible, enabled |
| Same track, nothing selected | visible, disabled, the click shows the existing "select a MIDI clip" hint |
| Audio track, return, group, master | hidden; a Pattern view on screen hands the panel back to Devices (today's rule) |

## Header (left to right)

`Pattern` · clip title · `N rows · N notes · N bars` · *(if any)* `N notes on other pitches` + **Add rows** | spacer | **All rows** segment group (`1/8 · 1/16 · 1/8T · 1/32 · More ▾` with all eight in More) · **Rows** segment (`Compact · Normal · Tall`) · **Clear** · *(long clips)* bar pages, as today.

## Row header

`swatch · name [custom dot] · pitch · step count · resolution chip ▾` (the pitch column stays empty when the name is the note name). Width is fixed at 236 px.

| Gesture | Result |
|---|---|
| Press and hold | audition the pitch on this track until release or capture loss |
| Double-click the name | edit the name in place. Enter commits, Esc cancels, empty restores the default |
| Click the resolution chip | resolution menu: the eight resolutions in two groups (straight, then triplet), each with its step count and a check on the current one, then **Detect from notes** and **Apply to all rows** |
| Right-click | Rename · Pitch ▸ (semitone up / down, octave up / down; a pitch another row holds is refused with a status message) · Detect resolution · Remove row. On a Drum Rack only Rename and Detect resolution are offered |
| **+ Add row** (below the last row, non-rack only) | appends a row at the next free pitch above the last row |

## Step lane

| Gesture | Result |
|---|---|
| Press on an empty step, drag | paints steps on across rows, each at its own resolution. One undo step |
| Press on a lit step, drag | paints steps off. One undo step |
| Shift-press, vertical drag | sets velocity from the pointer height in the step (bottom 1, top 127). A tooltip shows `Velocity N`. One undo step |
| Shift-press on an empty step | adds a note at that velocity |
| Shift-drag leaving the step sideways | velocity brush over the lit steps of the same row |
| Shift-click (no movement) | accent toggle (0.78 ↔ 1.0), as today |
| Ctrl / ⌘ + wheel over a lit step | nudges its velocity by ±4 (of 127) per notch. One undo step per gesture (closed 400 ms after the last notch) |
| Release anywhere / capture lost | ends the gesture |

## Drawing (tokens only, no literals)

- Unlit step: `SurfaceInset` on beats 1/3 of the bar's beat pairs, `SurfaceDeep` on beats 2/4, `Radius.Cell`, 2 px gap.
- Lit step: a row-hue wash (`NotaPalette.Wash(hue, 0x38)`), with a solid row-hue fill from the bottom at the velocity height (8 % minimum).
- Off-grid note: a 2 px row-hue mark at its true position inside its step.
- Step under the playhead: an unlit step lightens (`Derived` from `SurfaceInset` towards ink 1, 7 %). A lit step's wash rises to `0x66`.
- Playhead: one 1 px `Accent` line with its head on the ruler. It is the only orange in the lane.
- Ruler: bar number in ink 2 at 600, beats `1.2 …` in ink 4.
