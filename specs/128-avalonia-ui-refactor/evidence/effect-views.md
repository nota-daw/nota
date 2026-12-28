# Effect graphs · 059

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/059-effect-views/spec.md) · [Plan](../slices/059-effect-views/plan.md) · [Tasks](../slices/059-effect-views/tasks.md)

Changing one effect draws that effect's card and no other. A card whose device is gone is not drawn at all. A drag
on a graph or a number box of an effect is taken back by Esc. Units, colours and layout are as they were.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Whether a graph was given anything new to draw | LastInputs (new) | EffectViewsTests, `--effect-views` |
| When a drag starts and ends | ValueGrab (054) | `--value-controls`, `--effect-views` |
| What a value was before the drag, and what the drag switched on with it | EffectCardEditing | `--effect-views` |
| Which card a view belongs to | CardState (057), by the effect's own identity | `--effect-views` |
| Whether a control is dim for a reason of its own | Inactive | `--effect-views` |

## Cases

1. **Changing one device updates only its own visualizer.** Two cards of each of 21 effects stand side by side.
   Every parameter of the first is changed in turn, on every tab. Only the first card is drawn. A second check
   compares each card after a change with a full redraw, so a graph that skips a drawing has missed nothing.
2. **Removing a device stops its visual updates.** With its device gone, a card is ticked and nothing is drawn.

## Defects

146 checks of `--effect-views` failed on the base.

- Esc did nothing during a drag on any of the 34 graphs that have a handle: the value stayed, and so did the undo
  step. On nine of them the next drag did nothing either, because the first had not ended.
- 51 of 59 card views at rest were drawn on every tick, and 17 of 19 cards were still drawn without their device.
- Prism kept its open tab by its place in the chain: moved to another place it lost the tab, and the next project
  opened on it.
- In Prism the switch of the lower zone, which a drag turns on, was not part of the drag.

Three were found by reading. A drag of a cursor or the trigger level in Lens wrote one undo step per movement, and
Esc did nothing on Color's band limits: both are covered by the same checks now. Color was added after the count
above was taken. Transient came to develop while this package was in review; its two graphs were brought in line and
added to the checks then, so they are not in the count either. The number boxes of AutoGain, EQ Three, Forge, Prism and Shutter had drags of their own; they now
use ValueGrab, which `--value-controls` covers.

Transient's key graph was a copy of the compressor's, down to the transform. Both draw with `KeySpectrum` now. The graphs
that ask the engine for an LFO (Orbit, Flanger, Phaser, Shifter, Chorus) asked it while hidden too, once a tick, to know
whether they had changed. They ask only in sight now, as the default route demands.

Found in review, and by a check written for it that compares the card after Esc with a full redraw: five graphs that show
the hand's values during a drag kept the cancelled curve on screen until the pointer moved (Beat Repeat's filter, Shutter's
pattern, Chamber's decay and EQ, Prism's crossovers). Reverb's tone graph stopped drawing while its spectrum still fell.
The instruments pass the same check. Lens's three handles have a check that six moves are one undo step.
A trace that stood still in Lens for longer than the afterglow lasts vanished at once when it moved, because its copy
had expired meanwhile. It fades from the moment it moves now, and a check keeps that.

One full run, on a loaded machine, failed 12 of the checks that a kept drag moves its value. Without a desktop a
tooltip lies in the test window itself, over the card, and took the next press: opened on purpose it fails 32 of them the
same way. In the app a tooltip is a window of its own. The test stage now shows none, and the drags pass beside three
other runs. The instruments' checks have a stage of their own, which was missed: the macOS run found it.

## Timing

Three effect cards on the clock: at rest, then the first swapped for the next of four kinds every half second.
058 against 059 at 30 frames a second, three pairs stopped and three playing (Windows, Release). Frame times are
p50 / p95 / p99.

| Run | Phase | Base, ms | Candidate, ms | p95 | Bytes | Dropouts |
|---|---|---|---|---|---|---|
| Stopped 1 | rest | 61.271 / 66.203 / 67.326 | 55.783 / 59.199 / 61.159 | -10.6 % | -64.4 % | 0 / 0 |
| Stopped 1 | switch | 61.931 / 71.584 / 79.317 | 60.206 / 71.282 / 81.255 | -0.4 % | -41.1 % | 0 / 0 |
| Stopped 2 | rest | 61.087 / 66.072 / 67.838 | 55.392 / 59.280 / 61.137 | -10.3 % | -64.6 % | 0 / 0 |
| Stopped 2 | switch | 62.226 / 73.923 / 80.827 | 59.568 / 71.686 / 79.802 | -3.0 % | -41.0 % | 0 / 0 |
| Stopped 3 | rest | 61.183 / 66.125 / 67.349 | 55.436 / 59.791 / 64.769 | -9.6 % | -64.5 % | 0 / 0 |
| Stopped 3 | switch | 62.508 / 77.692 / 115.086 | 60.524 / 79.150 / 95.954 | +1.9 % | -41.1 % | 0 / 0 |
| Playing 1 | rest | 66.379 / 76.697 / 98.708 | 66.407 / 71.911 / 93.386 | -6.2 % | +0.1 % | 0 / 0 |
| Playing 1 | switch | 66.484 / 76.991 / 94.292 | 66.377 / 75.850 / 87.172 | -1.5 % | +0.0 % | 0 / 0 |
| Playing 2 | rest | 66.176 / 70.566 / 76.848 | 66.410 / 70.874 / 72.503 | +0.4 % | +0.1 % | 0 / 0 |
| Playing 2 | switch | 66.421 / 74.698 / 83.496 | 66.480 / 74.793 / 83.821 | +0.1 % | +0.2 % | 0 / 0 |
| Playing 3 | rest | 65.871 / 69.925 / 71.872 | 65.621 / 69.957 / 71.945 | +0.0 % | +0.0 % | 0 / 0 |
| Playing 3 | switch | 66.270 / 73.758 / 82.342 | 65.932 / 74.680 / 81.876 | +1.3 % | +0.2 % | 0 / 0 |

No comparison is slower by more than 10 %; the largest is 1.9 %. Stopped, a frame at rest is about 10 % faster at
p95 and allocates 64 % less. Playing, the graphs have something new on nearly every frame, so the two versions are
the same within the spread of the runs. There were no dropouts.

## Kept as it is

- Vintage's dust is sprinkled anew on every tick while Crackle is up. The checks turn it off to compare pictures.
- ChamberFlowView, CrTransferView, CrWaveView, FlangerBar, OrbitMeter and OrbitPanBar already repainted only on a
  change. The `*Math` classes and WaveIcon hold no state.
- The instruments' own number boxes are outside this package.
- A drag that moves two values is two undo steps, as before.
