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

## Timing

Cards of Twin, Volt and Monolith together on the clock: at rest, then a handle of an envelope dragged in circles.
056 against 057 at 30 frames a second, three pairs stopped and three playing (Windows, Release). Frame times are
p50 / p95 / p99.

| Run | Phase | Base, ms | Candidate, ms | p95 | Bytes | Dropouts |
|---|---|---|---|---|---|---|
| Stopped 1 | rest | 74.253 / 80.065 / 81.417 | 47.983 / 49.331 / 69.763 | -38.4 % | -97.2 % | 0 / 0 |
| Stopped 1 | drag | 82.380 / 90.468 / 92.649 | 53.288 / 57.236 / 61.473 | -36.7 % | -89.4 % | 0 / 0 |
| Stopped 2 | rest | 74.201 / 80.471 / 83.585 | 47.995 / 48.899 / 49.605 | -39.2 % | -97.2 % | 0 / 0 |
| Stopped 2 | drag | 82.085 / 89.768 / 91.743 | 52.784 / 56.132 / 59.109 | -37.5 % | -89.4 % | 0 / 0 |
| Stopped 3 | rest | 74.166 / 80.245 / 81.356 | 47.944 / 48.915 / 49.538 | -39.0 % | -97.2 % | 0 / 0 |
| Stopped 3 | drag | 82.048 / 90.396 / 92.629 | 52.660 / 55.720 / 57.642 | -38.4 % | -89.4 % | 0 / 0 |
| Playing 1 | rest | 73.415 / 79.500 / 81.229 | 48.670 / 71.469 / 77.811 | -10.1 % | -73.6 % | 0 / 0 |
| Playing 1 | drag | 81.834 / 89.687 / 91.187 | 56.424 / 75.394 / 81.781 | -15.9 % | -72.3 % | 0 / 0 |
| Playing 2 | rest | 74.981 / 81.306 / 82.525 | 48.661 / 71.397 / 81.121 | -12.2 % | -73.6 % | 0 / 0 |
| Playing 2 | drag | 82.931 / 91.313 / 93.443 | 56.464 / 75.951 / 82.474 | -16.8 % | -72.3 % | 0 / 0 |
| Playing 3 | rest | 73.488 / 79.017 / 80.817 | 48.772 / 71.245 / 79.736 | -9.8 % | -73.7 % | 0 / 0 |
| Playing 3 | drag | 81.785 / 89.305 / 91.982 | 56.540 / 75.657 / 81.853 | -15.3 % | -72.3 % | 0 / 0 |

Every comparison is faster. Stopped, a frame at rest takes a third less time and 97 % less memory, because nothing
is drawn; playing, the cards that show the sound still draw, and p95 is 10 to 17 % lower. There were no dropouts.

## Found in review

Esc on a new route in Twin's matrix put the route away, but its depth was let go after that and written once more. The
next Undo then changed the empty cell and not the edit before the drag. The depth is let go first now, as on Consort.
The route drags 15 cells of each matrix (Twin, Volt, Wavetable, Consort) after an edit and checks that Undo takes back
that edit. Twin failed it before.

## Kept as it is

- The right mouse button already dragged nothing. The route now checks it.
- A drag that moves two values, such as cutoff and resonance, is still two undo steps, and Rhythm's step strip
  is not in the undo history. Both were so before and are left for an issue of their own.
- The drum rack keeps its view and bank the way Rhythm did. That belongs to the rack's own package.
