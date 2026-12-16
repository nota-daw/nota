# Contract: the patch document

One JSON format for tool patches and device patches. UTF-8, keys in camelCase. Unknown keys
are kept on round-trip.

```json
{
  "format": "nota.patch",
  "formatVersion": 1,
  "id": "6f1c…",
  "kind": "audioEffect",
  "meta": { "name": "Tremolo", "author": "", "version": 2, "description": "" },
  "params": [
    { "id": "rate",  "slot": 0, "name": "Rate",  "min": 0.1, "max": 20, "default": 4,   "unit": "Hz", "curve": "log" },
    { "id": "depth", "slot": 1, "name": "Depth", "min": 0,   "max": 1,  "default": 0.6, "unit": "%" }
  ],
  "blocks": [
    { "id": "in",   "type": "audio.in" },
    { "id": "p",    "type": "param.out", "params": { "ids": ["rate", "depth"] } },
    { "id": "lfo",  "type": "formula",
      "inputs": ["rate", "depth"], "outputs": ["out"],
      "formula": "let phase = 0\nphase = wrap(phase + rate / sr)\nout = 1 - depth * (0.5 + 0.5 * sin(tau * phase))" },
    { "id": "g",    "type": "audio.gain" },
    { "id": "out",  "type": "audio.out" }
  ],
  "wires": [
    { "from": "in.out",  "to": "g.in" },
    { "from": "p.rate",  "to": "lfo.rate" },
    { "from": "p.depth", "to": "lfo.depth" },
    { "from": "lfo.out", "to": "g.amount" },
    { "from": "g.out",   "to": "out.in" }
  ],
  "card": {
    "sections": [
      { "title": "Scope", "x": 0, "y": 0, "w": 470, "h": 220, "controls": [{ "type": "scope", "tap": "g.out" }] },
      { "title": "Modulation", "x": 478, "y": 0, "w": 206, "h": 220, "controls": [
        { "type": "knob", "param": "rate", "size": 44 }, { "type": "knob", "param": "depth", "size": 44 } ] }
    ]
  },
  "layout": { "in": [20, 38], "lfo": [220, 130] }
}
```

## Kinds and block namespaces

| `kind` | Allowed block types |
|---|---|
| `tool` | `event.*`, `op.<catalogue name>`, `user.<slug>`, `logic.*`, `value.*`, `list.*` |
| `midiEffect` | `midi.*`, `control.*`, `formula`, `param.out`, `value.*` |
| `audioEffect` | `audio.*`, `control.*`, `formula`, `param.out`, `value.*`, `tap.*` |
| `instrument` | the above + `voice.*` |
| any device kind | `script` — the whole DSP script of a code-written device, shown as one box (FR-039) |

Device blocks other than `in`/`out`/`param.out`/`value.*`/`formula`/`script` are the engine's
intrinsics drawn as boxes ([research R16](../research.md#r16)). The block catalogue (ports,
types, params) comes from `list_patch_blocks`, built from the intrinsic catalogue, and is
the source of truth. A device patch compiles to the same device program as a DSP script
([device-program.md](device-program.md)). Port types: `event`, `value` (tool patches); `midi`, `audio`, `control` (signal rate
float), `trigger` (device patches). A wire joins equal types, and `control → audio` is
allowed (the value is upsampled).

## Validation (compile errors)

- Unknown block type, unknown port, type mismatch, an input with two wires, a missing
  `audio.out` or `midi.out`.
- A cycle with no `delay` block in it.
- Over a limit ([research R12](../research.md#r12)).
- A formula error (line and column; a formula is DSP script, [dsp-script.md](dsp-script.md) § Formula boxes).

Errors name the `block` or `wire`. On a failed compile the device keeps playing its
previous program. `card` has the same structure in a DSP script's `card: { … }`.

## Card

The card's body is 688 × 224 px (a 700 × 260 card less its 22 px header and 6 px inset; a MIDI effect or instrument with placed controls gets the full 700 px card too). A card is either **free**
(drawn in the Card view) or **sections** (the older form, and what a script usually writes):

```json
"card": {
  "controls": [
    { "type": "section", "x": 8,   "y": 8,  "w": 240, "h": 220, "title": "Shape" },
    { "type": "knob",    "x": 24,  "y": 40, "param": "depth", "size": 44 },
    { "type": "switch",  "x": 24,  "y": 120, "param": "on", "label": "Bypass LFO" },
    { "type": "scope",   "x": 272, "y": 16, "w": 200, "h": 96, "tap": 0 }
  ]
}
```

- `type`: `knob`, `slider` (a value bar), `switch`, `segments`, `menu` (a dropdown), `number`,
  `label`, `section`, `meter`, `scope`.
- `x`, `y`: the top left in body pixels; the Card view snaps them to an 8 px grid.
- `w`, `h`: a section's, label's, scope's, meter's and value bar's size; segments, dropdowns,
  numbers and switches take `w` only. A knob is `size` across: 24, 34, 36 or 44.
- `param`: the parameter a knob, value bar, switch, segments, dropdown or number shows.
- `tap`: the tap number a meter or scope shows (what the code writes with `scope(x, tap)` or
  `meter(x, tap)`).
- `title` (section), `text` (label), `label` (a control's own label instead of the
  parameter's name); `showValue: false` hides a knob's value.

When `controls` is present the card draws exactly those, sections under the rest, and a
parameter no control shows is not on the card. Otherwise `sections` (`{ title, params:
[names] }`) lay the knobs out side by side, and a knob no section names follows them. Saving
from the Card view replaces `sections` with `controls`; other keys are kept.

## Fingerprint

SHA-256 of the canonical document without `layout` and with keys sorted
([research R11](../research.md#r11)).
