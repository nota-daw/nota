# UI contract: clip editor

What the user can rely on, per editor kind. The implementation may change how; it may not
change these without amending the spec.

## Header (one row, left to right)

| MIDI | Audio |
|---|---|
| Clip cell (colour bar, name, "MIDI") | Clip cell (colour bar, name, "Audio") |
| Notes \| Envelopes | Sample \| Envelope \| ADSR |
| Tool palette: Select, Draw, Paint, Line, Erase, Split, Mute | Tool palette: Select, Draw, Line, Erase, Split |
| Current tool's options | Current tool's options |
| Snap chip | Snap chip |
| Scale chip (switch + key and mode menu) | Warp chip (switch + tempo) |
| Fit · Hear (labelled toggle) · panel toggle | Fit · panel toggle |

## Status line (under the editor)

- Left: the current tool's hint (per editor kind).
- Right: MIDI — the selection summary; audio — file format · sample rate · length, and
  "Snap needs Warp" while warp is off.

## Side panel

- Rail on the panel's outer edge. MIDI: Clip, Notes, Scale, Display, then a rule, Generate.
  Audio: Clip, Playback, Warp, Display. Hide-panel button at the rail's foot.
- Sections stack when they fit; otherwise one at a time (data-model § PanelSections).
- Never a scroll bar at an editor height of 240 px or more.
- Left by default; Preferences › Editing › Clip panel: Left | Right.

## Keys and gestures

| Binding | Scope | Action |
|---|---|---|
| `1` … `7` | Piano roll, audio editor | Set the primary tool: Select, Draw, Paint, Line, Erase, Split, Mute (audio: only the tools it offers) |
| Shift + `1` … `7`, or right-click a palette tool | Piano roll, audio editor | Set the secondary tool |
| Tab held | Piano roll, audio editor | The secondary tool while held (default Draw; primary default Select) |
| Tab tapped, no pointer gesture | Global | Cycle the detail panel's tabs, as today |
| Esc | Piano roll, audio editor | The primary tool (after any marquee or placement cancel) |
| Ctrl/⌘-drag · Shift-drag · Alt-drag | any tool | Unchanged: duplicate (velocity while placing) · length while placing · ignore snap |
| Right-click on a note or point | any tool | Delete it |
| Shift with Split | piano roll | Split every note under the cut |
| Drag a segment (away from points) | curve lanes, Select or Draw | Bend it |
| Double-click a segment | curve lanes | Straighten it |
| ⌥-drag · double-click · right-click Clear | MPE lanes | Unchanged: straight line · add/delete point · Clear |

All keys are catalog bindings, listed on Preferences › Shortcuts and re-mappable; gestures
are listed there as fixed rows.

## Clip strip (Track mode and multi-clip)

- One row per track; the edited track first; at most three rows.
- Overlapping clips layered in their row, with a count on the overlap; click picks the top
  clip, a second click on the same spot steps down.
- "+N" chip: further shown reference tracks, with their eye toggles.
- Clip menu at the strip's left end: every clip of the open tracks; picking one makes it
  active and scrolls to it.
- Names inside bars that fit; the active clip has the ink-1 selected-clip outline.

## Lanes

| Lane | Tools offered | Bend a segment |
|---|---|---|
| Velocity | Select, Draw, Paint, Line, Erase | — (bars, no segments) |
| CC, pitch bend, aftertouch | Select, Draw, Paint, Line, Erase | Drag a segment; double-click straightens |
| MPE Bend / Pressure / Slide | Select, Draw, Paint, Line, Erase, inside the note's span | No (Line › Curve draws the bend as points) |
| Clip envelopes, audio envelope, arrangement automation | as today plus the audio tools | Same gesture, cursor and hit area as above |

## Control map

Every control in spec FR-030 keeps the home given there. A control missing from its home is a
contract break.

## Undo

One click, one drag or one chord placement = one undo step, named after the tool
("Draw notes", "Paint notes", "Draw line", "Erase notes", "Split notes", "Mute notes",
"Draw expression", "Bend segment").
