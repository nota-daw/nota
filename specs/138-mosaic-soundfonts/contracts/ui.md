# Contract: UI

## Browser (Files tab and instruments list)

- The Files tree scans the Browser's sample folders (Settings.SampleFolders) and lists every
  `.sf2` / `.sfz` file as a row named after the file, next to the samples. The disk browse
  list shows them as SoundFont rows too.
- Each playable `.sf2` / `.sfz` file also appears at the top level of the instruments list,
  named after the file, next to the built-in instruments (as PR #1307 placed them).
  Same-name files in different folders are separate rows (key `sf:<name lower>|<size>`).
- Row tag: "SF2" or "SFZ".
- Selecting a SoundFont row auditions the file: its first preset plays in Nota Mosaic with
  the usual instruments phrase (picked from the file name), not the default felt piano.
- After a clean import (every region in, nothing ignored or missing) the card keeps the Voices
  rail and shows the green "Imported N zones" banner; **Report** opens the import report on
  demand. A report with ignored features, missing samples or lost regions opens itself. In an
  SF2 report the SFZ-only fields `#include`, `CC sets` and `Paths` are left out.
- Insert (double-click, drag a Files-tab row or top-level row to a new track or empty area,
  drag onto an instrument to replace): creates **Nota Mosaic** and imports the file (SF2:
  first preset). Status line: "Loaded <name> in Nota Mosaic" or the import error.
- Drag into an Instrument Rack chain or a Drum Rack pad: a Mosaic chain / pad with the
  file imported.
- Dropping a `.sf2` from File Explorer on the Arrangement creates a Nota Mosaic track with
  the file loaded.

## Mosaic card

- Source tag in the header: "SF2" for `source sf2`, "SFZ" as today.
- **Preset picker** (header strip, where the SFZ articulation picker sits; shown only for
  SF2 programs with more than one preset): a field showing `bbb:ppp Name` and a chevron;
  click opens a searchable list (type to filter by name or number). Choosing a preset
  re-imports, keeps the program name, records one undo step, and shows the import report.
- Import report banner: as for SFZ (dismissable; lists ignored families).
- Missing file banner: as for missing pack samples, with **Locate…** opening a file dialog
  filtered to `.sf2`.
- Dropping an `.sf2` from File Explorer (or a Browser SoundFont row) on the card shows
  "Release to load the SoundFont" and loads that file's first preset into this Mosaic,
  keeping the import report banner; an invalid file shows the import error and changes
  nothing.
- All other tabs and controls are Mosaic's, unchanged.

## Preferences

No SoundFont folders page or setting: the Browser's sample folders are the only folder
list SoundFonts are discovered from.
