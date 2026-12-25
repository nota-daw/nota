# Contract: Nota Transient telemetry (`scopeRead`)

Read by the card (60 Hz), by the MCP profile read and by the smoke test. Written by the audio
thread into fixed arrays; the reader copies a consistent snapshot. Layout follows the Compressor's
([research R7](../research.md#r7--telemetry-for-the-card-and-mcp)).

## Scalars (`S_*`, then `kScope`)

| Index | Name | Meaning |
|---|---|---|
| 0 | `S_AtkGain` | attack part of the gain now, dB (signed; largest magnitude in the last block) |
| 1 | `S_SusGain` | sustain part of the gain now, dB |
| 2 | `S_Gain` | total gain now, dB |
| 3 | `S_InPk` | input peak, linear |
| 4 | `S_OutPk` | output peak, linear |
| 5 | `S_KeyPk` | key peak after the key HP, linear |
| 6 | `S_SampleRate` | Hz |
| 7 | `S_ExtKey` | 1 when an external key is routed and arriving |
| 8 | `S_EnvMs` | length of one ring point, ms (1.0) |
| 9 | `S_Clipping` | 1 when Clip changed any sample in the last block |
| 10 | `kScope` | count of scalars |

## Rings (oldest → newest), after the scalars

| Offset | Length | Content |
|---|---|---|
| `kScope` | `kEnvN = 2048` | input maximum per point (linear, signed, both channels) |
| `kScope + kEnvN` | `kEnvN` | input minimum per point |
| `kScope + 2·kEnvN` | `kEnvN` | attack gain per point, dB |
| `kScope + 3·kEnvN` | `kEnvN` | sustain gain per point, dB |
| `kScope + 4·kEnvN` | `kKeyN = 2048` | unfiltered key samples (mono) for the spectrum |

Total length `kScope + 4·kEnvN + kKeyN`. A reader given a shorter buffer gets the scalars and as
many rings as fit.

## Derived by readers

- **Most boost / most cut**: max / min of (attack + sustain) over the newest 1000 points.
- **Drag routing on the Shape graph**: at the pointer's point, Attack when |attack gain| ≥
  |sustain gain|, else Sustain; Attack when there is no history.
