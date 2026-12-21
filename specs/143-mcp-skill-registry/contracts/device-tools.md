# Contract: device interface tools (part A)

**Spec**: FR-001–FR-009, FR-024–FR-026 · **Data model**: [../data-model.md](../data-model.md)

Four MCP tools replace the 78 in [migration.md](migration.md). Every one of them takes the same
`device` object, and every answer echoes the resolved identity.

## The `device` object

```json
{ "track": 3, "chain": "audio", "index": 1 }
{ "track": 1, "chain": "audio", "index": 0 }   // the master, by its masterTrackId
{ "track": 5, "chain": "instrument" }
{ "track": 5, "chain": "midi", "index": 0 }
{ "track": 5, "chain": "instrument", "rack": { "chain": 2, "kind": "audio", "slot": 0 } }
```

| Field | Type | Meaning |
|---|---|---|
| `track` | int | Track id from `get_overview`; the master is its `masterTrackId`, as in the automation tools |
| `chain` | `"audio"` \| `"midi"` \| `"instrument"` | Which device chain of the track |
| `index` | int ≥ 0 | Position in that chain; ignored for `"instrument"` |
| `rack` | object, optional | A device inside the rack at the outer address: `chain` (rack chain index), `kind` (`"audio"` \| `"midi"` \| `"instrument"`), `slot` (position in that chain's section; ignored for `"instrument"`) |

Errors: `device not found` (no such track, chain or index); `not a rack` (`rack` given but the
outer device has no chains). Errors name the field that failed.

## `describe_device` — Read

**Input**: `device`, `group?` (string, raw parameter group or plug-in category), `offset?` (int ≥ 0,
default 0), `limit?` (1..256, default all for built-ins, 64 for plug-ins).

**Output**:

```json
{
  "identity": { "family": "audio", "kind": 24, "name": "Nota Phaser", "version": 1,
                "plugin": null },
  "profile": "phaser",
  "values":  [ { "name": "centerHz", "type": "number", "description": "50..5000 (the middle of the sweep)" },
               { "name": "waveform", "type": "string", "choices": ["Sine", "Triangle", "Saw"] } ],
  "parts":   [ { "name": "band", "count": 8,
                 "values": [ { "name": "frequencyHz", "type": "number", "description": "…" } ] } ],
  "readouts":[ { "name": "firstNotchHz", "type": "number", "live": true } ],
  "actions": [ { "name": "restartLfo", "description": "Restart the LFO from phase 0" } ],
  "parameters": { "total": 10, "offset": 0,
                  "items": [ { "index": 0, "id": "0", "name": "Rate", "group": null,
                               "min": 0, "max": 1, "default": 0.3, "value": 0.42,
                               "text": null, "steps": 0, "choices": null } ] },
  "skill": null,
  "notes": []
}
```

- `identity.plugin` for a hosted plug-in: `{ "id", "name", "vendor", "format", "version" }`, and
  `kind` is null.
- `profile` is null when the device has no profile. In that case `values`, `parts`, `readouts`
  and `actions` are empty, and only `parameters` (raw) are described.
- `parameters` is always present. Built-ins: engine index, name, min, max, default, value. Plug-ins
  add stable `id`, display `text`, `steps` and step `choices`, and `group` from the adapter profile.
- `skill` (part B) is the id of the installed skill that targets this device, or null.
- `notes` lists conditions such as `adapter profile identity check failed` (FR-006).

## `get_device_state` — Read

**Input**: `device`, `raw?` (bool, default false: include `parameters` values).

**Output**: `{ identity, readouts: {…}, live: bool, summary: string, reading: string, parameters? }`

- `readouts` is the profile's reader record as a JSON object. Field names and values are
  identical to the removed `read_<device>` / `get_<midi fx>` answer (SC-003).
- `live` is false when the track is not processing audio. Live readouts are then the last
  values, and the profile marks them as such (spec edge case).
- `summary` and `reading` are the device's text ids 0 and 1. They are empty for plug-ins.

## `set_device_params` — Change

**Input**: `device`, and at least one of:
- `values` — object of profile value names → value (same names and units as the removed
  setter).
- `part` + `partIndex` + `values` — a part's values (for example `part: "band"`, `partIndex: 3`).
- `raw` — array of `{ index? , id?, value }`, where `value` is in the parameter's own min..max
  (normalized 0..1 for plug-ins). `id` is the plug-in's stable id or an adapter-profile control
  name.

**Behaviour**: all-or-nothing (FR-004).
- **Validation.** Every name, index, id and value is checked before anything changes. Any
  failure changes nothing and lists every invalid entry.
- **Undo.** Valid edits apply as hand edits in one undo step, so they land in automation while
  recording, like the removed tools.
- **Answer.** It is `get_device_state`'s answer as read back.

## `run_device_action` — Change

**Input**: `device`, `action` (name from `describe_device` → `actions`), `args?` (object; the
action's documented arguments).

**Output**: `{ identity, result: string | object }`. For example, `match` on Nota Level returns
the device state as `level_match` did.

## Safety and toolsets

| Tool | Safety | Toolset |
|---|---|---|
| `describe_device` | Read | `devices` |
| `get_device_state` | Read | `devices` |
| `set_device_params` | Change | `devices` |
| `run_device_action` | Change | `devices` |

The `devices`, `instruments` and `plugins` toolsets all include these four tools, so a client that
selects any one of them can reach every device.
