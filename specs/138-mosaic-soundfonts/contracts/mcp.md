# Contract: MCP

Next to `import_sfz` in `Nota.Mcp/Tools/MosaicTools.cs`.

## `import_sf2` (Safety.Change)

```text
import_sf2(path: string, trackId: int = -1, preset: string? = null)
```

- `trackId <= 0` adds a new Mosaic track; otherwise replaces that track's Mosaic program
  (error if the track's instrument isn't Nota Mosaic).
- `preset`: `"bank:program"` (e.g. `"0:48"`) or a name (case-insensitive, first match);
  default the file's first preset.
- Returns: track id, status (`ok` / `error: …`), zones imported, zones skipped, groups,
  samples, the chosen preset label, the file's preset labels (first 128), and the ignored
  families with counts — the same shape as `import_sfz`'s result plus `preset` and
  `presets`.
- Samples load in the background, as for `import_sfz`.

## `read_mosaic`

Reports `source: "sf2"` and the preset label for SF2 programs.

## Removed

Nothing in MCP referenced kind 21 by name beyond the generic device tools; those stop
listing it once it's unregistered.
