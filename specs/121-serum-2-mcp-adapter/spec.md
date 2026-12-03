# Serum 2 sound-design adapter

**Issue** [#1166](https://github.com/nota-daw/nota/issues/1166)

## User scenarios

1. Find the Serum 2 instrument on an open project track and inspect its oscillator, filter, envelope, LFO, modulation, effects, macro or global controls. The report includes stable IDs, current normalized values and available host display metadata. Inspection leaves the preset intact.
2. Set a supported control by name. The adapter validates the track, control and value, reports the resulting value and lets the user undo the edit in one step.
3. When the instrument is absent, still loading, or reports an unfamiliar identity or parameter signature, receive a specific error. Serum 2 FX is a separate plugin.

## Requirements

- Identify the live instrument from its hosted identity.
- Allow category filtering and paginate the inventory, including MIDI CC.
- Restrict first-release edits to verified oscillator, filter, envelope, LFO, macro and glide controls. Writes accept normalized values.
- Describe the limits of host parameters for asset selection, custom LFO shapes, modulation assignments, macro mappings and FX chain construction or order.

## Success criteria

- Inspection returns all exposed controls across pages without changing the patch.
- A verified control edit reports the value read back from the plugin and undoes to the previous value.
- Automated tests exercise identity, metadata and stale mappings. A real-instance check uses a disposable patch.

## Assumptions

The track ID selects a single instance. The adapter reports the host's formatted value verbatim. Parameter IDs and names are verified against the live instance before edits.
