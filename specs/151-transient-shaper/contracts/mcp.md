# Contract: Nota Transient over MCP

One interface for every device (`DeviceInterfaceTools`): `describe_device`, `get_device_state`,
`set_device_params`, plus `get_device_sidechain` / `set_device_sidechain` for the key source.

## Profile `Nota.Mcp/Devices/Profiles/nota-transient.json`

- `id` `nota-transient`, `family` `audio`, `kind` 31, `version` 1.
- `values` `[]`, `parts` `{}` — set through raw edits in units (names from
  [parameters.md](parameters.md)).
- `raw`: every parameter name from parameters.md, `View` included (the smoke test writes the file
  from the device).
- `readouts`: `summary`, `live`, `attackGainDb`, `sustainGainDb`, `gainDb`, `mostBoostDb`,
  `mostCutDb`, `inputDb`, `outputDb`, `keyDb`, `externalKey`, `keySourceTrackId`, `clipping`,
  `focus`, `sampleRate`, `history` (the gain over the last second, coarse).

## Read method

A `[ProfileRead(ProfileFamily.Audio, 31, "nota-transient")]` method in `DeviceTools.cs` reads the
telemetry ([telemetry.md](telemetry.md)) and parameters and returns the readouts above;
`summary` is one line ("Attack +60 % · Sustain −40 % · Focus Low at 150 Hz · now +4.8 / −3.1 dB").

## Skill `Nota.Mcp/Devices/Skills/nota-transient/SKILL.md`

Front matter like `nota-compressor` (`targets: device: { family: audio, kind: 31, version: 1 }`).
Sections: what it is for, signal flow, parameters that matter (with ranges), recipes (punchier
kick, less room, softer pick, shape only the lows, key from another track), reading it.

## Other MCP text

- `DeviceTools` kind list gains `(31, "Nota Transient")`.
- The `get_device_sidechain` / `set_device_sidechain` descriptions name Nota Transient among the
  devices that take a key.
