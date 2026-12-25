# Contract: migration table for removed MCP tools

**Spec**: [../spec.md](../spec.md) (FR-008, SC-003) · Generated from `develop` at `6e938074`.

Every tool below is removed in the release that ships the device interface. The replacement
takes a `device` object instead of the old positional address (column 3). Argument names in
`values` and field names in `readouts` are unchanged from the old tool, so a call migrates by
moving its arguments into `values`. This table is copied into `CHANGELOG.md` and the MCP
guide when part A ships.

| # | Removed tool | `device` | Replacement |
|---|---|---|---|
| 1 | `get_device_params` | `{track, chain:"audio", index}` | `describe_device` (raw `parameters`) / `get_device_state` |
| 2 | `set_device_param` | `{track, chain:"audio", index}` | `set_device_params` with `raw: [{index or id, value}]` |
| 3 | `get_device_text` | `{track, chain:"audio", index}` | `get_device_state` → `summary`, `reading` (text ids 0 / 1); the parameter guide (id 2) moves to the device skill (part B) |
| 4 | `device_action` | `{track, chain:"audio", index}` | `run_device_action` (named action, see `describe_device` → `actions`) |
| 5 | `read_dynamics` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 6 | `read_filter_motion` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 7 | `read_vintage` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 8 | `read_valve` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 9 | `read_utility` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 10 | `read_shutter` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 11 | `read_auto_shift` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 12 | `read_beat_repeat` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 13 | `read_ceiling` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 14 | `read_crush` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 15 | `read_forge` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 16 | `set_forge` | `{track, chain:"audio", index}` | `set_device_params` with `values` (the same argument names) |
| 17 | `set_forge_stage` | `{track, chain:"audio", index}` | `set_device_params` with `part: "stage"`, `partIndex` |
| 18 | `read_level` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 19 | `set_level` | `{track, chain:"audio", index}` | `set_device_params` with `values` (the same argument names) |
| 20 | `level_match` | `{track, chain:"audio", index}` | `run_device_action` `match` |
| 21 | `read_orbit` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 22 | `read_flanger` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 23 | `set_flanger` | `{track, chain:"audio", index}` | `set_device_params` with `values` (the same argument names) |
| 24 | `read_phaser` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 25 | `set_phaser` | `{track, chain:"audio", index}` | `set_device_params` with `values` (the same argument names) |
| 26 | `read_chorus` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 27 | `set_chorus` | `{track, chain:"audio", index}` | `set_device_params` with `values` (the same argument names) |
| 28 | `read_dynamic_eq` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 29 | `set_dynamic_eq_band` | `{track, chain:"audio", index}` | `set_device_params` with `part: "band"`, `partIndex` |
| 30 | `set_dynamic_eq` | `{track, chain:"audio", index}` | `set_device_params` with `values` (the same argument names) |
| 31 | `read_eq3` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 32 | `set_eq3` | `{track, chain:"audio", index}` | `set_device_params` with `values` (the same argument names) |
| 33 | `read_eq8` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 34 | `set_eq8_band` | `{track, chain:"audio", index}` | `set_device_params` with `part: "band"`, `partIndex` |
| 35 | `set_eq8` | `{track, chain:"audio", index}` | `set_device_params` with `values` (the same argument names) |
| 36 | `read_analyzer` | `{track, chain:"audio", index}` | `get_device_state` → `readouts` (the same fields) |
| 37 | `get_instrument_params` | `{track, chain:"instrument"}` | `describe_device` (raw `parameters`) / `get_device_state` |
| 38 | `set_instrument_param` | `{track, chain:"instrument"}` | `set_device_params` with `raw: [{index or id, value}]` |
| 39 | `set_instrument_param_by_id` | `{track, chain:"instrument"}` | `set_device_params` with `raw: [{index or id, value}]` |
| 40 | `read_physical` | `{track, chain:"instrument"}` | `get_device_state` → `readouts` (the same fields) |
| 41 | `read_pendulum` | `{track, chain:"instrument"}` | `get_device_state` → `readouts` (the same fields) |
| 42 | `set_pendulum` | `{track, chain:"instrument"}` | `set_device_params` with `values` (the same argument names) |
| 43 | `read_keys` | `{track, chain:"instrument"}` | `get_device_state` → `readouts` (the same fields) |
| 44 | `set_keys` | `{track, chain:"instrument"}` | `set_device_params` with `values` (the same argument names) |
| 45 | `get_midi_fx_params` | `{track, chain:"midi", index}` | `describe_device` (raw `parameters`) / `get_device_state` |
| 46 | `set_midi_fx_param` | `{track, chain:"midi", index}` | `set_device_params` with `raw: [{index or id, value}]` |
| 47 | `get_arp` | `{track, chain:"midi", index}` | `get_device_state` → `readouts` (the same fields) |
| 48 | `set_arp` | `{track, chain:"midi", index}` | `set_device_params` with `values` (the same argument names) |
| 49 | `set_arp_lane` | `{track, chain:"midi", index}` | `set_device_params` with `part: "lane"`, `partIndex` |
| 50 | `set_arp_step` | `{track, chain:"midi", index}` | `set_device_params` with `part: "step"`, `partIndex` |
| 51 | `restart_arp` | `{track, chain:"midi", index}` | `run_device_action` `restart` |
| 52 | `get_chord` | `{track, chain:"midi", index}` | `get_device_state` → `readouts` (the same fields) |
| 53 | `set_chord` | `{track, chain:"midi", index}` | `set_device_params` with `values` (the same argument names) |
| 54 | `set_chord_shift` | `{track, chain:"midi", index}` | `set_device_params` with `part: "slot"`, `partIndex` |
| 55 | `get_scale` | `{track, chain:"midi", index}` | `get_device_state` → `readouts` (the same fields) |
| 56 | `set_scale` | `{track, chain:"midi", index}` | `set_device_params` with `values` (the same argument names) |
| 57 | `set_scale_note` | `{track, chain:"midi", index}` | `set_device_params` with `part: "note"`, `partIndex` |
| 58 | `get_length` | `{track, chain:"midi", index}` | `get_device_state` → `readouts` (the same fields) |
| 59 | `set_length` | `{track, chain:"midi", index}` | `set_device_params` with `values` (the same argument names) |
| 60 | `get_velocity` | `{track, chain:"midi", index}` | `get_device_state` → `readouts` (the same fields) |
| 61 | `set_velocity` | `{track, chain:"midi", index}` | `set_device_params` with `values` (the same argument names) |
| 62 | `get_random` | `{track, chain:"midi", index}` | `get_device_state` → `readouts` (the same fields) |
| 63 | `set_random` | `{track, chain:"midi", index}` | `set_device_params` with `values` (the same argument names) |
| 64 | `get_plugin_params` | `{track, chain:"audio" or "instrument", index}` | `describe_device` (raw `parameters`) / `get_device_state` |
| 65 | `set_plugin_param` | `{track, chain:"audio" or "instrument", index}` | `set_device_params` with `raw: [{index or id, value}]` |
| 66 | `read_sampler` | `{track, chain:"instrument"}` | `get_device_state` → `readouts` (the same fields) |
| 67 | `set_sampler` | `{track, chain:"instrument"}` | `set_device_params` with `values` (the same argument names) |
| 68 | `read_mosaic` | `{track, chain:"instrument"}` | `get_device_state` → `readouts` (the same fields) |
| 69 | `set_mosaic` | `{track, chain:"instrument"}` | `set_device_params` with `values` (the same argument names) |
| 70 | `read_twin` | `{track, chain:"instrument"}` | `get_device_state` → `readouts` (the same fields) |
| 71 | `get_chain_instrument_params` | `{track, chain:"instrument", rack:{chain, slot, kind}}` | `describe_device` (raw `parameters`) / `get_device_state` |
| 72 | `set_chain_instrument_param` | `{track, chain:"instrument", rack:{chain, slot, kind}}` | `set_device_params` with `raw: [{index or id, value}]` |
| 73 | `get_rack_chain_midi_fx_params` | `{track, chain:"instrument", rack:{chain, slot, kind}}` | `describe_device` (raw `parameters`) / `get_device_state` |
| 74 | `set_rack_chain_midi_fx_param` | `{track, chain:"instrument", rack:{chain, slot, kind}}` | `set_device_params` with `raw: [{index or id, value}]` |
| 75 | `get_effect_rack_chain_params` | `{track, chain:"audio", index, rack:{chain, slot, kind}}` | `describe_device` (raw `parameters`) / `get_device_state` |
| 76 | `set_effect_rack_chain_param` | `{track, chain:"audio", index, rack:{chain, slot, kind}}` | `set_device_params` with `raw: [{index or id, value}]` |
| 77 | `get_midi_rack_chain_params` | `{track, chain:"midi", index, rack:{chain, slot, kind}}` | `describe_device` (raw `parameters`) / `get_device_state` |
| 78 | `set_midi_rack_chain_param` | `{track, chain:"midi", index, rack:{chain, slot, kind}}` | `set_device_params` with `raw: [{index or id, value}]` |

**Total removed**: 78. **Added**: 4 (`describe_device`, `get_device_state`, `set_device_params`, `run_device_action`).
