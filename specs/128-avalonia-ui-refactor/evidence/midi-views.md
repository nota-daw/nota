# MIDI effect graphs and rack bars · 058

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/058-midi-views/spec.md) · [Plan](../slices/058-midi-views/plan.md) · [Tasks](../slices/058-midi-views/tasks.md)

What sounds is what is lit, and nothing stays lit without data. A drag of a lane, a shift, a zone or a macro's
range is taken back by Esc. A card remembers its own view and no other's.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Which step of the arpeggio is lit, and which notes it shows | ArpGrid, from the engine's telemetry | `--midi-views` |
| When a drag starts and ends | ValueGrab (054) | `--value-controls`, `--midi-views` |
| Whether a rack drag leaves an undo step | RackCardView `RcCloseStep` (new) | `--midi-views` |
| Whether a graph has something new to draw | DrawnFrom (057) in ArpGrid, each graph's `Set` | `--midi-views` |
| Which card a view belongs to | CardState (057), by InstrumentPlace with the device's index | `--midi-views` |

## Cases

1. **The same event highlights the correct note or step.** The engine plays into Arp, Chord and Scale. The lit
   step, keys and pitch class are the ones the engine reports. Velocity's curve starts and ends at the range's limits.
2. **Empty data clears highlights.** After the notes end nothing is lit. When the device is taken away while a step
   sounds, the step and the chord are cleared.

## Defects

21 checks of `--midi-views` failed on the base.

- Arp kept its step and chord lit when its device was gone.
- Esc did nothing during a drag in Arp's Groove lanes, on a chord's shifts, on a rack's zones, ranges and selector,
  and on a macro's range.
- After Esc on a slider of a rack chain the value went back, and an undo step stayed.
- Arp, Length, Velocity and Random were drawn on every tick with nothing new to show.
- Arp, Chord and the racks kept their view by track number, so the next project opened on it. A Drum Rack's view,
  bank, macro and Fold were shared by every Drum Rack. One inside a rack is known by its chain's lasting number, not by
  its place: found in review, it took the view of a removed neighbour.
- Also found in review: Esc on a rack's bar or slider took the whole step away, and with it a mute a controller had set or
  a track made meanwhile. `RackDragStep` drops the step only when nothing but the drag changed; otherwise it stays, and the
  control puts back its own value. The controls the drag itself moved are not compared, for a slider may round, and the
  selector goes back to the exact place it had.

## Kept as it is

- Length and Random walk through a phrase of their own while they are on, so they are drawn then.
- ScaleNoteMap, ChordKeysViz, RandomHistViz and the rack's ruler already repaint only on a change.
- GroupBandsLayer and GroupTrayLayer hold no event data.
- A drag that switches a chord's shift on is two undo steps, the value and the switch, as before.
