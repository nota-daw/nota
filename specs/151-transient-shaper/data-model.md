# Data model: Nota Transient

## Nota Transient instance (audio effect, kind 31, slug `transient`)

Owned by one track's device chain (or a rack chain). Persisted generically by the base `Device`
as its builtin kind plus its parameter values; cloned with the track; recalled by undo, presets
and A/B. The full persisted layout, ranges and defaults are in
[contracts/parameters.md](contracts/parameters.md).

| Group | Parameters | Notes |
|---|---|---|
| Shaping | Attack, Sustain | −100…100 %, default 0 (neutral) |
| Detector | Speed, Release, Rise, Lookahead | ms; Speed = the slow attack follower, Release = the slow release follower, Rise = how long the attack gain takes to come in; Lookahead delays the sound 20 ms and starts the attack ramp early (research R10); a setup switch (not automatable or MIDI-learnable) because it changes the latency |
| Focus | Focus, Split | Full / Low / High; Split greyed and ignored at Full |
| Key | Key HP, Key Slope, Listen | 20 Hz = off; 12 / 24 dB/oct; Listen plays the filtered key |
| Output | Gain, Clip, Dry/Wet | Gain after shaping, Clip after Gain, Dry/Wet last |
| Editor | View | card size 0 = L, 1 = S; not sound; skipped by presets and the automation menu |

**Key source** is not a parameter: it is the device's sidechain routing (source track id, part,
pre/post tap), saved with the project by the existing sidechain persistence. A deleted source
falls back to the device's own input.

**Validation**: every value is clamped to its range on set; discrete parameters (Focus, Key Slope,
Listen, Clip, View, Lookahead) round to the nearest step.

**State transitions**: Focus Full ↔ Low ↔ High and Clip off ↔ on cross-fade over one block;
bypass off → on and `wake()` reset the followers; Listen on replaces the output until switched
off.

## Transient state (not persisted)

- Detector followers (four), the smoothed gain, the filter states (key HP, focus split).
- Telemetry rings and scalars ([contracts/telemetry.md](contracts/telemetry.md)) — what the card
  and MCP read; reset on `wake()`.
- Card state: the open tab (Shape / Key) lives in the card's per-device map, like the Compressor's.

## Factory preset

Read-only, named, in the device's preset menu; sets every sound parameter it names (not View).
16 presets ([research R9](research.md#r9--presets-and-mcp)), each in the parameters' own units.
