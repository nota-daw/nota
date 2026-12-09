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
      "formula": "state phase = 0\nphase = wrap(phase + rate / sr)\nout = 1 - depth * (0.5 + 0.5 * sin(2 * pi * phase))" },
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

The block catalogue (ports, types, params) comes from `list_patch_blocks` and is the source of
truth. Port types: `event`, `value` (tool patches); `midi`, `audio`, `control` (signal rate
float), `trigger` (device patches). A wire joins equal types, and `control → audio` is
allowed (the value is upsampled).

## Validation (compile errors)

- Unknown block type, unknown port, type mismatch, an input with two wires, a missing
  `audio.out` or `midi.out`.
- A cycle with no `delay` block in it.
- Over a limit ([research R12](../research.md#r12)).
- A formula error (line and column, [formula-language.md](formula-language.md)).

Errors name the `block` or `wire`. On a failed compile the device keeps playing its
previous program.

## Fingerprint

SHA-256 of the canonical document without `layout` and with keys sorted
([research R11](../research.md#r11)).
