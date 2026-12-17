# Contract: UI

## Browser (instruments list, top level)

- One row per playable `.sf2` / `.sfz` file in the SoundFont folders, named after the file,
  next to the built-in instruments (as PR #1307 placed them). Same-name files in different
  folders are separate rows (key `sf:<name lower>|<size>`).
- Row icon / tag: "SF2" or "SFZ".
- Insert (double-click, drag to a track or empty area, drag onto an instrument to replace):
  creates **Nota Mosaic** and imports the file (SF2: first preset). Status line:
  "Loaded <name> in Nota Mosaic" or the import error.
- Drag into an Instrument Rack chain or a Drum Rack pad: a Mosaic chain / pad with the
  file imported.

## Mosaic card

- Source tag in the header: "SF2" for `source sf2`, "SFZ" as today.
- **Preset picker** (header strip, where the SFZ articulation picker sits; shown only for
  SF2 programs with more than one preset): a field showing `bbb:ppp Name` and a chevron;
  click opens a searchable list (type to filter by name or number). Choosing a preset
  re-imports, keeps the program name, records one undo step, and shows the import report.
- Import report banner: as for SFZ (dismissable; lists ignored families).
- Missing file banner: as for missing pack samples, with **Locate…** opening a file dialog
  filtered to `.sf2`.
- All other tabs and controls are Mosaic's, unchanged.

## Preferences → Plug-ins → SoundFont folders

Unchanged from PR #1307 (add, remove, restore defaults, rescan). The hint text mentions
SFZ as well as SF2.
