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

1. **Changing one device updates only its own visualizer.** Two cards of each of 20 effects stand side by side.
   Every parameter of the first is changed in turn, on every tab. Only the first card is drawn. A second check
   compares each card after a change with a full redraw, so a graph that skips a drawing has missed nothing.
2. **Removing a device stops its visual updates.** With its device gone, a card is ticked and nothing is drawn.

## Defects

146 checks of `--effect-views` failed on the base.

- Esc did nothing during a drag on any of the 34 graphs that have a handle: the value stayed, and so did the undo
  step. On nine of them the next drag did nothing either, because the first had not ended.
- 51 of 59 card views at rest were drawn on every tick, and 17 of 19 cards were still drawn without their device.
- Prism lost its open tab when the chain was rebuilt.
- In Prism the switch of the lower zone, which a drag turns on, was not part of the drag.

Three were found by reading. A drag of a cursor or the trigger level in Lens wrote one undo step per movement, and
Esc did nothing on Color's band limits: both are covered by the same checks now. Color was added after the count
above was taken. The number boxes of AutoGain, EQ Three, Forge, Prism and Shutter had drags of their own; they now
use ValueGrab, which `--value-controls` covers.

## Kept as it is

- Vintage's dust is sprinkled anew on every tick while Crackle is up. The checks turn it off to compare pictures.
- ChamberFlowView, CrTransferView, CrWaveView, FlangerBar, OrbitMeter and OrbitPanBar already repainted only on a
  change. The `*Math` classes and WaveIcon hold no state.
- The instruments' own number boxes are outside this package.
- A drag that moves two values is two undo steps, as before.
