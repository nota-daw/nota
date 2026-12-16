# Contract: the device file (`.notadevice`)

One custom device in one JSON file: a device saved to the library
(`scripting/devices/library/<id>.notadevice`) and an exported device are the same file
(FR-030, FR-032, FR-033). UTF-8, no byte-order mark.

```json
{
  "format": "nota.device",
  "formatVersion": 1,
  "id": "9b1c0a52-6f0e-4a8e-9d55-2f7f3c3b2a10",
  "kind": "audioEffect",
  "name": "Tremolo",
  "author": "",
  "version": "1",
  "description": "",
  "source": "{ \"format\": \"nota.patch\", … }"
}
```

| Field | Rules |
|---|---|
| `format` | Always `nota.device`. Anything else is not a device file. |
| `formatVersion` | 1. A newer version than this Nota knows is refused with its number (FR-033). |
| `id` | GUID. Stable for the saved device's life; **Save** keeps it, **Save as…** makes a new one. |
| `kind` | `audioEffect`, `midiEffect` or `instrument`: the browser tab it is listed on. It must match the source's own kind. |
| `name` | The device's name, as its source names it (`name:` in a script, the patch's `name`). 1–64 characters. |
| `author`, `version`, `description` | Free text for sharing; empty when not set. |
| `source` | The device's source as it is applied: a DSP script ([dsp-script.md](dsp-script.md)) or a patch ([patch-format.md](patch-format.md)). |
| `samples` | Instruments only, optional: the sample in each slot by its WAV's SHA-256 fingerprint, `""` for an empty slot, at most 8. The library copy refers to the audio kept in `scripting/devices/samples/<fingerprint>.wav`. |
| `sampleData` | In an exported file only: each named sample's WAV as base64, keyed by fingerprint. Import keeps a sample only when its bytes match its fingerprint. |

A file that fails any rule is skipped when the library loads and refused on import, with the
reason. Loading never compiles the source; a device added from the file compiles it like
any applied source, and an imported one stays untrusted until the user allows it (FR-014).

## Tool file (`.notatool`)

A user tool or script travels the same way, with `"format": "nota.tool"`,
`"formatVersion": 1`, and `kind` `script` or `toolPatch`; `version` is the item's integer
version. The rules above apply: a newer format or a file that is not one is refused, an
imported tool is untrusted until allowed, and a taken id or name gets a new one.
