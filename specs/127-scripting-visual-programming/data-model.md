# Data model: Scripting, patches and custom devices

Entities from [spec.md](spec.md) § Key Entities, with fields, rules and states. Paths are
relative to the Nota data folder (`NotaPaths.DataDir`) or to the `.nota` bundle.

## ScriptItem (a script, a user tool or a tool patch)

| Field | Type | Rules |
|---|---|---|
| `id` | GUID string | Stable for the item's life; survives rename, export and import. Keys shortcuts, MIDI maps and trust history. |
| `kind` | `script` \| `toolPatch` | |
| `name` | string | 1–48 chars. For a tool: unique among user tools, case-insensitive. |
| `slug` | string | Derived from `name`: `[a-z0-9_]+`. The MCP name is `user_<slug>`. Must not equal any built-in operation name. |
| `source` | text | Script: JavaScript. Tool patch: the patch JSON ([contracts/patch-format.md](contracts/patch-format.md)). |
| `tool` | ToolDeclaration? | Present when the item is a user tool. |
| `listeners` | Listener[] | Step 2. |
| `origin` | `library` \| `project` | Where the allowed copy lives. |
| `version` | int | +1 on each save in this Nota. |
| `author`, `description` | string | Export metadata (FR-032). |
| `draft` | Draft? | Pending AI change (FR-011a). |

**States**: `Untrusted` → (Allow) → `Allowed` ⇄ `Disabled`. Any save in this Nota keeps it
`Allowed`. An outside change goes back to `Untrusted`. `Allowed` + `draft` shows the diff bar;
Allow promotes the draft, Discard drops it.

## ToolDeclaration

| Field | Type | Rules |
|---|---|---|
| `description` | string | ≤ 400 chars; published to MCP. |
| `can` | `read` \| `change` \| `destroy` | The safety ceiling (FR-010). |
| `params` | Param[] | ≤ 16. |
| `shortcut` | Shortcut? | Stored in key settings under action id `user.<id>`, not here. |

**Param**: `name` (identifier), `type` (`number` with `min`/`max`/`unit`, `int`, `bool`,
`text`, `choice` with `options`, `track`, `clip`, `device`), `default`, `description`. It
becomes JSON Schema for MCP ([contracts/user-tools-mcp.md](contracts/user-tools-mcp.md)).

## Listener

| Field | Type | Rules |
|---|---|---|
| `event` | EventKind | `transportStart`, `transportStop`, `bar`, `beat`, `section`, `tempo`, `macro`, `param`, `midiNote`, `midiCc`, `selection`, `clipLaunch`, `sceneLaunch`. |
| `filter` | object? | E.g. `{ track: id }`, `{ section: "Chorus" }`. |
| `handler` | string | Function name in the script, or the event block in a tool patch. |
| `enabled` | bool | |
| `onStop` | `restore` \| `keep` | Default `restore` (FR-013a). |
| `failures` | runtime int | Three in a row disables the listener (US3 scenario 3). |

## Draft

| Field | Type | Rules |
|---|---|---|
| `source` | text | The proposed content. |
| `by` | `assistant` \| `mcp` | Who wrote it. |
| `request` | string | The user's request, shown in the bar. |
| `createdAt` | time | |

## TrustRecord (machine only: `scripting/trust.json`)

`{ fingerprint: { itemId, allowedAt } }`, plus the last allowed text per item in
`scripting/allowed/<fingerprint>` for diffs. Never written into a project or an export.
Fingerprint rules: [research R11](research.md#r11).

## CustomDevice (Level 3)

| Field | Type | Rules |
|---|---|---|
| `id` | GUID | Stable across versions, copies keep their own id. |
| `kind` | `audioEffect` \| `midiEffect` \| `instrument` | Fixed after creation. |
| `source` | `script` \| `patch` | `patch` → `script` only through **Convert to code** (FR-039). |
| `script` | text | The DSP script ([contracts/dsp-script.md](contracts/dsp-script.md)) when `source = script`. |
| `patch` | DevicePatch | When `source = patch`. |
| `slots` | `{ paramId → slot }` | 0–63, never reused while the device exists ([R17](research.md#r17)). |
| `card` | CardLayout | From the script's `card` or the patch; 700 × 260. |
| `voices` | int | Instruments only, 1–64. |
| `meta` | name, author, version, description | |
| `allowed` / `draft` | source + fingerprint | The draft is unapplied text, or an AI draft (FR-021a). |

**DevicePatch**: `formatVersion` (starts at 1, FR-033), `blocks` (≤ 512), `wires` (≤ 2,048;
types must match; a cycle must pass through `delay`), `params` (ParamSlot[]), `card`,
`layout`. **Block**: `id`, `type` (registry name, e.g. `audio.svf`), `params` (block-local
constants), `formula` (formula boxes), `layout` (x, y — excluded from the fingerprint).
**Wire**: `from` (`blockId.port`), `to` (`blockId.port`). **ParamSlot**: `id`, `slot`,
`name`, `min`, `max`, `default`, `unit`, `curve`.

**DeviceProgram** (runtime only, never saved): the compiled bytes
([contracts/device-program.md](contracts/device-program.md)), rebuilt from the source on
load, sample-rate change and apply.

**Device runtime states** (engine, per instance): `Running`, `Faulted(NonFinite)`,
`Faulted(Dropout)`, `Faulted(Overrun)`, `Bypassed(Untrusted)`, `Bypassed(NoProgram)` (source
missing, or it no longer compiles, e.g. an intrinsic this version lacks). Fault and bypass
states show on the card; Turn on clears a fault.

**Editor window state** (per device, app only): open or not, last view (Code | Patch),
Assistant pane shown, unapplied text.

## Project document (format v38)

```text
ProjectDocument.Scripting?:            # null in v37 files
  items: [{ id, kind, file, fingerprint, enabled, listeners: [{ event, onStop, enabled }] }]
bundle/
  scripting/<id>.js | <id>.tool.json | <id>.patch.json
  custom/<id>.js | <id>.patch.json     # custom device sources, referenced from DeviceDto.State
```

## Library (data folder)

```text
scripting/library/<id>.js, <id>.tool.json, <id>.patch.json
scripting/devices/<fingerprint>.js            # every source applied here (finds a pasted device's script)
scripting/devices/library/<id>.notadevice     # saved custom devices (the browser's Patch section)
scripting/trust.json, scripting/allowed/
```

An export (`.notatool`, `.notadevice`) is a single JSON file: the item, its metadata and its
source. Import puts it in the library as `Untrusted` (FR-032). A saved device is the same
file as its export ([contracts/device-file.md](contracts/device-file.md)): **Save** writes
the library copy whose kind and name match the device (replacing it), **Save as…** renames
the device's source and writes a new one; a name another saved device of that kind has gets
the first free number ("Drive 2"), so Save as never replaces a copy. Renaming changes no
trust: text that was not allowed still waits for Allow.
