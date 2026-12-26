# Instrument graphs · 057

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/057-synth-views/spec.md) · [Plan](../slices/057-synth-views/plan.md) · [Tasks](../slices/057-synth-views/tasks.md)

A graph on an instrument card is drawn again when something it shows has changed. A drag on it ends once, and
Esc takes all of it back. What a card remembers belongs to its own device.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Whether a graph has something new to draw | DrawnFrom, LivePreview, StrokeIcon (new), `PendulumModel.Snapshot.Revision` | `--synth-views`, SynthViewsTests |
| Which values a drag has in hand, and what they were | ValueHold (new) | `--synth-views` |
| A drag of cutoff and resonance on a filter graph | CutoffGraph (new) | `--synth-views` |
| A drag of a route's depth in a patch matrix | RouteDrag (new) | `--synth-views` |
| When a drag starts and ends | ValueGrab (054) | `--value-controls` |
| Which device a card's tab and view belong to | CardState (new), keyed by InstrumentPlace (new) | `--synth-views` |

CutoffGraph replaces three copies in Monolith, Pentad and Consort. RouteDrag replaces three, in Volt's matrix
(also Wavetable's), Twin's and Consort's.

## Cases

1. **A change draws its own instrument only.** Two cards of the same instrument are on screen, for 15
   instruments. A change on one draws that one, and nothing on the other. At rest nothing is drawn, on any tab.
   After a change the card's frame is the same as after a full redraw. `--synth-views --every` repeats that for each
   parameter by itself.
2. **A rebuild leaves nothing behind.** After eight rebuilds none of the old cards is alive. A rebuilt card stays
   on its tab. Another track, a rack chain and the next project start on the first one.

## Defects

77 of the route's checks failed on the base.

- 13 of the 15 instrument cards drew part of themselves on each tick of the clock with nothing changed: about 40
  controls on Twin, 18 icons on Monolith. Wavetable and Rhythm did not.
- Esc did nothing during a drag on any of these graphs.
- Rhythm's voice tab, macro mode and picked macro were shared by every Rhythm in the program. Twin, Consort,
  Keys and Mosaic kept a tab by track number, so the next project opened on it.
- Dragging Monolith's filter did not write its resonance to automation.
- A new cable in Consort's matrix and its depth were separate undo steps.

## Kept as it is

- The right mouse button already dragged nothing. The route now checks it.
- A drag that moves two values, such as cutoff and resonance, is still two undo steps, and Rhythm's step strip
  is not in the undo history. Both were so before and are left for an issue of their own.
- The drum rack keeps its view and bank the way Rhythm did. That belongs to the rack's own package.
