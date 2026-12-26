# Contract: Nota Transient parameters

The order is the persisted layout and the automation index: **append only**. Names are what the
engine reports (`paramName`), what presets, controller pages, rack key params and MCP raw edits use.
Values are in the parameter's own units ([research R6](../research.md#r6--parameters-in-their-own-units)).

| # | Name | Min | Max | Default | Unit / steps | Card map |
|---|---|---|---|---|---|---|
| 0 | `Attack` | −100 | 100 | 0 | % | linear, bipolar |
| 1 | `Sustain` | −100 | 100 | 0 | % | linear, bipolar |
| 2 | `Speed` | 1 | 50 | 10 | ms | log |
| 3 | `Release` | 20 | 1000 | 150 | ms | log |
| 4 | `Focus` | 0 | 2 | 0 | Full / Low / High | segments |
| 5 | `Split` | 60 | 8000 | 250 | Hz | log |
| 6 | `Key HP` | 20 | 2000 | 20 | Hz (20 = off) | log |
| 7 | `Key Slope` | 0 | 1 | 1 | 12 / 24 dB/oct | segments |
| 8 | `Listen` | 0 | 1 | 0 | off / on | switch |
| 9 | `Gain` | −18 | 18 | 0 | dB | linear, bipolar |
| 10 | `Clip` | 0 | 1 | 0 | off / on | switch |
| 11 | `Dry/Wet` | 0 | 100 | 100 | % | linear |
| 12 | `View` | 0 | 1 | 0 | L / S (editor state) | size toggle |
| 13 | `Rise` | 0 | 20 | 0 | ms (0 = instant; research R10) | slider, linear |
| 14 | `Lookahead` | 0 | 1 | 0 | off / on (20 ms delay, reported as latency) | switch |

## Behaviour guaranteed by the layout

- Neutral: Attack 0, Sustain 0, Gain 0, Clip 0 → output equals input in every Focus mode.
- Dry/Wet 0 → output equals input.
- `deviceText(0)` is a one-line summary of the settings; `deviceText(1)` is the live reading (the
  attack / sustain / total gain now, the input, output and key peaks, own or external key, clipping).
- `builtinKind() = 31`, `displayName() = "Nota Transient"`, `latencySamples()` = 0, or 20 ms in
  samples with Lookahead on,
  `acceptsSidechain() = true`.
